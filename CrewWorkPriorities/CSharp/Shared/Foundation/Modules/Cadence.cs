// contract 2.22.2 C0 (SPEC-2.22.2.md §3.2; the jitter moved to 2.22.4 with the slicer, ADDENDUM §2). Owner after fan-out: K1.
// 2.22.4 C0 (SPEC-2.22.4 §3.6 "Cadence.Due gains a per-key offset"): the caller's member and line are now passed by the
// compiler, so K1 can hash a stable per-site offset without touching any caller. C0 does not use them (no behaviour change).
// Lint R20: new module timers use this instead of a raw "if (now < next) return; next = now + step" pair.
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A module's own timer in one call (SPEC-2.22.2 §3.2): true at most once per <c>step</c> seconds. 2.22.4 K1 spreads the
    /// first due time of each timer site over the step (a fixed offset from its key, or from its member and line).
    /// </summary>
    internal static class Cadence
    {
        /// <summary>
        /// True when <paramref name="now"/> reached <paramref name="next"/>; then <paramref name="next"/> becomes now + step.
        /// <paramref name="key"/> names the timer; <paramref name="member"/> and <paramref name="line"/> are filled by the
        /// compiler (the site's identity for 2.22.4's offset; unused in C0).
        /// </summary>
        public static bool Due(ref double next, double now, double step, int key = 0,
            [CallerMemberName] string member = "", [CallerLineNumber] int line = 0)
        {
            if (now < next) { return false; }
            next = now + step;
            return true;
        }
    }
}
