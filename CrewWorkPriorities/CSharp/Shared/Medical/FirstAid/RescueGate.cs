using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 急救不空轉 (no first aid that goes nowhere). Vanilla takes a patient whenever they're hurt and drops them as soon
    /// as it finds nothing to give; a moment later the patient is on its list again. With Neurotrauma (wounds the bots have
    /// no item for, or none they may take) whole crews walked back and forth like that for minutes, into the walls. Here a
    /// managed bot only takes a patient it could give something to now (carried, or aboard where it may take it), or one
    /// who is down or out of breath (CPR and dragging need nothing); and after it gave up on a patient it leaves them for
    /// <see cref="Settings.Wait"/> seconds. Said in the log once a minute per pair ("[CWP 急救]"), with what is missing.
    /// 2.20.1 (play 12-07, a crew with radiation sickness and no drug for it): someone out cold for the ten seconds of a
    /// Neurotrauma seizure (<see cref="Triage.Seizing"/>) is no reason to run there with nothing to give (the medic ran from
    /// one to the next all round); the only dose aboard in a crewmate's pocket is asked for (<see cref="Lending"/>: it was
    /// "none aboard" while a bot carried the bottle around to stow it); and <see cref="Treatable"/> tells the casualty
    /// care and the medical report whether anyone could give the patient anything now. 2.20.5: a patient with only
    /// small wounds that are being watched (<see cref="Watch"/>) is logged as "先觀察", and once a watch turns to "treat"
    /// the pause after giving up and the cached answer no longer hold the rescuer back.
    /// </summary>
    internal static class RescueGate
    {
        internal static Module Register() => new Module("急救不空轉")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("RescueGate", Settings.Load) },
            Patches = p => p.Patch(typeof(AIObjectiveRescue), nameof(AIObjectiveRescue.OnAbandon), typeof(RescueGate), postfix: nameof(AbandonPostfix))
        };

        /// <summary>&lt;RescueGate&gt;: only go where something can be given; wait after giving up.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Wait = 60f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Wait = r.Float("wait", 60f, 0f, 600f);
            }
        }

        private const double CacheTime = 2.0;
        private const double NoteEvery = 60.0;

        private static readonly Dictionary<(Character, Character), double> waitUntil = new Dictionary<(Character, Character), double>();
        private static readonly Dictionary<(Character, Character), (double At, bool Can)> cache = new Dictionary<(Character, Character), (double, bool)>();
        private static readonly Dictionary<(Character, Character), double> noted = new Dictionary<(Character, Character), double>();
        /// <summary>Items aboard by identifier, rebuilt every <see cref="CacheTime"/> (one pass instead of one per question).</summary>
        private static readonly Dictionary<Identifier, List<Item>> aboard = new Dictionary<Identifier, List<Item>>();
        private static double aboardAt = double.NegativeInfinity;
        private static int skipped, waits;

        public static void Reset()
        {
            waitUntil.Clear();
            cache.Clear();
            treatable.Clear();
            noted.Clear();
            notedReason.Clear();
            aboard.Clear();
            aboardAt = double.NegativeInfinity;
            skipped = waits = 0;
        }

        /// <summary>From the first-aid target check, once it said yes: whether this managed bot really goes.</summary>
        internal static bool Allow(Character rescuer, Character patient)
        {
            if (!Settings.Enabled || rescuer == null || patient == null || patient.IsDead) { return true; }
            // Down or out of breath: CPR and dragging need no item; nor does Neurotrauma's respiratory or cardiac arrest at any
            // vitality (play 13:59: the man in respiratory arrest was "fine" at 73 %). A passenger nobody has looked over yet:
            // the medic goes to look.
            if ((patient.IsIncapacitated && !Triage.Seizing(patient)) || patient.Oxygen < 0f || Triage.VitalsOf(patient).Arrest || (Passengers.IsPassenger(patient) && !Passengers.Charted(patient))) { return true; }
            double now = Timing.TotalTime;
            var key = (rescuer, patient);
            // A watch that turned to "treat" since (Watch: rising, too big, not shrinking) doesn't wait for the pause or the cache.
            if (waitUntil.TryGetValue(key, out double until) && now < until)
            {
                if (!Watch.EndedAfter(patient, until - Settings.Wait)) { return false; }
                waitUntil.Remove(key);
            }
            if (!cache.TryGetValue(key, out var known) || now - known.At > CacheTime || Watch.EndedAfter(patient, known.At))
            {
                known = (now, CanGive(rescuer, patient));
                if (cache.Count > 512) { cache.Clear(); }
                cache[key] = known;
                if (!known.Can)
                {
                    skipped++;
                    // Only what heals by itself (Watch): watched, not "nothing usable" (with the trend and how long it takes).
                    if (Watch.WatchOnly(patient)) { Note(rescuer, patient, now, $"先觀察：{Watch.Text(patient)}"); }
                    else { Note(rescuer, patient, now, "身上和船上拿得到的地方都沒有能用的東西", missing: true); }
                }
            }
            return known.Can;
        }

        /// <summary>
        /// Something that would help now (as vanilla asks, with this rescuer's filters) is carried or may be taken aboard.
        /// Asked through CWP's first-aid postfix, so it is what the rescuer would really consider: medical.xml's entries
        /// and their rules, and a step that has to come first (the bandage for the cast, the painkiller for the wrench).
        /// A look-up (<see cref="MedicalKnowledge.Lookup"/>): vanilla's next item scores stay with the patient it asked about.
        /// </summary>
        private static bool CanGive(Character rescuer, Character patient)
        {
            var usable = new Dictionary<Identifier, float>();
            MedicalKnowledge.Lookup(patient.CharacterHealth, usable, rescuer, null);
            if (usable.Any(p => p.Value > 0f && Reachable(p.Key, rescuer))) { return true; }
            Borrow(rescuer, patient, usable);
            return false;
        }

        /// <summary>
        /// Nothing it may take, but a crewmate carries something that would help: a caregiver asks for the best of it
        /// (<see cref="Lending"/>: a bot that isn't busy brings it over, a player is asked on the radio). Once it is in the
        /// caregiver's hands the next look finds it.
        /// </summary>
        private static void Borrow(Character rescuer, Character patient, Dictionary<Identifier, float> usable)
        {
            if (rescuer == patient || !WorldState.IsCaregiver(rescuer) || usable.Count == 0) { return; }
            RefreshAboard();
            foreach (var (id, value) in usable.OrderByDescending(p => p.Value))
            {
                if (value <= 0f || !aboard.TryGetValue(id, out var items)) { continue; }
                if (!items.Any(i => i.GetRootInventoryOwner() is Character holder && holder != rescuer && holder != patient && holder.IsOnPlayerTeam && !holder.IsDead)) { continue; }
                string name = ItemPrefab.Prefabs.TryGet(id, out var prefab) ? prefab.Name.Value : id.Value;
                Lending.Request(rescuer, $"med{id}", name, i => i.Prefab.Identifier == id && i.Condition > 0f, Timing.TotalTime);
                return;
            }
        }

        private static readonly Dictionary<Character, (double At, bool Can)> treatable = new Dictionary<Character, (double, bool)>();

        /// <summary>
        /// Someone could give this patient something now: a caregiver aboard who can work, or the patient (a managed bot)
        /// itself. At most <see cref="CacheTime"/> old. False: nothing aboard helps that anyone may take (the casualty care
        /// then stops making the patient wait by the medic, and the medical report says what is missing).
        /// </summary>
        internal static bool Treatable(Character patient)
        {
            if (patient?.CharacterHealth == null || patient.IsDead) { return false; }
            double now = Timing.TotalTime;
            if (treatable.TryGetValue(patient, out var known) && now >= known.At && now - known.At < CacheTime) { return known.Can; }
            if (treatable.Count > 128) { treatable.Clear(); }
            bool can = false;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsOnPlayerTeam || c.IsIncapacitated || !c.IsBot) { continue; }
                if (c != patient && !(WorldState.IsCaregiver(c) && WorldState.IsCrewSub(c.Submarine))) { continue; }
                var usable = new Dictionary<Identifier, float>();
                MedicalKnowledge.Lookup(patient.CharacterHealth, usable, c, null);
                if (usable.Any(p => p.Value > 0f && Reachable(p.Key, c))) { can = true; break; }
            }
            treatable[patient] = (now, can);
            return can;
        }

        /// <summary>
        /// The rescuer carries one, or may take one aboard (<see cref="MayTake"/>). The medical knowledge asks the same
        /// before a first step: a bandage is only worth it when the cast after it can be had.
        /// </summary>
        internal static bool Reachable(Identifier id, Character rescuer)
        {
            if (rescuer == null) { return false; }
            if (rescuer.Inventory?.FindItem(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true) != null) { return true; }
            RefreshAboard();
            return aboard.TryGetValue(id, out var items) && items.Any(i => MayTake(i, rescuer));
        }

        /// <summary>How many usable ones the rescuer carries plus those it may take aboard (an operation's sutures).</summary>
        internal static int ReachableCount(Identifier id, Character rescuer)
        {
            if (rescuer == null) { return 0; }
            int carried = rescuer.Inventory?.FindAllItems(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true).Count ?? 0;
            RefreshAboard();
            return carried + (aboard.TryGetValue(id, out var items) ? items.Count(i => i.GetRootInventoryOwner() != rescuer && MayTake(i, rescuer)) : 0);
        }

        /// <summary>Look through the sub again on the next question (the test harness adds items within the second).</summary>
        internal static void ForgetAboard() => aboardAt = double.NegativeInfinity;

        private static void RefreshAboard()
        {
            double now = Timing.TotalTime;
            if (now >= aboardAt && now - aboardAt < CacheTime) { return; }
            aboardAt = now;
            aboard.Clear();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Condition <= 0f) { continue; }
                if (!aboard.TryGetValue(item.Prefab.Identifier, out var list)) { aboard[item.Prefab.Identifier] = list = new List<Item>(); }
                list.Add(item);
            }
        }

        /// <summary>
        /// Ours to take: on our sub, not in someone else's hands, not locked away, and not in a container vanilla's search
        /// never takes from (<see cref="Fabrication.NotForTaking"/>: a dose left in a fabricator's or deconstructor's
        /// output counted as within reach, first aid took the patient, found nothing and gave up, every minute).
        /// </summary>
        private static bool MayTake(Item item, Character rescuer) =>
            !item.Removed && item.ParentInventory?.Locked != true && Loadout.IsRestockSource(item, rescuer) && !Armory.IsLocked(item, rescuer) &&
            (item.GetRootInventoryOwner() == rescuer || !Fabrication.NotForTaking(item)) &&
            WorldState.IsCrewSub(item.Submarine ?? item.GetRootInventoryOwner()?.Submarine);

        /// <summary>A managed bot gave up on a patient (nothing to give, couldn't get there…): leave them a while.</summary>
        public static void AbandonPostfix(AIObjectiveRescue __instance)
        {
            try
            {
                if (!Settings.Enabled || !Config.IsAuthority || Settings.Wait <= 0f) { return; }
                var rescuer = __instance.character;
                var patient = __instance.Target;
                if (rescuer == null || patient == null || patient.IsDead || !Config.IsManagedBot(rescuer) || patient.IsIncapacitated) { return; }
                // Left because the patient is in the flames (FireSafety): back as soon as the fire around them is out.
                if (FireSafety.On && FireSafety.Exposed(patient)) { return; }
                double now = Timing.TotalTime;
                waitUntil[(rescuer, patient)] = now + Settings.Wait;
                waits++;
                Note(rescuer, patient, now, $"放棄了，{Settings.Wait:0} 秒內不再去");
            }
            catch (Exception e) { ModLog.Error("RescueGate.Abandon", e); }
        }

        private static readonly Dictionary<(Character, string), double> notedReason = new Dictionary<(Character, string), double>();
        private const double ReasonEvery = 300.0;

        /// <summary>The reason without its numbers (a strength that drifts isn't a new reason). Checked by cwp:selftest.</summary>
        internal static string NoteKey(string why) => new string((why ?? "").Where(ch => !char.IsDigit(ch)).ToArray());

        private static void Note(Character rescuer, Character patient, double now, string why, bool missing = false)
        {
            var key = (rescuer, patient);
            if (noted.TryGetValue(key, out double last) && now - last < NoteEvery) { return; }
            noted[key] = now;
            // What is wrong and what it would take (2.20.1: 187 lines of "nothing usable" said nothing about radiation or antirad).
            if (missing && MedicalKnowledge.Brief(patient, rescuer) is string brief) { why += $"｜{brief}"; }
            // Once per patient and reason for the whole crew (2.20.3: nine bots each said the same every minute, 450 lines a session).
            var said = (patient, NoteKey(why));
            if (notedReason.TryGetValue(said, out double before) && now - before < ReasonEvery) { return; }
            if (notedReason.Count > 256) { notedReason.Clear(); }
            notedReason[said] = now;
            DebugConsole.NewMessage($"[CWP 急救] {rescuer.Name} 不去處理 {(rescuer == patient ? "自己" : patient.Name)}（生命 {AIObjectiveRescueAll.GetVitalityFactor(patient):0}%）：{why}", Color.Orange);
        }

        public static string Summary() =>
            !Settings.Enabled ? "急救不空轉：關閉" : $"急救不空轉：沒東西可用而不去 {skipped} 次、放棄後暫停 {waits} 次（{Settings.Wait:0} 秒）";
    }
}
