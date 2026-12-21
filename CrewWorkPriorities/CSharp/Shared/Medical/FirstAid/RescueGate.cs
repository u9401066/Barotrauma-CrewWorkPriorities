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
    /// the pause after giving up and the cached answer no longer hold the rescuer back. 2.20.6 (our own station is home):
    /// what may be taken is looked up on the side of the dock where the treatment happens (vanilla walks to the patient
    /// first, then searches only that side: the sub's stock is out of reach for a patient in the station), by the ownership
    /// boundary for a rescue (<see cref="HomeScope.RescueSource"/>): the station's medicine for a crewmate there only while
    /// none of the crew's own can be had on that side, so the gate never sends a rescuer to a patient whose medicine its
    /// search can't find (the give-up loop). 2.20.7: one verdict for the gate, the rationing and the retry. Who needs no item
    /// (<see cref="Patients.NeedsNoItem"/>) is always urgent (<see cref="Patients.IsUrgent"/>), so no rationing or reserve
    /// empties the list the rescuer finds there (play 12-08: a passenger down with hypoxemia at 100 was let through here,
    /// stripped of every treatment by the passengers' rationing, given up and taken on again sixteen times); and the
    /// first-aid retry takes a patient off the ignore list only when this gate would let the rescuer go now
    /// (<see cref="Retry"/>, "[CWP 急救] X 再去處理 Y"). 2.22.10.1 (&lt;CareFixes bringacross&gt;, play 12-21: a player in our
    /// station waited ten minutes for a chest needle while five lay on the sub): what would help a patient whose life is at
    /// stake lies only on the other side of the dock, so a runner brings that very item to the caregiver
    /// (<see cref="BringAcross"/>, Resuscitation.AskAcross); the gate opens once it is in the caregiver's hands.
    /// </summary>
    internal static partial class RescueGate
    {
        internal static Module Register() => new Module("急救不空轉")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("RescueGate", Settings.Load) },
            // 2.22.6 K2 (SPEC-2.22.6 §3.9): AbandonPostfix is called from the merged OnAbandon patch (Medical/Patches/RescuePatches).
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
        private const string MissingHead = "身上和船上拿得到的地方都沒有能用的東西";

        private static readonly Dictionary<(Character, Character), (double At, bool Can)> cache = new Dictionary<(Character, Character), (double, bool)>();
        private static readonly Dictionary<(Character, Character), double> noted = new Dictionary<(Character, Character), double>();
        /// <summary>Items aboard by identifier, rebuilt every <see cref="CacheTime"/> (one pass instead of one per question).</summary>
        private static readonly Dictionary<Identifier, List<Item>> aboard = new Dictionary<Identifier, List<Item>>();
        private static double aboardAt = double.NegativeInfinity;
        private static int skipped, waits, retries;

        public static void Reset()
        {
            pauseSince.Clear();
            ResetCache();
            cache.Clear();
            treatable.Clear();
            noted.Clear();
            notedReason.Clear();
            aboard.Clear();
            aboardAt = double.NegativeInfinity;
            retried.Clear();
            skipped = waits = retries = 0;
            ResetMissing();
        }

        /// <summary>From the first-aid target check, once it said yes: whether this managed bot really goes.</summary>
        internal static bool Allow(Character rescuer, Character patient) => Verdict(rescuer, patient, quiet: Quiet);

        /// <summary>
        /// The same verdict without its side effects (no log line, no loan asked for, nothing cached): 2.21.0's caregiver
        /// order asks it for every crew member and patient once a second (Patients.Board).
        /// </summary>
        internal static bool Allows(Character rescuer, Character patient) => Verdict(rescuer, patient, quiet: true);

        /// <summary>2.21.0: a Treat lease was granted to <paramref name="rescuer"/>: the pause after it gave up on <paramref name="patient"/> ends now (the board's back-off replaces it).</summary>
        internal static void ClearWait(Character rescuer, Character patient)
        {
            cache.Remove((rescuer, patient));
            ForgetPause(rescuer, patient);
            Forget(rescuer, patient);
        }

        private static bool Verdict(Character rescuer, Character patient, bool quiet)
        {
            if (!Settings.Enabled || rescuer == null || patient == null || patient.IsDead) { return true; }
            // Down or out of breath: CPR and dragging need no item; nor does Neurotrauma's respiratory or cardiac arrest at any
            // vitality (play 13:59: the man in respiratory arrest was "fine" at 73 %). A passenger nobody has looked over yet:
            // the medic goes to look.
            if ((Patients.NeedsNoItem(patient) && !DownAndWaiting(rescuer, patient)) || (Passengers.TreatedNow(patient) && !Passengers.Charted(patient))) { return true; }
            double now = Timing.TotalTime;
            var key = (rescuer, patient);
            // A watch that turned to "treat" since (Watch: rising, too big, not shrinking) doesn't wait for the pause or the cache.
            // 2.22.6 (rescueboard, SPEC-2.22.6 §3.11): the pause is the failure memory's (RescueGate.Pause.cs).
            if (PausedSince(rescuer, patient, now) is double since)
            {
                if (!Watch.EndedAfter(patient, since)) { return false; }
                ForgetPause(rescuer, patient);
            }
            if (!cache.TryGetValue(key, out var known) || now - known.At > CacheTime || Watch.EndedAfter(patient, known.At))
            {
                if (quiet) { return Usable(rescuer, patient); }
                known = (now, CanGive(rescuer, patient, out string across));
                if (cache.Count > 512) { cache.Clear(); }
                cache[key] = known;
                if (!known.Can)
                {
                    skipped++;
                    // Only what heals by itself (Watch): watched, not "nothing usable" (with the trend and how long it takes).
                    if (Watch.WatchOnly(patient)) { Note(rescuer, patient, now, $"先觀察：{Watch.Text(patient)}"); }
                    else { Note(rescuer, patient, now, MissingHead + across, missing: true); }
                }
            }
            return known.Can;
        }

        private static readonly Dictionary<(Character, Character), double> retried = new Dictionary<(Character, Character), double>();

        /// <summary>
        /// From the first-aid dispatch (TaskSpawner), every few seconds for each patient on a rescuer's ignore list (vanilla
        /// never takes a patient it gave up on again): back on the list only when the patient is urgent and this gate lets
        /// the rescuer go now (<see cref="Allow"/>: the same verdict as the target check, so a rescue isn't started only to be
        /// refused or emptied again). Said once a minute per pair.
        /// </summary>
        internal static bool Retry(Character rescuer, Character patient)
        {
            if (rescuer == null || patient == null || patient.Removed || patient.IsDead || !Patients.IsUrgent(patient) || !Allow(rescuer, patient)) { return false; }
            double now = Timing.TotalTime;
            if (!retried.TryGetValue((rescuer, patient), out double last) || now - last >= NoteEvery)
            {
                if (retried.Count > 128) { retried.Clear(); }
                retried[(rescuer, patient)] = now;
                retries++;
                Log.Line($"[CWP 急救] {rescuer.Name} 再去處理 {(rescuer == patient ? "自己" : patient.Name)}（危急：{Patients.UrgencyOf(patient) ?? "?"}）", Color.LightBlue);
            }
            return true;
        }

        /// <summary>
        /// Something that would help now (as vanilla asks, with this rescuer's filters) is carried or may be taken aboard.
        /// Asked through CWP's first-aid postfix, so it is what the rescuer would really consider: medical.xml's entries
        /// and their rules, and a step that has to come first (the bandage for the cast, the painkiller for the wrench).
        /// A look-up (<see cref="MedicalKnowledge.Lookup"/>): vanilla's next item scores stay with the patient it asked about.
        /// </summary>
        private static bool CanGive(Character rescuer, Character patient, out string across)
        {
            across = "";
            var usable = new Dictionary<Identifier, float>();
            MedicalKnowledge.Lookup(patient.CharacterHealth, usable, rescuer, null);
            if (usable.Any(p => p.Value > 0f && Reachable(p.Key, rescuer, patient))) { return true; }
            Borrow(rescuer, patient, usable);
            across = BringAcross(rescuer, patient, usable) ? "（碼頭另一側的正在送過來）" : Across(rescuer, patient, usable);
            return false;
        }

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;): nothing usable on the treatment's side, but a remedy for a patient whose life
        /// is at stake (urgent, or the item saves the life now: <see cref="Resuscitation.IsLifeSaver"/>) lies at home on the
        /// other side of the dock (<see cref="NearestAcross"/>): a caregiver at home asks for it to be brought
        /// (Resuscitation.AskAcross: the Help task, as the CPR runner's). True while that errand is asked for.
        /// </summary>
        private static bool BringAcross(Character rescuer, Character patient, Dictionary<Identifier, float> usable)
        {
            if (!Fixes.CareBringAcross.On || rescuer == patient || usable.Count == 0 || !WorldState.IsCaregiver(rescuer) || !HomeScope.IsAtHome(rescuer)) { return false; }
            bool urgent = Patients.IsUrgent(patient) || Triage.WearingOff(patient);
            var ids = usable.Where(p => p.Value > 0f && !ItemBans.Banned(p.Key) && (urgent || Resuscitation.IsLifeSaver(p.Key, patient)))
                .OrderByDescending(p => p.Value).Select(p => p.Key).ToArray();
            if (ids.Length == 0 || NearestAcross(ids, rescuer, patient) is not Item item) { return false; }
            return Resuscitation.AskAcross(rescuer, patient, ids, item, Timing.TotalTime);
        }

        /// <summary>Something that would help now is carried or may be taken aboard (<see cref="CanGive"/> without asking for a loan).</summary>
        private static bool Usable(Character rescuer, Character patient)
        {
            var usable = new Dictionary<Identifier, float>();
            // A probe for every bot and patient: the life-savers' "goes for them first" line is the real rescuer's, not this.
            Resuscitation.Probing++;
            try { MedicalKnowledge.Lookup(patient.CharacterHealth, usable, rescuer, null); }
            finally { Resuscitation.Probing--; }
            return usable.Any(p => p.Value > 0f && Reachable(p.Key, rescuer, patient));
        }

        /// <summary>
        /// With our station joined: what would help that lies on the other side of the dock, out of the treatment's reach
        /// (the station's own, <see cref="MedicalKnowledge.StationStock"/>, for a patient on the sub; the crew's for one in
        /// the station), for the log: someone has to bring it over or carry the patient.
        /// </summary>
        private static string Across(Character rescuer, Character patient, Dictionary<Identifier, float> usable)
        {
            if (HomeScope.Station == null || !HomeScope.Joined) { return ""; }
            bool inStation = Where(rescuer, patient).Side == HomePlace.Station;
            foreach (var (id, value) in usable.OrderByDescending(p => p.Value))
            {
                if (value <= 0f || ItemBans.Banned(id)) { continue; }
                int n = inStation ? MedicalKnowledge.CountAboard(id) : MedicalKnowledge.StationStock(id);
                if (n <= 0) { continue; }
                string name = ItemPrefab.Prefabs.TryGet(id, out var prefab) ? prefab.Name.Value : id.Value;
                return inStation ? $"（船上有 {name} {n}，病人在站裡拿不到：要帶過來）" : $"（站裡有 {name} {n}，病人在船上拿不到：要帶過來）";
            }
            return "";
        }

        /// <summary>
        /// Nothing it may take, but a crewmate carries something that would help: a caregiver asks for the best of it
        /// (<see cref="Lending"/>: a bot that isn't busy brings it over, a player is asked on the radio). Once it is in the
        /// caregiver's hands the next look finds it.
        /// </summary>
        private static void Borrow(Character rescuer, Character patient, Dictionary<Identifier, float> usable)
        {
            // 2.22.2 §21.3 (selfloan): a bot treating itself asks too, but not while it fights.
            bool self = rescuer == patient;
            if ((self ? Fighting(rescuer) : !WorldState.IsCaregiver(rescuer)) || usable.Count == 0) { return; }
            RefreshAboard();
            foreach (var (id, value) in usable.OrderByDescending(p => p.Value))
            {
                if (value <= 0f || !Aboard(id, out var items)) { continue; }
                if (!items.Any(i => i.GetRootInventoryOwner() is Character holder && holder != rescuer && holder != patient && Patients.IsCrew(holder) && !holder.IsDead)) { continue; }
                string name = ItemPrefab.Prefabs.TryGet(id, out var prefab) ? prefab.Name.Value : id.Value;
                // 2.21.0 g2: a life-saver is asked for in a fight too (Lending's life flag), with the CPR runner on.
                bool life = Resuscitation.Settings.Runner && Resuscitation.IsLifeSaver(id, patient);
                Lending.Request(rescuer, $"med{id}", name, i => i.Prefab.Identifier == id && i.Condition > 0f, Timing.TotalTime, life: life);
                return;
            }
        }

        /// <summary>Its current objective is combat (a self-loan waits: Lending's own rule keeps a fight from asking too).</summary>
        private static bool Fighting(Character bot) => (bot.AIController as HumanAIController)?.ObjectiveManager?.IsCurrentObjective<AIObjectiveCombat>() == true;

        private static readonly Dictionary<Character, (double At, bool Can)> treatable = new Dictionary<Character, (double, bool)>();

        /// <summary>
        /// Someone could give this patient something now: a caregiver at home who can work (aboard, or in our station while it
        /// is home), or the patient (a managed bot) itself. At most <see cref="CacheTime"/> old. False: nothing aboard helps
        /// that anyone may take (the casualty care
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
                if (c.Removed || c.IsDead || !Patients.IsCrew(c) || c.IsIncapacitated || !c.IsBot) { continue; }
                if (c != patient && !(WorldState.IsCaregiver(c) && HomeScope.IsHome(c.Submarine))) { continue; }
                var usable = new Dictionary<Identifier, float>();
                MedicalKnowledge.Lookup(patient.CharacterHealth, usable, c, null);
                if (usable.Any(p => p.Value > 0f && Reachable(p.Key, c, patient))) { can = true; break; }
            }
            treatable[patient] = (now, can);
            return can;
        }

        /// <summary>
        /// The rescuer carries one, or may take one where the treatment happens (<see cref="MayTake"/>; by the patient when
        /// known, else where the rescuer is). The medical knowledge asks the same before a first step: a bandage is only
        /// worth it when the cast after it can be had.
        /// </summary>
        internal static bool Reachable(Identifier id, Character rescuer, Character patient = null)
        {
            if (rescuer == null) { return false; }
            if (rescuer.Inventory?.FindItem(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true) != null) { return true; }
            RefreshAboard();
            if (!Aboard(id, out var items)) { return false; }
            var (side, consumer) = Where(rescuer, patient);
            // One of the consumer's own, or else (none of those: a rescue may draw) the other place's: either way one on that side.
            if (items.Any(i => MayTake(i, rescuer, side, consumer, false))) { return true; }
            // Next to a source of harm is a last resort: only for a life-critical patient and only when no safe one exists.
            return LastResort(patient) && items.Any(i => MayTake(i, rescuer, side, consumer, false, risky: true));
        }

        /// <summary>A patient whose life is at stake now may be treated with medicine kept next to a source of harm (review 12-09).</summary>
        private static bool LastResort(Character patient) => patient != null && !patient.IsDead && FirstAidRules.LifeCritical(patient);

        /// <summary>How many usable ones the rescuer carries plus those it may take where it stands (an operation's sutures).</summary>
        internal static int ReachableCount(Identifier id, Character rescuer)
        {
            if (rescuer == null) { return 0; }
            int carried = rescuer.Inventory?.FindAllItems(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true).Count ?? 0;
            RefreshAboard();
            if (!Aboard(id, out var items)) { return carried; }
            var (side, consumer) = Where(rescuer, null);
            bool own = items.Any(i => MayTake(i, rescuer, side, consumer, true));
            return carried + items.Count(i => i.GetRootInventoryOwner() != rescuer && MayTake(i, rescuer, side, consumer, own));
        }

        /// <summary>
        /// Where the treatment's search looks (the patient's side of the dock, else the rescuer's; away counts as the sub, as
        /// it always did) and whose medicine it is: the station's own for one of its dwellers, the crew's (the sub's) for
        /// everyone else.
        /// </summary>
        private static (HomePlace Side, HomePlace Consumer) Where(Character rescuer, Character patient)
        {
            var hull = patient?.CurrentHull ?? rescuer.CurrentHull;
            var side = HomeScope.PlaceOf(hull?.Submarine ?? rescuer.Submarine);
            return (side == HomePlace.Away ? HomePlace.Sub : side, patient != null && HomeScope.IsDweller(patient) ? HomePlace.Station : HomePlace.Sub);
        }

        /// <summary>Look through the sub again on the next question (the test harness adds items within the second).</summary>
        internal static void ForgetAboard()
        {
            aboardAt = double.NegativeInfinity;
            if (ItemScan.Snapshot) { ItemScan.Refresh(Timing.TotalTime); }
        }

        private static void RefreshAboard()
        {
            double now = Timing.TotalTime;
            if (now >= aboardAt && now - aboardAt < CacheTime) { return; }
            aboardAt = now;
            aboard.Clear();
            // 2.22.2 (snapshot): filled per prefab when asked (Aboard), from the per-second snapshot, not by walking every item.
            if (ItemScan.Snapshot) { return; }
            foreach (var item in ItemScan.World)
            {
                if (item.Removed || item.Condition <= 0f) { continue; }
                if (!aboard.TryGetValue(item.Prefab.Identifier, out var list)) { aboard[item.Prefab.Identifier] = list = new List<Item>(); }
                list.Add(item);
            }
        }

        /// <summary>
        /// Ours to take: on the side of the dock where the treatment happens (<paramref name="side"/>) and by the ownership
        /// boundary for a rescue (<see cref="HomeScope.RescueSource"/>: the <paramref name="consumer"/>'s own, the other
        /// place's only while <paramref name="consumerHasUsable"/> is false), not stolen goods nor banned, not in someone
        /// else's hands, not locked away, and not in a container vanilla's search never takes from
        /// (<see cref="Fabrication.NotForTaking"/>: a dose left in a fabricator's or deconstructor's output counted as within
        /// reach, first aid took the patient, found nothing and gave up, every minute).
        /// </summary>
        private static bool MayTake(Item item, Character rescuer, HomePlace side, HomePlace consumer, bool consumerHasUsable, bool risky = false) =>
            Loose(item, rescuer, risky) && HomeScope.RescueSource(Lying(item), side, HomeScope.Origin(item, quiet: true), consumer, consumerHasUsable);

        /// <summary><see cref="MayTake"/>'s gates but the side of the dock and the ownership: not stolen, banned, locked, in someone else's hands, in a machine's output or (unless <paramref name="risky"/>) next to a source of harm.</summary>
        private static bool Loose(Item item, Character rescuer, bool risky)
        {
            if (item.Removed || item.Illegitimate || item.ParentInventory?.Locked == true || ItemBans.Banned(item.Prefab) || Armory.IsLocked(item, rescuer)) { return false; }
            var root = item.GetRootInventoryOwner();
            if (root is Character holder && holder != rescuer) { return false; }
            return root == rescuer || !(Fabrication.NotForTaking(item) || (!risky && Hazards.Unsafe(item)));
        }

        /// <summary>The home place the item lies in (the sub or the holder's for one carried).</summary>
        private static HomePlace Lying(Item item) => HomeScope.PlaceOf(item.Submarine ?? item.GetRootInventoryOwner()?.Submarine);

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
            // 2.22.2 §21.2 (missingwhy): the first gate per remedy instead ("在 Brady 身上", "留給危急的人"), counted for the round.
            if (missing && Reasons(rescuer, patient, count: true) is string reasons) { why = reasons + (why.StartsWith(MissingHead) ? why.Substring(MissingHead.Length) : why); }
            else if (missing && MedicalKnowledge.Brief(patient, rescuer) is string brief) { why += $"｜{brief}"; }
            // Once per patient and reason for the whole crew (2.20.3: nine bots each said the same every minute, 450 lines a session).
            var said = (patient, NoteKey(why));
            if (notedReason.TryGetValue(said, out double before) && now - before < ReasonEvery) { return; }
            if (notedReason.Count > 256) { notedReason.Clear(); }
            notedReason[said] = now;
            Log.Line($"[CWP 急救] {rescuer.Name} 不去處理 {(rescuer == patient ? "自己" : patient.Name)}（生命 {AIObjectiveRescueAll.GetVitalityFactor(patient):0}%）：{why}", Color.Orange);
        }

        public static string Summary() =>
            (!Settings.Enabled ? "急救不空轉：關閉" : $"急救不空轉：沒東西可用而不去 {skipped} 次、放棄後暫停 {waits} 次（{Settings.Wait:0} 秒）、危急的再去處理 {retries} 次") +
            $"｜{Resuscitation.Summary()}｜{MemoSuitable.Summary()}｜急救判定快取命中 {(CacheAsks == 0 ? "-" : $"{100.0 * CacheHits / CacheAsks:0}%")}";
    }
}
