// contract 2.22.2 C0 (SPEC-2.22.2.md §3.2; the jitter moved to 2.22.4 with the slicer, ADDENDUM §2). Owner after fan-out: K1.
// Lint R20: new module timers use this instead of a raw "if (now < next) return; next = now + step" pair.
namespace CrewWorkPriorities
{
    /// <summary>
    /// A module's own timer in one call (SPEC-2.22.2 §3.2): true at most once per <c>step</c> seconds. 2.22.2 has no jitter
    /// (the key is reserved for 2.22.4's spreading of timers over frames), so it behaves exactly like the raw pattern.
    /// </summary>
    internal static class Cadence
    {
        /// <summary>
        /// True when <paramref name="now"/> reached <paramref name="next"/>; then <paramref name="next"/> becomes now + step.
        /// <paramref name="key"/> names the timer (unused until 2.22.4).
        /// </summary>
        public static bool Due(ref double next, double now, double step, int key = 0)
        {
            if (now < next) { return false; }
            next = now + step;
            return true;
        }
    }
}
