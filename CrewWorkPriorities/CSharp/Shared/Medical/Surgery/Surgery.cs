using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 病床 (treatment beds; phase 1 of surgery, Neurotrauma only). Neurotrauma's hospital bed and operating table give
    /// everyone within 2 m (medical.xml &lt;Station&gt;: safe surgery and artificial ventilation), whether lying on it or
    /// not; vanilla bots never use them. Now a downed crewmate who is better off there (medical.xml &lt;Bed&gt;: respiratory
    /// arrest, shock under a sedative, and with &lt;Surgery surgery&gt; what only surgery cures) is dragged next to the bed
    /// by the medic who comes for them (AIObjectiveToBed, from the rescue's own Act), or by a stretcher helper when the
    /// medic is busy; a conscious bot that needs it walks there and tries to lie down (AIObjectiveWalkToBed). Only when the
    /// trip is short and safe and nothing in place comes first (Surgery.Needs.cs: <see cref="Decide"/>; Surgery.InPlace.cs).
    /// The drag keeps hold by vanilla's rules (Surgery.Grip.cs: through a hatch, on a ladder). A carrier called away drops
    /// the patient (never on a ladder), a patient pushed out is brought back (Surgery.Guard.cs). Players are never moved,
    /// only told. Phase 2 (&lt;Surgery operate&gt;, on by default): a medic operates on a bot by the bed, or a really
    /// unconscious one where no bed can be used (Surgery.Operate.cs, AIObjectiveOperate), and always closes.
    /// </summary>
    internal static partial class Surgery
    {
        internal static Module Register() => new Module("病床與手術")
        {
            Tick = (m, c) => Update(),
            Release = LetGoOfPatients,
            Sections = new[] { new SettingsSection("Surgery", Settings.Load), new SettingsSection("Consent", LoadConsent) },
            // 2.22.6 K2 (SPEC-2.22.6 §3.9): RescueActPrefix, GiveTreatmentPostfix and RescuePriorityPostfix are called from the
            // merged AIObjectiveRescue patches (Medical/Patches/RescuePatches), in their old order.
        };

        /// <summary>&lt;Surgery&gt;: beds (phase 1) and operating (phase 2).</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>medical.xml &lt;Bed kind="ventilate"&gt; rows (respiratory arrest).</summary>
            public static bool Ventilate = true;
            /// <summary>&lt;Bed kind="shock"&gt; rows.</summary>
            public static bool Shock = true;
            /// <summary>"off", "downed" or "all": who is put by the bed for what only surgery cures.</summary>
            public static string SurgeryMode = "downed";
            public static bool Walk = true;
            public static bool Lie = true;
            public static bool Stretcher = true;
            /// <summary>Dragging keeps full physics (shared with &lt;OutsideRescue fullphysics&gt;).</summary>
            public static bool FullPhysics = true;
            public static bool TellPlayers = true;
            /// <summary>Arrived within this share of a station's range; kept within <see cref="Keep"/>.</summary>
            public static float Reach = 0.75f, Keep = 0.9f;
            public static float Margin = 20f, Wait = 180f, Recall = 600f, Cooldown = 60f;
            /// <summary>Longest drag (s) for what only surgery cures.</summary>
            public static float SurgeryEta = 60f;
            /// <summary>Phase 2: bots operate (medical.xml &lt;Operation&gt;); on by default since live run 133. Off: patients are only put by the bed.</summary>
            public static bool Operate = true;
            /// <summary>"unconscious": a really unconscious patient with no usable bed is operated on where they are; "never".</summary>
            public static string InPlace = "unconscious";
            /// <summary>Least medical (Neurotrauma's surgery skill) to open and close; to drill, put in implants.</summary>
            public static float SkillOpen = 30f, SkillDeep = 45f;
            /// <summary>The &lt;Operation&gt; ids bots may do (null: all of them).</summary>
            public static HashSet<string> Procedures;
            /// <summary>A surgical kit's tools count (used as its buttons do); consumables are always real items.</summary>
            public static bool Kit = true;
            /// <summary>Someone else closes a patient left open; after this long without the surgeon (s).</summary>
            public static bool CloseUp = true;
            public static float CloseUpDelay = 6f;
            /// <summary>Stop and close at this traumatic shock.</summary>
            public static float ShockAbort = 25f;
            /// <summary>Uses of a step without effect before giving it up.</summary>
            public static int MaxAttempts = 2;
            /// <summary>2.20.7: a passenger or dweller under full care who is down is operated on like a crewmate (false: only the crew, as before).</summary>
            public static bool Outsiders = true;
            /// <summary>2.20.7: someone in arrest (or out of breath) is never dragged for surgery, and only those a bot will operate on are (false: 2.20.6's drag).</summary>
            public static bool ArrestFirst = true;
            /// <summary>2.21.2: a player at a bed or operating table at home, or down there, is operated on (false: players never, as before).</summary>
            public static bool Players = true;
            /// <summary>2.21.2: in peace the operating tables get a gas tank and a filter, and a surgical kit is kept in their room (false: as before).</summary>
            public static bool Prep = true;
            /// <summary>2.25.1: bots carry a downed player to a bed or operating table (false: treated and operated on where he lies).</summary>
            public static bool CarryPlayers = true;
            /// <summary>2.26.0: docked and calm, an awake bot is called to the table for broken ribs, neck or skull (false: 2.25.2, never).</summary>
            public static bool Elective = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Ventilate = r.Bool("ventilate", true);
                Shock = r.Bool("shock", true);
                SurgeryMode = r.Choice("surgery", "downed", "off", "downed", "all");
                Walk = r.Bool("walk", true);
                Lie = r.Bool("lie", true);
                Stretcher = r.Bool("stretcher", true);
                FullPhysics = r.Bool("fullphysics", true);
                TellPlayers = r.Bool("tellplayers", true);
                Reach = r.Float("reach", 0.75f, 0.3f, 0.95f);
                Keep = Math.Max(Reach, r.Float("keep", 0.9f, 0.3f, 1f));
                Margin = r.Float("margin", 20f, 0f, 120f);
                Wait = r.Float("wait", 180f, 30f, 900f);
                Recall = r.Float("recall", 600f, 60f, 3600f);
                Cooldown = r.Float("cooldown", 60f, 10f, 600f);
                SurgeryEta = r.Float("surgeryeta", 60f, 10f, 600f);
                Operate = r.Bool("operate", true);
                InPlace = r.Choice("inplace", "unconscious", "unconscious", "never");
                SkillOpen = r.Float("skillopen", 30f, 30f, 100f);
                SkillDeep = Math.Max(SkillOpen, r.Float("skilldeep", 45f, 45f, 100f));
                string procedures = (r.Text("procedures") ?? "all").Trim();
                Procedures = procedures.Length == 0 || procedures.Equals("all", StringComparison.OrdinalIgnoreCase) ? null
                    : procedures.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.ToLowerInvariant()).ToHashSet();
                Kit = r.Bool("kit", true);
                CloseUp = r.Bool("closeup", true);
                CloseUpDelay = r.Float("closeupdelay", 6f, 3f, 15f);
                ShockAbort = r.Float("shockabort", 25f, 10f, 30f);
                MaxAttempts = r.Int("maxattempts", 2, 1, 4);
                Outsiders = r.Bool("outsiders", true);
                ArrestFirst = r.Bool("arrestfirst", true);
                Players = r.Bool("players", true);
                Prep = r.Bool("prep", true);
                CarryPlayers = r.Bool("carryplayers", true);
                Elective = r.Bool("elective", true);
            }
        }

        internal enum How { Medic, Stretcher, Walk }
        internal enum Stage { Moving, Parked, Waiting }

        /// <summary>One patient's way to a bed and stay there (what a transfer objective can't keep: vanilla resets it).</summary>
        internal sealed class Job
        {
            public Character Patient, Carrier;
            /// <summary>2.25.1: the player who has the patient in his hands, and where they were when he took them.</summary>
            public Character HeldBy;
            public Vector2 HeldAt;
            public Station Station;
            public How How;
            public Need Need;
            public Stage Stage;
            public double Started, Arrived = double.NaN, ConfirmAt = double.NaN, NeedGoneSince = double.NaN, Unclaimed = double.NaN;
            public double WaitUntil = double.NaN, DropPendingSince = double.NaN, NextCheck;
            /// <summary>The carrier's first grip on the patient (NaN: still walking over): the drag's timeout counts from here.</summary>
            public double DragStarted = double.NaN;
            /// <summary>The carrier's climb with the patient began (its rescue outranks others for at most 5 s of it).</summary>
            public double ClimbSince = double.NaN;
            /// <summary>Seconds the carrier may take to reach the patient (its distance at the start, at a slow walk).</summary>
            public float Eta, StartDistance, ApproachLimit = float.PositiveInfinity;
            /// <summary>The current carrier's real drops, failed walks; grips vanilla undid at once; times the patient hung in a hatch.</summary>
            public int LostGrips, GoToFailures, LieTries, Slips, Hangs;
            /// <summary>Whose counters these are: a new carrier starts from nothing (in run 133 the medic took over a helper's 4 drops).</summary>
            public Character CountedFor;
            public string Failure;
            public bool Confirmed;
            public AIObjectiveWalkToBed Walker;

            // A ventilation transfer suspends the medic's rescue. Give it less time to stand still than the
            // navigator's first replan (8 s). Keep the sample on the job when vanilla rebuilds the sub-objective.
            private const double StillFor = 4.0;
            private const float DragStep = 50f;
            private double advancedAt = double.NaN;
            private Vector2 patientAnchor, carrierAnchor;

            internal double VentilationRetryAt { get; private set; }

            internal void ResetProgress()
            {
                advancedAt = double.NaN;
                VentilationRetryAt = 0.0;
            }

            /// <summary>Motion of the ship, the carrier alone or a swinging body is not progress. A detour counts.</summary>
            internal bool DragStalled(double now, Vector2 patientAt, Vector2 carrierAt, Vector2 bedAt)
            {
                var body = patientAt - bedAt;
                var hands = carrierAt - bedAt;
                if (double.IsNaN(advancedAt) || (Vector2.DistanceSquared(body, patientAnchor) >= DragStep * DragStep &&
                    Vector2.DistanceSquared(hands, carrierAnchor) >= DragStep * DragStep))
                {
                    advancedAt = now;
                    patientAnchor = body;
                    carrierAnchor = hands;
                }
                if (now - advancedAt >= StillFor)
                {
                    VentilationRetryAt = now + AirwayFirstFor;
                    return true;
                }
                return false;
            }
        }

        private static Dictionary<Character, Job> jobs => Mine.jobs;
        /// <summary>No new transfer for this patient before then (after a failure).</summary>
        private static Dictionary<Character, double> cooldowns => Mine.cooldowns;
        /// <summary>A conscious bot that waited for surgery in vain: not sent again for that reason before then.</summary>
        private static Dictionary<(Character, Identifier), double> recalls => Mine.recalls;
        /// <summary>The last reason per patient for not moving them (logged on change).</summary>
        private static Dictionary<Character, string> notes => Mine.notes;
        /// <summary>When each reason was last printed per patient: one flapping between two reasons is said every 30 s at most.</summary>
        private static Dictionary<(Character, string), double> printed => Mine.printed;
        /// <summary>dropped: let go by the guard (a carrier called away, a parked or operated patient); released: held by someone doing something else.</summary>
        private static ref int dragged => ref Mine.dragged;
        private static ref int stretchered => ref Mine.stretchered;
        private static ref int walked => ref Mine.walked;
        private static ref int stopped => ref Mine.stopped;
        private static ref int failed => ref Mine.failed;
        private static ref int dropped => ref Mine.dropped;
        private static ref int released => ref Mine.released;
        private static ref double nextTick => ref Mine.nextTick;
        private static ref double nextGuard => ref Mine.nextGuard;
        private static ref double nextStations => ref Mine.nextStations;

        /// <summary>The last round goes, or CWP is unloaded in mid-round: nobody is dragged, led or kept in a bed by a job that is no more.</summary>
        private static void LetGoOfPatients()
        {
            foreach (var job in jobs.Values.ToList()) { ReleaseAll(job); }
        }

        /// <summary>Beds are in use: switched on, CWP on and in charge, and medical.xml knows a station (Neurotrauma).</summary>
        internal static bool Active => Settings.Enabled && Config.Enabled && Config.IsAuthority && MedicalKnowledge.Station != null;

        /// <summary>From the per-bot tick: the guard twice a second, the rest once a second for the whole crew.</summary>
        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.DueNow(ref nextGuard, now, 0.5)) { return; }
            try
            {
                if (!Active)
                {
                    if (jobs.Count > 0) { foreach (var job in jobs.Values.ToList()) { EndJob(job, "病床功能關閉"); } }
                    // Nothing counts as "by a bed" while off (the stretcher and the guard look at the stations).
                    stations.Clear();
                    // A patient left open still gets closed.
                    if (ops.Count > 0 && now >= nextTick) { nextTick = now + 1.0; Operations(now, start: false); }
                    return;
                }
                Guard(now);
                if (!Cadence.DueNow(ref nextTick, now, 1.0)) { return; }
                if (now >= nextStations)
                {
                    nextStations = now + 5.0;
                    RefreshStations();
                }
                Examine(now);
                Jobs(now);
                ElectiveStep(now);
                if (Settings.Walk) { Walks(now); }
                if (Settings.TellPlayers) { CallPlayers(now); }
                AskPlayersToCarry(now);
                Operations(now, start: true);
                // 2.22.8 (8M-2 (1), 8S-2): the promise check and the station's hurt players.
                WatchPromises(now);
                StationPatients(now);
            }
            catch (Exception e) { ModLog.Error("Surgery.Update", e); }
        }

        internal static Job JobOf(Character patient) => patient != null && jobs.TryGetValue(patient, out var job) ? job : null;

        /// <summary>Parked by a bed (downed or waiting).</summary>
        internal static bool Parked(Character p) => JobOf(p) is Job j && j.Stage != Stage.Moving;

        /// <summary>Being dragged to a bed by someone.</summary>
        internal static bool Carried(Character p) => JobOf(p) is Job j && j.Stage == Stage.Moving && j.Carrier != null;

        /// <summary>A conscious bot on its way to or waiting by a bed (Casualty leaves it alone).</summary>
        internal static bool Walking(Character c) => JobOf(c) is Job j && j.How == How.Walk;

        /// <summary>For cwp_status.</summary>
        public static string Summary()
        {
            if (!Settings.Enabled) { return "病床：關閉"; }
            if (MedicalKnowledge.Station == null) { return "病床：沒有 Neurotrauma（medical.xml 沒有 <Station>），不動作"; }
            if (stations.Count == 0) { return "病床：船上沒有會給 safesurgery 的設備"; }
            double now = GameClock.Now;
            var beds = stations.GroupBy(s => Storage.HullName(s.Hull)).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key);
            var parked = jobs.Values.Where(j => j.Stage != Stage.Moving)
                .Select(j => $"{j.Patient.Name}（{j.Need?.Why ?? "?"}{(j.Stage == Stage.Waiting && !double.IsNaN(j.Arrived) ? $" {(now - j.Arrived) / 60.0:0}:{(now - j.Arrived) % 60.0:00}" : "")}）").ToList();
            var moving = jobs.Values.Where(j => j.Stage == Stage.Moving)
                .Select(j => j.Carrier != null ? $"{j.Carrier.Name} 把 {j.Patient.Name} 拖去病床" : $"{j.Patient.Name} 等人拖去病床").ToList();
            return $"病床：{stations.Count} 張（{string.Join("、", beds)}）｜送上床：醫官拖 {dragged}、擔架 {stretchered}、自己走 {walked}、中途停 {stopped}、失敗 {failed}、放下 {dropped}、放開 {released}" +
                $"{(parked.Count > 0 ? $"｜在床邊：{string.Join("、", parked)}" : "")}{(moving.Count > 0 ? $"｜正在：{string.Join("、", moving)}" : "")}{OpSummary()}{ElectiveSummary()}";
        }

        /// <summary>
        /// Why a patient isn't taken to a bed now, logged when it changes (null clears it). A reason printed for this
        /// patient in the last 30 s isn't printed again (two reasons taking turns), but it is still the last one.
        /// </summary>
        internal static void Note(Character patient, string why)
        {
            if (patient == null) { return; }
            if (why == null)
            {
                notes.Remove(patient);
                return;
            }
            if (notes.TryGetValue(patient, out var last) && last == why) { return; }
            if (notes.Count > 128) { notes.Clear(); }
            notes[patient] = why;
            double now = GameClock.Now;
            if (printed.TryGetValue((patient, why), out double at) && now - at < 30.0) { return; }
            if (printed.Count > 256) { printed.Clear(); }
            printed[(patient, why)] = now;
            Log.Detail(LogArea.Medical, $"[CWP 病床] {patient.Name} 不送病床：{why}", Color.LightBlue);
        }

        private static string Room(Hull hull) => Storage.HullName(hull);
    }
}
