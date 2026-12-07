using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The pure rules of 無效治療, kept apart so that the self-test can check each of them on made-up numbers: the
    /// margin a fall has to beat, whether one application worked, the verdict with what can't be judged, a new hit and
    /// the level judged after repeats, the settle time, when two failures are two applications, when a pair is given up on, what overlaps, how far another mod's
    /// item is ranked down, and where an item comes from.
    /// </summary>
    internal static partial class Efficacy
    {
        /// <summary>What one application showed: it helped, it did nothing more than the natural course, or nothing can be said.</summary>
        internal enum Outcome { Worked, Failed, Unknown }

        /// <summary>
        /// Where an item's claim to treat comes from (<see cref="Classify"/>; Derived: it declares nothing and its own
        /// effects were read, Derivation).
        /// </summary>
        internal enum Origin { Other, Table, Native, Foreign, Derived }

        /// <summary>A fall has to be at least this much (and <see cref="FallShare"/> of the strength) to count.</summary>
        internal const float MinFall = 1f;
        internal const float FallShare = 0.05f;
        /// <summary>A growing affliction: slowing its growth by this share over the settle time counts as a fall.</summary>
        internal const float RiseShare = 0.4f;
        /// <summary>Neurotrauma updates every 2 s: an effect over a duration is judged this long after it ends.</summary>
        internal const float AfterDuration = 2f;
        /// <summary>Nothing waits longer than this for its verdict, whatever the item's duration.</summary>
        internal const float MaxSettle = 30f;
        /// <summary>Two failures closer together than this are the same moment (two medics at once), counted once.</summary>
        internal const double MinApart = 2.0;
        /// <summary>Failures (never a success) before a pair is given up on for the round.</summary>
        internal const int GiveUpAfter = 2;

        /// <summary>The fall that counts for an affliction this strong: 5 % of it, at least 1. Checked by cwp:selftest.</summary>
        internal static float Margin(float before) => Math.Max(MinFall, before * FallShare);

        /// <summary>
        /// The application worked: a state it is known to make appeared (<paramref name="markerAppeared"/>), or the
        /// affliction ended at least <paramref name="margin"/> below where its natural course (<paramref name="naturalRate"/>
        /// per second before the application; NaN: unknown, taken as steady) would have taken it in
        /// <paramref name="seconds"/>. A growing one only has to grow <see cref="RiseShare"/> less (an antibiotic slows an
        /// infection), if that is less than the margin. Checked by cwp:selftest.
        /// </summary>
        internal static bool Worked(float before, float after, float naturalRate, double seconds, float margin, bool markerAppeared)
        {
            if (markerAppeared) { return true; }
            float rate = float.IsNaN(naturalRate) ? 0f : naturalRate;
            float course = rate * (float)seconds;
            float expected = Math.Max(before + course, 0f);
            float need = rate > 0f ? Math.Min(margin, RiseShare * course) : margin;
            return expected - after >= need;
        }

        /// <summary>
        /// The verdict on one application. <paramref name="byFall"/>: the item claims to lower the affliction (false: a
        /// temporary measure or a step, which only makes a state); <paramref name="byMarker"/>: a state it is known to make
        /// was looked for and could have shown. Not worked is a failure only when that could be seen: for a state-only
        /// claim when its state was looked for; for a fall when there was something to fall, the natural course wouldn't
        /// have cleared it anyway, and (course unknown) it didn't rise. Checked by cwp:selftest.
        /// </summary>
        internal static Outcome Judge(float before, float after, float naturalRate, double seconds, float margin, bool markerAppeared, bool byFall, bool byMarker)
        {
            if (Worked(before, after, naturalRate, seconds, margin, markerAppeared)) { return Outcome.Worked; }
            if (!byFall) { return byMarker ? Outcome.Failed : Outcome.Unknown; }
            if (before <= margin) { return Outcome.Unknown; }
            bool known = !float.IsNaN(naturalRate);
            if (known && Math.Max(before + naturalRate * (float)seconds, 0f) <= margin) { return Outcome.Unknown; }
            if (!known && after > before + margin) { return Outcome.Unknown; }
            return Outcome.Failed;
        }

        /// <summary>
        /// Seconds after an application before it is judged: the setting, or as long as the item acts (its longest status
        /// effect) and one Neurotrauma update after, at most <see cref="MaxSettle"/>. Checked by cwp:selftest.
        /// </summary>
        internal static float SettleFor(float settle, float duration) => Math.Max(settle, Math.Min(duration + AfterDuration, MaxSettle));

        /// <summary>
        /// A rise during the settle time is a new hit (nothing can be judged) only when it goes past where the affliction
        /// stood before the doses (<paramref name="before"/>), not just past the last sample: an item Neurotrauma undoes
        /// (lowered from 50 to 30, worked out back to 50 at its next update) jumps by 20 from the last sample, and was
        /// then never judged, so never given up on. Checked by cwp:selftest.
        /// </summary>
        internal static bool NewHit(float before, float last, float now) => Watch.Jumped(Math.Max(before, last), now);

        /// <summary>
        /// The level an application is judged by: the higher of <paramref name="level"/> and the strength right before a
        /// repeat of the same item (<paramref name="beforeRepeats"/>, NaN: none). A sample taken just after a repeat, before
        /// Neurotrauma put the level back, read as "worked" and protected the pair for the round. Checked by cwp:selftest.
        /// </summary>
        internal static float WithRepeats(float level, float beforeRepeats) => float.IsNaN(beforeRepeats) ? level : Math.Max(level, beforeRepeats);

        /// <summary>A failure counts as another application: at least <see cref="MinApart"/> after the last one counted. Checked by cwp:selftest.</summary>
        internal static bool CountsAsNew(double lastFailureAt, double appliedAt) => appliedAt - lastFailureAt >= MinApart;

        /// <summary>Given up on for the round: <see cref="GiveUpAfter"/> failures and it never worked. Checked by cwp:selftest.</summary>
        internal static bool Ineffective(int failures, bool everWorked) => !everWorked && failures >= GiveUpAfter;

        /// <summary>
        /// Another application falls inside one still waiting for its verdict (from its time to its settle time): then
        /// neither is judged, as nobody can tell which did what. Checked by cwp:selftest.
        /// </summary>
        internal static bool Overlaps(double firstAt, double firstUntil, double secondAt) => secondAt >= firstAt && secondAt <= firstUntil;

        /// <summary>
        /// How far another mod's item is scaled for one affliction where a proven item (medical.xml, Neurotrauma) is also
        /// on the list: vanilla's rescuer scores an item as its list value times its suitability against the affliction,
        /// so the foreign item's score is brought to at most <paramref name="weight"/> times the proven one's
        /// (<paramref name="provenScore"/>), and never above <paramref name="weight"/> of its own. Checked by cwp:selftest.
        /// </summary>
        internal static float ForeignScale(float value, float factor, float provenScore, float weight)
        {
            float own = value * factor;
            if (provenScore <= 0f || own <= 0f) { return weight; }
            return Math.Min(weight, weight * provenScore / own);
        }

        /// <summary>
        /// Where an item comes from: a row in medical.xml first, then Neurotrauma (its package, an add-on's, or an item
        /// Neurotrauma runs code for), then another package's item claiming an affliction a mod defines or overrides.
        /// Checked by cwp:selftest.
        /// </summary>
        internal static Origin Classify(bool inTable, bool native, bool claimsForeign) =>
            inTable ? Origin.Table : native ? Origin.Native : claimsForeign ? Origin.Foreign : Origin.Other;
    }
}
