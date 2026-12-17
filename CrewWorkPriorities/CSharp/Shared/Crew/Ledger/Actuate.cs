// contract 2.22.0 (base commit). Owner after fan-out: P3 invariants (the record, the journal line and I5's input). The API is
// frozen: P4 asks May before the ascend writes the helm, and reports every helm write (HelmWatch's hold included) to Wrote.
// TODO(P3): keep the writes (a small ring per round) and expose them to the I5 monitor.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 裝置寫入 (2.22 design I5): the one gate CWP's own writes to devices go through (a helm's autopilot, later doors and
    /// switches). <see cref="May"/> says whether a player touched the device too recently; <see cref="Wrote"/> records the
    /// write (who, why, whether it was said) for the I5 monitor. It decides nothing else and moves nothing.
    /// </summary>
    internal static class Actuate
    {
        /// <summary>CWP may write <paramref name="item"/> now: no human player used it within <see cref="PlayerTouch.Window"/> seconds.</summary>
        public static bool May(Item item, double now) => item != null && PlayerTouch.Since(item, now) > PlayerTouch.Window;

        /// <summary>
        /// Records a write CWP made to <paramref name="item"/>: the mechanism that wrote (Audit.Mechanism words), why (Traditional
        /// Chinese) and whether a line was said first (<paramref name="said"/>). Stub: nothing is kept until P3.
        /// </summary>
        public static void Wrote(Item item, string mechanism, string why, bool said, double now) { }

        /// <summary>Round start: forgets the writes. Stub: nothing to forget until P3.</summary>
        internal static void Reset() { }
    }
}
