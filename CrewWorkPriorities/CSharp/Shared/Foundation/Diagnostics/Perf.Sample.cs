// 2.22.2 (K1, SPEC-2.22.2.md §3.1 M2): hot patches measured one call in 16. Two clock reads on every call of a patch that
// runs thousands of times a second are themselves a cost; sampling 1 in 16 and multiplying keeps the figure honest.
// APPROX: the total and the call count are scaled by 16 from the measured calls (a sampled slot's longest call and its
// over-8-ms count come from the measured calls only).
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

        /// <summary>A call of a sampled slot starts: a timestamp for every 16th call, 0 for the others (not measured).</summary>
        internal static long SampleBegin(Slot slot)
        {
            slot.Seen++;
            return slot.Seen % SampleEvery == 0 ? Stopwatch.GetTimestamp() : 0L;
        }

        /// <summary>
        /// A measured call ends: its time counts 16 times (it stands for the 15 calls not measured), its call count 16; the
        /// longest call is the measured one. Not put on the ring: a sampled call never becomes another call's part.
        /// </summary>
        internal static void SampleEnd(Slot slot, long started)
        {
            if (started == 0L) { return; }
            long took = Stopwatch.GetTimestamp() - started;
            slot.Ticks += took * SampleEvery;
            slot.Calls += SampleEvery;
            if (took * msPerTick >= SlowMs) { slot.Slow++; }
            if (took > slot.MaxTicks) { slot.MaxTicks = took; slot.MaxAt = Barotrauma.Timing.TotalTime; }
            if (took > slot.WindowMax) { slot.WindowMax = took; }
        }
    }
}
