// contract 2.22.2 C0 (SPEC-2.22.2.md §2.5). Owner after fan-out: K4. Wiring (integrator) connects Leases.Blocked to Blocked
// when K4 merges; C0 leaves Leases.Blocked null (the base: nothing is blocked).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The failure memory (SPEC-2.22.2 §2.5): the same bot is kept off the same task for a while after its lease ended for a
    /// cause (Cooldowns). One table that replaces the features' own back-offs over 2.22.2–2.22.6. C0 stubs.
    /// </summary>
    internal static class FailMemory
    {
        /// <summary>Why <paramref name="bot"/> must not take <paramref name="key"/> at <paramref name="now"/> (null: it may). C0 stub: always may.</summary>
        public static string Blocked(Character bot, WorkKey key, double now) => null;

        /// <summary>Remembers that <paramref name="bot"/>'s lease on <paramref name="key"/> ended with <paramref name="cause"/>. C0 stub: forgets.</summary>
        public static void Note(Character bot, WorkKey key, EndCause cause, double now, string why = null) { }

        /// <summary>Round start: forgets everything.</summary>
        public static void Reset() { }
    }
}
