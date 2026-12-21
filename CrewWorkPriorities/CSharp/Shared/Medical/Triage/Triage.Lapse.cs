using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.10.1 (&lt;CareFixes wearoff&gt;, play 12-21): when a temporary hold wears off. Neurotrauma's chest needle (its marker
    /// needlec at 100, 0.15 less a second: about 11 minutes) holds a pneumothorax or a tamponade below its critical strength
    /// (<see cref="Sign.HeldBy"/>); once it is out both grow about 0.5 a second (that round: tamponade 7 to 40 and
    /// pneumothorax 20 to 49 within about a minute). Nothing priced the renewal before: the patient was a Support task without
    /// a clock until the needle was gone, and the surgery call named the broken ribs. The lapse clock is the time to the
    /// sign's critical strength: what is left of the marker, then the growth.
    /// </summary>
    internal static partial class Triage
    {
        /// <summary>The chest needle's marker wears off this much a second (Neurotrauma needlec).</summary>
        internal const float NeedleDecay = 0.15f;
        /// <summary>A held chest sign grows about this much a second once the needle is out (measured in play 12-21).</summary>
        internal const float LapseGrow = 0.5f;
        /// <summary>
        /// The marker below which the needle may be put in again (medical.xml's needlerenew rows: forbids="needlec:30", about
        /// 200 seconds before it is gone); with &lt;CareFixes needlerenew&gt; off the old rows give it only once it is gone.
        /// </summary>
        internal static float RenewBelow => Fixes.CareNeedleRenew.On ? 30f : 0f;
        /// <summary>A needle seen this recently makes a held sign that is no longer held "lapsed" (not a sign that was never held).</summary>
        private const double LapseMemory = 300.0;

        private static readonly Identifier NeedleMarker = "needlec".ToIdentifier();
        private static readonly Identifier NeedleItem = "needle".ToIdentifier();
        /// <summary>When each patient last had the needle in (for "lapsed").</summary>
        private static readonly Dictionary<Character, double> needleSeen = new Dictionary<Character, double>();
        /// <summary>
        /// 2.22.10.1 review round 5 (medical-r5-2): how far below <see cref="RenewFrom"/> a held sign once counted stays counted.
        /// Neurotrauma holds it right at that strength under the needle (a tamponade at 5, a pneumothorax at 15: 4.6, 5.1 …).
        /// Review round 6 (medical-r6-1): the same band the renewal rows are offered in (MedicalKnowledge.RenewSwing).
        /// </summary>
        private const float LapseHysteresis = MedicalKnowledge.RenewSwing;
        /// <summary>
        /// Review round 5 (medical-r5-2): per patient, the needle's marker at the last look and the held signs counted for a
        /// lapse since that needle went in (the latch: a sign stays counted until the needle is renewed, the sign falls
        /// <see cref="LapseHysteresis"/> below its threshold or turns critical).
        /// </summary>
        private static readonly Dictionary<Character, (float Marker, HashSet<Identifier> Signs)> counted = new Dictionary<Character, (float, HashSet<Identifier>)>();

        /// <summary>
        /// One held sign's lapse: seconds to its critical strength, the sign, its strength, the marker left, seconds until the
        /// marker is gone, and the strength it counts from (<see cref="RenewFrom"/>; review round 5: a latched sign may be a
        /// little below it).
        /// </summary>
        internal readonly struct Lapse
        {
            public readonly double Seconds, Wears;
            public readonly string Sign;
            public readonly Identifier Affliction;
            public readonly float Strength, Marker, From;

            public Lapse(double seconds, double wears, string sign, Identifier affliction, float strength, float marker, float from)
            {
                Seconds = seconds;
                Wears = wears;
                Sign = sign;
                Affliction = affliction;
                Strength = strength;
                Marker = marker;
                From = from;
            }

            /// <summary>The marker is gone: the sign grows now.</summary>
            public bool Lapsed => Marker <= 0f;
        }

        /// <summary>
        /// The pure rule (checked by cwp:selftest): seconds until a held sign at <paramref name="strength"/> reaches
        /// <paramref name="critical"/>: the <paramref name="marker"/> left at <paramref name="decay"/> a second, then the
        /// growth at <paramref name="grow"/> a second. Infinity: no decay, no growth, or no critical strength.
        /// </summary>
        internal static double LapseSeconds(float marker, float decay, float strength, float critical, float grow) =>
            decay <= 0f || grow <= 0f || float.IsInfinity(critical) ? double.PositiveInfinity
                : Math.Max(0f, marker) / decay + Math.Max(0f, critical - strength) / grow;

        /// <summary>
        /// The soonest lapse on this patient (null: none, the switch off, Neurotrauma's signs not in use): every sign the chest
        /// needle holds, from its serious strength and below its critical one, with the needle in, or out after it was in
        /// within <see cref="LapseMemory"/> seconds. Review round 4 (medical-r4-2): and from the strength the needle may be put
        /// in for it at all (<see cref="RenewFrom"/>: a pneumothorax 15, not its serious 5), so nobody is told to renew what no
        /// row lets anyone renew. Review round 5 (medical-r5-2): a sign counted once stays counted while the needle is in
        /// (<see cref="Counted"/>), so the needle holding it right at that strength doesn't flip the renewal every second.
        /// </summary>
        internal static Lapse? LapseOf(Character c)
        {
            if (!Fixes.CareWearOff.On || c?.CharacterHealth == null || c.IsDead || !VitalsActive) { return null; }
            float marker = MedicalKnowledge.Strongest(c, NeedleMarker);
            double now = Timing.TotalTime;
            if (marker > 0f)
            {
                if (needleSeen.Count > 128) { needleSeen.Clear(); }
                needleSeen[c] = now;
            }
            else if (!needleSeen.TryGetValue(c, out double seen) || now - seen > LapseMemory)
            {
                counted.Remove(c);
                return null;
            }
            var signs = Latch(c, marker);
            Lapse? best = null;
            foreach (var s in Rows)
            {
                if (s.Stops || NeedleMarker != s.HeldBy) { continue; }
                var id = s.Id.ToIdentifier();
                float x = MedicalKnowledge.Strongest(c, id), from = RenewFrom(id, s.Serious);
                if (!Counted(signs, id, x, from, s.Critical)) { continue; }
                double t = LapseSeconds(marker, NeedleDecay, x, s.Critical, LapseGrow);
                if (best == null || t < best.Value.Seconds) { best = new Lapse(t, Math.Max(0f, marker) / NeedleDecay, s.Name, id, x, marker, from); }
            }
            return best;
        }

        /// <summary>
        /// Review round 5 (medical-r5-2): this patient's latched signs, emptied when the needle was renewed (its marker went up
        /// since the last look).
        /// </summary>
        private static HashSet<Identifier> Latch(Character c, float marker)
        {
            if (!counted.TryGetValue(c, out var known) || marker > known.Marker + 1f)
            {
                if (counted.Count > 128) { counted.Clear(); }
                known.Signs ??= new HashSet<Identifier>();
                known.Signs.Clear();
            }
            counted[c] = (marker, known.Signs);
            return known.Signs;
        }

        /// <summary>
        /// Review round 5 (medical-r5-2): a held sign at <paramref name="x"/> counts for a lapse from <paramref name="from"/> and
        /// below <paramref name="critical"/>; once counted it stays counted down to <see cref="LapseHysteresis"/> below
        /// <paramref name="from"/>. Updates the latch (checked by cwp:selftest).
        /// </summary>
        internal static bool Counted(HashSet<Identifier> signs, Identifier id, float x, float from, float critical)
        {
            bool on = x > 0f && x < critical && (x >= from || (signs.Contains(id) && x >= from - LapseHysteresis));
            if (on) { signs.Add(id); }
            else { signs.Remove(id); }
            return on;
        }

        /// <summary>
        /// 2.22.10.1 review round 4 (medical-r4-2): the strength from which a held sign counts for a lapse: its serious strength,
        /// or higher where the needle's own Treat rows for it (medical.xml, no step required first) start later (the lowest
        /// <c>from</c> of them: a pneumothorax 15, a tamponade 5).
        /// </summary>
        private static float RenewFrom(Identifier affliction, float serious)
        {
            float from = float.PositiveInfinity;
            foreach (var r in MedicalKnowledge.RemediesFor(affliction))
            {
                if (r.Item == NeedleItem && string.IsNullOrEmpty(r.Requires)) { from = Math.Min(from, r.From); }
            }
            return float.IsInfinity(from) ? serious : Math.Max(serious, from);
        }

        /// <summary>
        /// 2.22.10.1 review round 6 (medical-r6-3): the strength a held sign is reported at while the lapse latch counts it:
        /// the strength it counts from (<see cref="RenewFrom"/>, a tamponade 5), so a plan built from the patient's findings
        /// (Surgery.Findings) keeps the drain the surgery call promised on Neurotrauma's low step. 0: not counted now.
        /// </summary>
        internal static float HeldFrom(Character c, Identifier affliction)
        {
            if (LapseOf(c) == null || !counted.TryGetValue(c, out var known) || known.Signs == null || !known.Signs.Contains(affliction)) { return 0f; }
            foreach (var s in Rows)
            {
                if (!s.Stops && NeedleMarker == s.HeldBy && affliction == s.Id) { return RenewFrom(affliction, s.Serious); }
            }
            return 0f;
        }

        /// <summary>Seconds to the soonest lapse (+infinity: none).</summary>
        internal static double LapseClock(Character c) => LapseOf(c) is Lapse l ? l.Seconds : double.PositiveInfinity;

        /// <summary>
        /// A hold may be renewed now (its marker below <see cref="RenewBelow"/>) or has worn off: its renewal is life work (the
        /// Treat task, the errand over the dock). 2.22.10.1 review (medical-r1-6): tied to the renewal, not to a lapse within 300 s,
        /// which made the patient a Life task with nothing to give for about 30 s of every needle.
        /// </summary>
        internal static bool WearingOff(Character c) => LapseOf(c) is Lapse l && (l.Lapsed || l.Marker < RenewBelow);

        /// <summary>
        /// 2.22.10.1 review round 7 (medical-r7-2): the sign whose hold wears off now (<see cref="WearingOff"/>), or empty. A
        /// tamponade held at 5-7 is below its acute strength and the forecast names no cause at full vitality, yet Assess marks
        /// the needle missing for it: CarePlan.MissingNow counts it as a life affliction, so the crisis craft makes the needle
        /// before the old one runs out, not about 70 s after (12-21). Off (&lt;CareFixes wearoff&gt;): no lapse, empty.
        /// </summary>
        internal static Identifier RenewingSign(Character c) =>
            LapseOf(c) is Lapse l && (l.Lapsed || l.Marker < RenewBelow) ? l.Affliction : Identifier.Empty;

        /// <summary>
        /// The affliction is held by a marker on the patient now (the needle in the chest): the crew knows it is there although
        /// it may be below the scanner's threshold (a tamponade held at 7 shows only from 10). False with the switch off.
        /// </summary>
        internal static bool HeldNow(Character c, Identifier affliction)
        {
            if (!Fixes.CareWearOff.On || c?.CharacterHealth == null) { return false; }
            foreach (var s in Rows)
            {
                if (s.HeldBy.Length > 0 && affliction == s.Id && MedicalKnowledge.Strongest(c, s.HeldBy.ToIdentifier()) > 0f) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 2.22.10.1 review round 7 (correct-r7-1, medical-r7-1): the identifier is the marker of a hold that wears off
        /// (<see cref="Sign.HeldBy"/> of a sign it doesn't stop: needlec), for MedicalKnowledge's renewal rows.
        /// </summary>
        internal static bool IsHoldMarker(Identifier id)
        {
            if (id.IsEmpty) { return false; }
            foreach (var s in Rows)
            {
                if (!s.Stops && s.HeldBy.Length > 0 && id == s.HeldBy) { return true; }
            }
            return false;
        }

        /// <summary>The patient's deadline for the board: the death forecast or, sooner, a hold's lapse or (a downed player) the round's end.</summary>
        internal static double Deadline(Character c) => Math.Min(Of(c).Death, Math.Min(LapseClock(c), RoundLeft(c)));

        /// <summary>Round start.</summary>
        private static void ResetLapse()
        {
            needleSeen.Clear();
            counted.Clear();
        }

        /// <summary>Forget this patient's latched signs (Triage.Forget: the test harness sets afflictions within the frame).</summary>
        private static void ForgetLapse(Character c) => counted.Remove(c);
    }
}
