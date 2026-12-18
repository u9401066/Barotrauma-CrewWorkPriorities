// 2.22.2 (K1, SPEC-2.22.2.md §3.1 M2): hot patches measured one call in 16. Two clock reads on every call of a patch that
// runs thousands of times a second are themselves a cost; sampling 1 in 16 and multiplying keeps the figure honest.
// APPROX: the total and the call count are scaled by 16 from the measured calls (a sampled slot's longest call and its
// over-8-ms count come from the measured calls only).
// 2.22.4 (K1, §11; <RuntimeFixes patchclock>, latched per round in PatchClock): every call is measured and counts once, and a
// call outside the frame mark's spans is added to the frame meter (APPROX A24 is then not needed for the round).
using System.Diagnostics;

namespace CrewWorkPriorities
{
    /// <summary>Sampled timing for the hottest patches (2.22.2 §3.1 M2): <see cref="SampleBegin"/> / <see cref="SampleEnd"/>.</summary>
    internal static partial class Perf
    {
        /// <summary>One call in this many is measured.</summary>
        private const int SampleEvery = 16;

        /// <summary>
        /// A sampled slot (made on first use). Timing lines only (SPEC §3.1 M2): listed by cwp_perf like a part, never added to
        /// the share or the round's longest call, because the patch may run inside a feature's own timed call (a module asking
        /// vanilla for treatments) and would then be counted twice.
        /// </summary>
        internal static Slot Sampled(string name)
        {
            var slot = Of(name);
            slot.Sampled = true;
            slot.Detail = true;
            return slot;
        }

        /// <summary>A call of a sampled slot starts: a timestamp for every 16th call (every call with the patch clock), 0 for the others.</summary>
        internal static long SampleBegin(Slot slot)
        {
            slot.Seen++;
            if (slot.Seen % SampleEvery == 0) { return Stopwatch.GetTimestamp(); }
            if (!PatchClock.On) { return 0L; }
            PatchClock.CountExtra();
            return Stopwatch.GetTimestamp();
        }

        /// <summary>
        /// A measured call ends: its time counts 16 times (it stands for the 15 calls not measured), its call count 16; the
        /// longest call is the measured one (with the patch clock: once each). Not put on the ring: a sampled call never
        /// becomes another call's part.
        /// </summary>
        internal static void SampleEnd(Slot slot, long started)
        {
            if (started == 0L) { return; }
            long end = Stopwatch.GetTimestamp();
            long took = end - started;
            // With the patch clock every call is measured: it counts once, and outside the spans it joins the frame meter.
            int weight = PatchClock.On ? 1 : SampleEvery;
            if (PatchClock.On && FrameMark.Depth == 0) { FrameMark.Outside(started, end); }
            slot.Ticks += took * weight;
            slot.Calls += weight;
            if (took * msPerTick >= SlowMs) { slot.Slow++; }
            if (took > slot.MaxTicks) { slot.MaxTicks = took; slot.MaxAt = Barotrauma.Timing.TotalTime; }
            if (took > slot.WindowMax) { slot.WindowMax = took; }
        }
    }
}
