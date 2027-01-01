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

        /// <summary>How long a verdict holds: the supply index's period (2.22.10.2 K1: SupplySource.IndexSeconds, one clock).</summary>
        private const double CacheTime = SupplySource.IndexSeconds;
        private const double NoteEvery = 60.0;
        private const string MissingHead = "身上和船上拿得到的地方都沒有能用的東西";

        private static Dictionary<(Character, Character), (double At, bool Can)> cache => Mine.cache;
        private static Dictionary<(Character, Character), double> noted => Mine.noted;
        private static ref int skipped => ref Mine.skipped;
        private static ref int waits => ref Mine.waits;
        private static ref int retries => ref Mine.retries;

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
            if ((Patients.NeedsNoItem(patient) && !DownNeedsItems(patient)) || (Passengers.TreatedNow(patient) && !Passengers.Charted(patient))) { return true; }
            double now = GameClock.Now;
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
                if (quiet) { return Usable(rescuer, patient) || ToBed(rescuer, patient); }
                known = (now, CanGive(rescuer, patient, out string across) || ToBed(rescuer, patient));
                if (cache.Count > 512) { cache.Clear(); }
                cache[key] = known;
                if (!known.Can)
                {
                    skipped++;
                    // Only what heals by itself (Watch): watched, not "nothing usable" (with the trend and how long it takes).
                    if (Patients.LeftToHeal(patient)) { Note(rescuer, patient, now, $"先觀察：{Watch.Text(patient)}", watched: true); }
                    else { Note(rescuer, patient, now, MissingHead + across, missing: true); }
                }
            }
            return known.Can;
        }

        private static Dictionary<(Character, Character), double> retried => Mine.retried;

        /// <summary>
        /// From the first-aid dispatch (TaskSpawner), every few seconds for each patient on a rescuer's ignore list (vanilla
        /// never takes a patient it gave up on again): back on the list only when the patient is urgent, or (review round 6,
        /// medical-r6-2) a hold on him wears off (Triage.WearingOff: an abandoned needle renewal), and this gate lets the
        /// rescuer go now (<see cref="Allow"/>: the same verdict as the target check, so a rescue isn't started only to be
        /// refused or emptied again). Said once a minute per pair.
        /// </summary>
        internal static bool Retry(Character rescuer, Character patient)
        {
            if (rescuer == null || patient == null || patient.Removed || patient.IsDead || !(Patients.IsUrgent(patient) || Triage.WearingOff(patient)) ||
                !Allow(rescuer, patient)) { return false; }
            double now = GameClock.Now;
            if (!retried.TryGetValue((rescuer, patient), out double last) || now - last >= NoteEvery)
            {
                if (retried.Count > 128) { retried.Clear(); }
                retried[(rescuer, patient)] = now;
                retries++;
                Log.Line($"[CWP 急救] {rescuer.Name} 再去處理 {(rescuer == patient ? "自己" : patient.Name)}（危急：{Patients.UrgencyOf(patient) ?? (Triage.WearingOff(patient) ? "要換針" : "?")}）", Color.LightBlue);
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
            var ask = GateAsk(rescuer, patient);
            if (usable.Any(p => p.Value > 0f && SupplySource.Has(p.Key, ask)))
            {
                // 2.22.10.1 review (correct-r1-1): something minor at hand doesn't stand in for the life-saver across the dock.
                BringAcross(rescuer, patient, usable, lifeOnly: true);
                return true;
            }
            Borrow(rescuer, patient, usable);
            across = BringAcross(rescuer, patient, usable, lifeOnly: false) ? "（碼頭另一側的正在送過來）" : Across(rescuer, patient, usable);
            return false;
        }

        /// <summary>Something that would help now is carried or may be taken aboard (<see cref="CanGive"/> without asking for a loan).</summary>
        private static bool Usable(Character rescuer, Character patient)
        {
            var usable = new Dictionary<Identifier, float>();
            // A probe for every bot and patient: the life-savers' "goes for them first" line is the real rescuer's, not this.
            Resuscitation.Probing++;
            try { MedicalKnowledge.Lookup(patient.CharacterHealth, usable, rescuer, null); }
            finally { Resuscitation.Probing--; }
            var ask = GateAsk(rescuer, patient);
            return usable.Any(p => p.Value > 0f && SupplySource.Has(p.Key, ask));
        }

        /// <summary>
        /// With our station joined: what would help that lies on the other side of the dock, out of the treatment's reach
        /// (the station's own, <see cref="MedicalKnowledge.StationStock"/>, for a patient on the sub; the crew's for one in
        /// the station), for the log: someone has to bring it over or carry the patient.
        /// </summary>
        private static string Across(Character rescuer, Character patient, Dictionary<Identifier, float> usable)
        {
            if (HomeScope.Station == null || !HomeScope.Joined) { return ""; }
            bool inStation = SupplySource.SideOf(GateAsk(rescuer, patient)) == HomePlace.Station;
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
            foreach (var (id, value) in usable.OrderByDescending(p => p.Value))
            {
                var items = SupplySource.Copies(id);
                if (value <= 0f || items.Count == 0) { continue; }
                if (!items.Any(i => i.GetRootInventoryOwner() is Character holder && holder != rescuer && holder != patient && Patients.IsCrew(holder) && !holder.IsDead)) { continue; }
                string name = ItemPrefab.Prefabs.TryGet(id, out var prefab) ? prefab.Name.Value : id.Value;
                // 2.21.0 g2: a life-saver is asked for in a fight too (Lending's life flag), with the CPR runner on.
                bool life = Resuscitation.Settings.Runner && Resuscitation.IsLifeSaver(id, patient);
                // An unreachable or protected copy of the strongest medicine need not stop a second choice.
                if (Lending.Request(rescuer, $"med{id}", name, i => i.Prefab.Identifier == id && i.Condition > 0f &&
                    (self || i.GetRootInventoryOwner() != patient) && !patient.Removed && !patient.IsDead,
                    GameClock.Now, life: life) != Lending.Reply.None) { return; }
            }
        }

        /// <summary>Its current objective is combat (a self-loan waits: Lending's own rule keeps a fight from asking too).</summary>
        private static bool Fighting(Character bot) => (bot.AIController as HumanAIController)?.ObjectiveManager?.IsCurrentObjective<AIObjectiveCombat>() == true;

        private static Dictionary<Character, (double At, bool Can)> treatable => Mine.treatable;

        /// <summary>
        /// Someone could give this patient something now: a caregiver at home who can work (aboard, or in our station while it
        /// is home), or the patient (a managed bot) itself. At most <see cref="CacheTime"/> old. False: nothing aboard helps
        /// that anyone may take (the casualty care
        /// then stops making the patient wait by the medic, and the medical report says what is missing).
        /// </summary>
        internal static bool Treatable(Character patient)
        {
            if (patient?.CharacterHealth == null || patient.IsDead) { return false; }
            double now = GameClock.Now;
            if (treatable.TryGetValue(patient, out var known) && now >= known.At && now - known.At < CacheTime) { return known.Can; }
            if (treatable.Count > 128) { treatable.Clear(); }
            bool can = false;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !Patients.IsCrew(c) || c.IsIncapacitated || !c.IsBot) { continue; }
                if (c != patient && !(WorldState.IsCaregiver(c) && HomeScope.IsHome(c.Submarine))) { continue; }
                var usable = new Dictionary<Identifier, float>();
                MedicalKnowledge.Lookup(patient.CharacterHealth, usable, c, null);
                var ask = GateAsk(c, patient);
                if (usable.Any(p => p.Value > 0f && SupplySource.Has(p.Key, ask))) { can = true; break; }
            }
            treatable[patient] = (now, can);
            return can;
        }

        /// <summary>
        /// The rescuer carries one, or may take one where the treatment happens (by the patient when known, else where the
        /// rescuer is). The medical knowledge asks the same before a first step: a bandage is only worth it when the cast after it
        /// can be had. 2.22.10.2 K1: an adapter on the one supply rule (SupplySource.Has with <see cref="GateAsk"/>), kept for the
        /// callers outside the rescue gate until they ask SupplySource themselves (the integration deletes it).
        /// </summary>
        internal static bool Reachable(Identifier id, Character rescuer, Character patient = null) => rescuer != null && SupplySource.Has(id, GateAsk(rescuer, patient));

        /// <summary>
        /// 2.22.10.2 K1: the rescue gate's supply question: the rescuer takes it for the patient by vanilla's search on the
        /// treatment's side (never over the dock: that is <see cref="BringAcross"/>'s errand); with a patient, a life is at stake,
        /// so next to a source of harm is the last resort of a life-critical one (2.22.10.1's LastResort, review 12-09). Without a
        /// patient, the rescuer's own side and nothing over the dock (2.22.10.1's Reachable(id, rescuer)). On behalf of the
        /// patient's Help errand, so the copy its runner claimed is no gate for the rescue it is brought to.
        /// </summary>
        internal static SupplyAsk GateAsk(Character rescuer, Character patient) =>
            new SupplyAsk(rescuer, rescuer, patient, null, DrawNeed.Rescue, life: patient != null).WithKey(patient != null ? Resuscitation.HelpKey(patient) : default);

        private static Dictionary<(Character, string), double> notedReason => Mine.notedReason;
        private const double ReasonEvery = 300.0;

        /// <summary>The reason without its numbers (a strength that drifts isn't a new reason). Checked by cwp:selftest.</summary>
        internal static string NoteKey(string why) => new string((why ?? "").Where(ch => !char.IsDigit(ch)).ToArray());

        private static void Note(Character rescuer, Character patient, double now, string why, bool missing = false, bool watched = false)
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
            string who = rescuer == patient ? "自己" : patient.Name;
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(patient);
            // 2.26.0: leaving a small wound to heal is as it should be, no problem for the player to look at. (Each line is written
            // out in its own call: inspect.ps1 texts follows the words of a reason only a few steps from there.)
            if (watched) { Log.Detail(LogArea.Medical, $"[CWP 急救] {rescuer.Name} 不去處理 {who}（生命 {vitality:0}%）：{why}", Color.LightBlue); }
            else { Log.Problem(LogArea.Medical, $"[CWP 急救] {rescuer.Name} 不去處理 {who}（生命 {vitality:0}%）：{why}", Color.Orange); }
        }

        public static string Summary() =>
            (!Settings.Enabled ? "急救不空轉：關閉" : $"急救不空轉：沒東西可用而不去 {skipped} 次、放棄後暫停 {waits} 次（{Settings.Wait:0} 秒）、危急的再去處理 {retries} 次") +
            $"｜{Resuscitation.Summary()}｜{MemoSuitable.Summary()}｜急救判定快取命中 {(CacheAsks == 0 ? "-" : $"{100.0 * CacheHits / CacheAsks:0}%")}";
    }
}
