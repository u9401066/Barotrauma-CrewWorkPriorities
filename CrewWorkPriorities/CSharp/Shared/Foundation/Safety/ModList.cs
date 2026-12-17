// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §11.1). Owner after fan-out: K1.
namespace CrewWorkPriorities
{
    /// <summary>
    /// The enabled-mod snapshot (2.22.2 §11.1): written at start next to the previous one, with the prefab owners; a package
    /// enabled last time and missing now is said in red. C0 stub: nothing is written or said.
    /// </summary>
    internal static class ModList
    {
        /// <summary>At plugin start: writes the snapshot and compares it with the last one. C0 stub: nothing.</summary>
        public static void Snapshot() { }

        /// <summary>The packages enabled last time and missing now ("X（Steam 123）"); C0 stub: none.</summary>
        public static string MissingLine() => "";
    }
}
