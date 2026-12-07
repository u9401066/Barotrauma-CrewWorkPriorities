using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The pure rules of watchful waiting, kept apart so that the self-test can check each of them on made-up numbers:
    /// a measured rate, the time to a level, the verdict, how long a turned verdict holds, when a watch has stalled, when
    /// a sample is a new hit, the fold over what an item would treat, and the crew's reserve of last doses.
    /// </summary>
    internal static partial class Watch
    {
        /// <summary>Why a watched affliction is watched or treated (<see cref="Why"/>).</summary>
        internal enum Reason { Watch, Exempt, Above, Soon, Fresh, Rising, Stalled }

        /// <summary>
        /// A fresh wound (no trend yet) is only watched up to this share of its limit: without a trend a wound close to
        /// the limit may as well be growing, so it is treated.
        /// </summary>
        internal const float FreshShare = 0.75f;
        /// <summary>A watched affliction has to shrink at least this much every recheck, or it is treated.</summary>
        internal const float MinShrink = 0.5f;
        /// <summary>A rise of this much from one second to the next is a new hit: its trend starts over.</summary>
        internal const float JumpMin = 2f;

        /// <summary>
        /// Change per second: the newest sample at or before <paramref name="now"/> against the newest one at least
        /// <paramref name="span"/> seconds older (samples oldest first). NaN while the history is shorter than that.
        /// Checked by cwp:selftest.
        /// </summary>
        internal static float Rate(IReadOnlyList<(double At, float Value)> samples, double now, double span)
        {
            if (samples == null) { return float.NaN; }
            int last = samples.Count - 1;
            while (last >= 0 && samples[last].At > now) { last--; }
            if (last < 1) { return float.NaN; }
            var end = samples[last];
            for (int i = last - 1; i >= 0; i--)
            {
                double elapsed = end.At - samples[i].At;
                if (elapsed >= span && elapsed > 0.0) { return (float)((end.Value - samples[i].Value) / elapsed); }
            }
            return float.NaN;
        }

        /// <summary>
        /// Seconds until <paramref name="strength"/> reaches <paramref name="limit"/> at <paramref name="rate"/> per
        /// second, up or down: 0 when it is there, infinite when the rate is unknown, zero or heading away from it.
        /// Checked by cwp:selftest.
        /// </summary>
        internal static float SecondsTo(float strength, float rate, float limit)
        {
            float gap = limit - strength;
            if (gap == 0f) { return 0f; }
            if (float.IsNaN(rate) || rate == 0f || (gap > 0f) != (rate > 0f)) { return float.PositiveInfinity; }
            return gap / rate;
        }

        /// <summary>
        /// The verdict for one affliction on the watch list: <see cref="Reason.Watch"/> (give nothing yet) only while the
        /// patient isn't in danger otherwise (<paramref name="urgent"/>), it is under <paramref name="below"/>, the time
        /// left before it or the patient turns harmful (<paramref name="secondsLeft"/>) is at least
        /// <paramref name="within"/>, and it isn't rising faster than <paramref name="minRise"/> a second. With no trend
        /// yet (<paramref name="rate"/> NaN, a fresh wound) only when it is clearly under the limit
        /// (<see cref="FreshShare"/>). Checked by cwp:selftest.
        /// </summary>
        internal static Reason Why(float strength, float below, float rate, float minRise, double secondsLeft, double within, bool urgent)
        {
            if (urgent) { return Reason.Exempt; }
            if (strength >= below) { return Reason.Above; }
            if (secondsLeft < within) { return Reason.Soon; }
            if (float.IsNaN(rate)) { return strength <= below * FreshShare ? Reason.Watch : Reason.Fresh; }
            return rate > minRise ? Reason.Rising : Reason.Watch;
        }

        /// <summary>Watch it first, spend nothing (<see cref="Why"/> says so). Checked by cwp:selftest.</summary>
        internal static bool WatchFirst(float strength, float below, float rate, float minRise, double secondsLeft, double within, bool urgent) =>
            Why(strength, below, rate, minRise, secondsLeft, within, urgent) == Reason.Watch;

        /// <summary>
        /// Once the verdict said "treat", it stays so for <paramref name="hold"/> seconds after it last said so: a trend
        /// near the margin doesn't flip the patient between watched and treated from second to second. Checked by cwp:selftest.
        /// </summary>
        internal static bool StaysTreating(double sinceTreat, double hold) => sinceTreat < hold;

        /// <summary>
        /// A watched affliction that hasn't shrunk by <see cref="MinShrink"/> over a whole recheck: it isn't healing (low
        /// immunity, a dirty dressing), so waiting longer saves nothing. Checked by cwp:selftest.
        /// </summary>
        internal static bool Stalled(float fromStrength, float strength, double watchedFor, double recheck) =>
            watchedFor >= recheck && fromStrength - strength < MinShrink;

        /// <summary>A rise this sudden is a new hit, not the course of the wound: its trend starts over. Checked by cwp:selftest.</summary>
        internal static bool Jumped(float before, float now) => now - before >= JumpMin;

        /// <summary>
        /// The fold over what an item would treat where it is asked about: true when there is at least one such
        /// affliction and every one of them is being watched (then the item isn't offered there). Checked by cwp:selftest.
        /// </summary>
        internal static bool EveryTargetWatched(IEnumerable<bool> watched)
        {
            bool any = false;
            foreach (bool w in watched)
            {
                if (!w) { return false; }
                any = true;
            }
            return any;
        }

        /// <summary>
        /// The patient needs the last doses: in danger (critical or urgent by the forecast), down, serious by Neurotrauma's
        /// signs, a player ordered first aid, or the item is for something that isn't known to heal by itself
        /// (<paramref name="minor"/> false). Checked by cwp:selftest.
        /// </summary>
        internal static bool Needed(bool critical, bool down, bool serious, bool ordered, bool minor) => critical || down || serious || ordered || !minor;

        /// <summary>
        /// For the reserve of last doses: an affliction on the watch list is minor (the last dose may wait) only while it
        /// is under the level where it turns harmful (<paramref name="turns"/>), isn't rising faster than
        /// <paramref name="minRise"/> a second, won't get there within <paramref name="within"/> seconds, none of the row's
        /// unless holds (blood loss for a bleeding) and its watch hasn't stalled: the same parts of the verdict that make
        /// the watch say "treat" (an infection rising towards sepsis gets the last ointment). Unknown rate (a fresh wound):
        /// minor. Checked by cwp:selftest.
        /// </summary>
        internal static bool Minor(float strength, float turns, float rate, float minRise, double secondsToTurns, double within, bool unless, bool gaveUp) =>
            !unless && !gaveUp && strength < turns && !(rate > minRise) && secondsToTurns >= within;

        /// <summary>
        /// The crew's reserve keeps this item from the patient: the last <paramref name="reserve"/> aboard of something
        /// used up (never a reusable device, <see cref="Passengers.Rationed"/>), for a patient who doesn't need it. None
        /// aboard: nothing to keep (vanilla's own "I need X" stays as it was). Checked by cwp:selftest.
        /// </summary>
        internal static bool Kept(int aboard, int reserve, bool device, bool needed) =>
            !needed && reserve > 0 && aboard > 0 && Passengers.Rationed(aboard, reserve, device);

        /// <summary>"約 9 分鐘", "約 45 秒" (rounded to 5 s, at least 5). Checked by cwp:selftest.</summary>
        internal static string Eta(double seconds) =>
            seconds < 90.0 ? $"約 {Math.Max(Math.Round(seconds / 5.0) * 5.0, 5.0):0} 秒" : $"約 {Math.Round(seconds / 60.0):0} 分鐘";
    }
}
