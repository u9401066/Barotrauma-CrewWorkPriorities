using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 先觀察再治療 (watchful waiting, 2.20.5). With Neurotrauma most small wounds heal by themselves (a laceration of 18
    /// is gone in nine minutes), yet the medic used a bandage, a suture or an ointment on each the moment it showed, and
    /// the medicine was gone when someone was really hurt. Now an affliction medical.xml lists in &lt;Watch&gt; (opt-in;
    /// what isn't listed is treated as before) is watched instead of treated while it is under its limit, isn't rising,
    /// isn't close to the level where it turns harmful, keeps shrinking, and the patient is in no danger otherwise (not
    /// critical, urgent, down or off duty by Neurotrauma's signs, not an escort passenger, and players only with
    /// players="true"). Its trend is sampled once a second for the crew (only what is listed, per limb; while Efficacy
    /// judges treatments also what something is known to treat, for that trend alone), and the verdict
    /// is worked out then (<see cref="Why"/>, pure); a "treat" holds for <see cref="Settings.Hold"/> seconds. A rescuer
    /// with a player's first-aid order watches nothing. Everything reads it at one place, MedicalKnowledge: a watched
    /// affliction is no reason to go (NeedsCare), nothing is offered for it (Adjust), the reports say "觀察中" and never
    /// count it as missing medicine, and the rescue gate says "先觀察". Also the crew's reserve of last doses (Watch.Reserve.cs).
    /// </summary>
    internal static partial class Watch
    {
        internal static Module Register() => new Module("先觀察再治療") { Tick = (m, c) => Update(), Sections = new[] { new SettingsSection("Watch", Settings.Load) } };

        /// <summary>&lt;Watch&gt;: watching small wounds that heal by themselves, and the reserve of last doses.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>A rise faster than this (per minute) counts as rising.</summary>
            public static float Rise = 1f;
            /// <summary>Once turned to "treat", not watched again for this many seconds.</summary>
            public static float Hold = 60f;
            /// <summary>A watched affliction has to shrink within this many seconds (a row's recheck overrides it).</summary>
            public static float Recheck = 120f;
            /// <summary>Players' wounds are watched too.</summary>
            public static bool Players = true;
            /// <summary>The last this many of a medicine aboard are kept for whoever is in danger (0: off).</summary>
            public static int Reserve = 1;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Rise = r.Float("rise", 1f, 0.1f, 30f);
                Hold = r.Float("hold", 60f, 0f, 600f);
                Recheck = r.Float("recheck", 120f, 30f, 1800f);
                Players = r.Bool("players", true);
                Reserve = r.Int("reserve", 1, 0, 10);
            }
        }

        /// <summary>One medical.xml &lt;Watch&gt; row: an affliction that heals by itself while it is small.</summary>
        internal sealed class Row
        {
            public Identifier Affliction;
            /// <summary>Watched only under this strength.</summary>
            public float Below;
            /// <summary>Where it turns harmful (grows, infects): treated when it would get there within <see cref="Within"/> seconds.</summary>
            public float Turns;
            public float Within = 60f;
            /// <summary>Seconds within which it has to shrink (0: the setting).</summary>
            public float Recheck;
            /// <summary>Never watched while one of these holds (forbids grammar: "bloodloss:20").</summary>
            public string Unless = "";
            public string Why = "";
        }

        /// <summary>Dev harness only: watching off (every scenario but "watch" counts on immediate treatment).</summary>
        internal static ref bool TestOff => ref Mine.TestOff;

        /// <summary>The trend is the change over this many seconds (Neurotrauma updates every 2 or 4 s).</summary>
        private const double Span = 30.0;
        /// <summary>Samples kept per affliction (one a second).</summary>
        private const int MaxSamples = 45;

        /// <summary>One watched affliction on one patient (on one limb): its samples and its verdict.</summary>
        private sealed class Track
        {
            public Character Patient;
            public Row Row;
            public readonly List<(double At, float Value)> Samples = new List<(double, float)>();
            public bool Watched, GaveUp;
            public Reason Why = Reason.Fresh;
            public float Rate = float.NaN;
            public double TreatAt = double.NegativeInfinity, FromAt;
            public float FromStrength;
            public double Seen;
        }

        private static Dictionary<Affliction, Track> tracks => Mine.tracks;
        /// <summary>How many afflictions each patient has watched (recounted once a second, kept current in between).</summary>
        private static Dictionary<Character, int> watching => Mine.watching;
        /// <summary>When a watch on the patient last turned to "treat" (the rescue gate doesn't wait then).</summary>
        private static Dictionary<Character, double> ended => Mine.ended;
        private static List<(Character Patient, Affliction Affliction, Track Track)> turned => Mine.turned;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref int healed => ref Mine.healed;
        private static ref int turns => ref Mine.turns;

        internal static bool On => Settings.Enabled && !TestOff && Config.Enabled && Config.IsAuthority;

        /// <summary>
        /// From the per-bot tick: once a second, samples every listed affliction on the crew and decides. While treatments
        /// are judged (Efficacy, 2.20.5) also what something is known to treat, for its trend only (no row: nothing is
        /// watched or decided for it), whether watching is on or not.
        /// </summary>
        public static void Update()
        {
            bool trends = Efficacy.On;
            if (!On && !trends) { return; }
            double now = GameClock.Now;
            if (!Cadence.DueNow(ref nextUpdate, now, 1.0)) { return; }
            bool rows = On && MedicalKnowledge.HasWatchRows;
            if (!rows && !trends) { return; }
            foreach (var c in Character.CharacterList)
            {
                if (!Patient(c)) { continue; }
                bool? exempt = null;
                foreach (var a in c.CharacterHealth.GetAllAfflictions())
                {
                    if (a.Strength <= 0f) { continue; }
                    var row = rows ? MedicalKnowledge.WatchRow(a.Identifier) : null;
                    if (row == null && !(trends && Efficacy.Trended(a))) { continue; }
                    if (!tracks.TryGetValue(a, out var t)) { tracks[a] = t = new Track { Patient = c, Row = row }; }
                    Sample(t, now, a.Strength);
                    if (row == null) { continue; }
                    t.Row ??= row;
                    exempt ??= Exempt(c);
                    Evaluate(t, a, now, exempt.Value);
                }
            }
            foreach (var (a, t) in tracks.Where(p => p.Value.Seen < now).ToList())
            {
                tracks.Remove(a);
                if (t.Watched && !t.Patient.IsDead) { healed++; }
            }
            watching.Clear();
            foreach (var t in tracks.Values) { if (t.Watched) { watching[t.Patient] = watching.GetValueOrDefault(t.Patient) + 1; } }
            Speak(now);
        }

        /// <summary>
        /// Someone whose afflictions are sampled: a patient with routine care (<see cref="Patients.Routine"/>: the crew, and
        /// since 2.20.7 the passengers and the dwellers the crew treats, for the trends; nothing is watched on them, <see cref="Exempt"/>).
        /// </summary>
        private static bool Patient(Character c) => c != null && c.CharacterHealth != null && Patients.Routine(c);

        /// <summary>
        /// Nothing is watched on this patient: in danger otherwise (critical, urgent, down, off duty by Neurotrauma's
        /// signs: something grows or rises), a passenger or a dweller (rationed by Passengers instead), or a player while
        /// players="false".
        /// </summary>
        private static bool Exempt(Character c) =>
            c.IsIncapacitated || Patients.Outsider(c) || (!Settings.Players && Patients.IsPlayerPatient(c)) ||
            Triage.Critical(c) || Triage.Urgent(c) || Triage.VitalsOf(c).OffDuty;

        private static void Sample(Track t, double now, float strength)
        {
            t.Seen = now;
            // A new hit: the course so far says nothing about the wound it is now.
            if (t.Samples.Count > 0 && Jumped(t.Samples[t.Samples.Count - 1].Value, strength)) { t.Samples.Clear(); }
            t.Samples.Add((now, strength));
            while (t.Samples.Count > MaxSamples) { t.Samples.RemoveAt(0); }
        }

        /// <summary>The verdict for one tracked affliction now, with the hold, the recheck and what changed (for the log).</summary>
        private static void Evaluate(Track t, Affliction a, double now, bool exempt)
        {
            var row = t.Row;
            float rate = Rate(t.Samples, now, Span);
            var outlook = Triage.Of(t.Patient);
            double left = Math.Min(SecondsTo(a.Strength, rate, row.Turns), Math.Min(outlook.Unconscious, outlook.Death));
            var why = t.GaveUp ? Reason.Stalled : Why(a.Strength, row.Below, rate, Settings.Rise / 60f, left, row.Within,
                exempt || MedicalKnowledge.WatchUnless(row, t.Patient.CharacterHealth));
            double recheck = row.Recheck > 0f ? row.Recheck : Settings.Recheck;
            bool TooLittle(float strength) => strength < MedicalKnowledge.CareFrom(a, t.Patient.CharacterHealth);
            if (why == Reason.Watch && t.Watched && now - t.FromAt >= recheck)
            {
                // 2.26.0: so little that nobody would treat it can't shrink by MinShrink either (an infection of 0.3, play 12-23):
                // no verdict on it, the look starts anew.
                if (TooLittle(t.FromStrength) && TooLittle(a.Strength)) { (t.FromAt, t.FromStrength) = (now, a.Strength); }
                // Not smaller after a whole recheck: it isn't healing, and won't be watched again.
                else if (Stalled(t.FromStrength, a.Strength, now - t.FromAt, recheck)) { why = Reason.Stalled; t.GaveUp = true; }
                else { (t.FromAt, t.FromStrength) = (now, a.Strength); }
            }
            if (why != Reason.Watch) { t.TreatAt = now; }
            bool watched = why == Reason.Watch && !StaysTreating(now - t.TreatAt, Settings.Hold);
            if (watched && !t.Watched)
            {
                (t.FromAt, t.FromStrength) = (now, a.Strength);
                // Counted at once (a fresh wound asked about between two samplings), recounted every second.
                watching[t.Patient] = watching.GetValueOrDefault(t.Patient) + 1;
            }
            if (!watched && t.Watched)
            {
                watching[t.Patient] = Math.Max(watching.GetValueOrDefault(t.Patient) - 1, 0);
                ended[t.Patient] = now;
                // "Now to be treated" only of what will be: under that strength nothing follows.
                if (!TooLittle(a.Strength))
                {
                    turns++;
                    turned.Add((t.Patient, a, t));
                }
            }
            (t.Watched, t.Why, t.Rate) = (watched, why, rate);
        }

        /// <summary>
        /// The track of one affliction, looked at the first time it is asked about if the second's sampling hasn't seen it
        /// yet (a fresh wound): otherwise it would count as "treat" for up to a second and the medic would set off.
        /// </summary>
        private static Track TrackOf(Character patient, Affliction a)
        {
            if (a == null) { return null; }
            if (tracks.TryGetValue(a, out var t)) { return t; }
            if (!On || !Patient(patient) || a.Strength <= 0f || MedicalKnowledge.WatchRow(a.Identifier) is not Row row) { return null; }
            double now = GameClock.Now;
            tracks[a] = t = new Track { Patient = patient, Row = row };
            Sample(t, now, a.Strength);
            Evaluate(t, a, now, Exempt(patient));
            return t;
        }

        /// <summary>
        /// The affliction's trend now (change per second over <paramref name="span"/> seconds, <see cref="Rate"/>), from the
        /// samples kept here; NaN when it isn't sampled or the history is shorter (Efficacy's natural course before a treatment).
        /// </summary>
        internal static float TrendOf(Affliction a, double span) =>
            a != null && tracks.TryGetValue(a, out var t) ? Rate(t.Samples, GameClock.Now, span) : float.NaN;

        /// <summary>
        /// This affliction is being watched: nothing is given for it now. <paramref name="user"/> (may be null): a rescuer
        /// under a player's first-aid order watches nothing.
        /// </summary>
        internal static bool Watched(Character patient, Affliction a, Character user)
        {
            if (!On || patient == null || TrackOf(patient, a) is not Track t || !t.Watched) { return false; }
            return !Ordered(user);
        }

        /// <summary>
        /// For the reserve of last doses (MedicalKnowledge.MinorHere): this listed affliction is minor now by its trend
        /// (<see cref="Minor"/>, the same trend and stall the verdict uses).
        /// </summary>
        internal static bool MinorNow(Character patient, Affliction a, Row row)
        {
            if (patient == null || a == null || row == null) { return false; }
            var t = TrackOf(patient, a);
            float rate = t == null ? float.NaN : Rate(t.Samples, GameClock.Now, Span);
            return Minor(a.Strength, row.Turns, rate, Settings.Rise / 60f, SecondsTo(a.Strength, rate, row.Turns), row.Within,
                MedicalKnowledge.WatchUnless(row, patient.CharacterHealth), t?.GaveUp == true);
        }

        /// <summary>The rescuer has a player's first-aid order: the player wants it done now.</summary>
        internal static bool Ordered(Character user) =>
            user?.AIController is HumanAIController ai && ai.ObjectiveManager.HasOrder<AIObjectiveRescueAll>();

        /// <summary>Something on the patient is being watched.</summary>
        internal static bool Any(Character patient) => On && patient != null && watching.GetValueOrDefault(patient) > 0;

        /// <summary>
        /// All the patient needs is being watched: something is, and nothing else needs care (MedicalKnowledge.NeedsCare
        /// leaves out what is watched). The medic doesn't stand by for them, a rescue of them is done, and (2.26.0) their
        /// vitality alone is no life in danger (Patients.HealsAlone). NeedsCare is kept half a second, so it is asked first.
        /// </summary>
        internal static bool WatchOnly(Character patient) => On && !MedicalKnowledge.NeedsCare(patient) && (Any(patient) || LooksOver(patient));

        /// <summary>
        /// Nothing watched yet: a wound of this very second isn't sampled, so it is looked at now (<see cref="TrackOf"/>), or a
        /// fresh scratch would be a life in danger until the next sampling. True: something is watched now.
        /// </summary>
        private static bool LooksOver(Character patient)
        {
            if (patient?.CharacterHealth == null || !MedicalKnowledge.HasWatchRows) { return false; }
            foreach (var a in patient.CharacterHealth.GetAllAfflictions()) { TrackOf(patient, a); }
            return Any(patient);
        }

        /// <summary>A watch on the patient turned to "treat" at or after <paramref name="since"/>.</summary>
        internal static bool EndedAfter(Character patient, double since) => patient != null && ended.TryGetValue(patient, out double at) && at >= since;

        public static string Summary()
        {
            if (!Settings.Enabled) { return "先觀察再治療：關閉"; }
            var now = tracks.Values.Where(t => t.Watched).GroupBy(t => t.Patient).Select(g => $"{g.Key.Name} {g.Count()} 處").ToList();
            return $"先觀察再治療：{(TestOff ? "測試中關閉｜" : "")}觀察中 {(now.Count == 0 ? "沒有" : string.Join("、", now))}｜自己好了 {healed} 處｜轉為治療 {turns} 次｜{ReserveSummary()}";
        }
    }
}
