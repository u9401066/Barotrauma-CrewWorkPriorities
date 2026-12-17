// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §11.4; Ref R6: HarmonyX 2.16 injects __runOriginal into postfixes). Owner after
// fan-out: K1 (the policy table, the counters, the report). The four shared postfixes take `bool __runOriginal` since C0
// and pass it to Seen; with C0 they ignore it (the base).
namespace CrewWorkPriorities
{
    /// <summary>What a CWP postfix does when another mod's prefix skipped the original (2.22.2 §11.4).</summary>
    internal enum SkipPolicy
    {
        /// <summary>Count and report, never change behaviour (the default of a method not in the table).</summary>
        Observe = 0,
        /// <summary>Expected (Neurotrauma replaces vanilla's treatment): run as usual, count, no warning.</summary>
        Expected,
        /// <summary>The postfix may only narrow the result or must not record (a put that didn't happen).</summary>
        Guard,
    }

    /// <summary>The skipped-original detection (2.22.2 §11.4): one policy per shared method, the counts, the report.</summary>
    internal static partial class Compat
    {
        /// <summary>
        /// A shared postfix saw its original run (<paramref name="ran"/>) or skipped; returns whether the postfix should act as
        /// on the base. C0 stub: always as on the base (true), nothing counted.
        /// </summary>
        internal static bool Seen(string method, bool ran) => true;

        /// <summary>The policy of a shared method ("Item.ApplyTreatment"). C0 stub: Observe.</summary>
        internal static SkipPolicy PolicyOf(string method) => SkipPolicy.Observe;
    }
}
