// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §6). Owner after fan-out: K2 (writes the cache; Ref R1 at the use site). Frozen:
// Querying (K3 guards the PathCost bodies with it: no logging, counting or memory while it is true) and Seconds.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Walking times from vanilla's own path finder (2.22.2 §6), per (from hull, to hull, class), filled a few searches per
    /// frame. C0 stub: never asked, never filled; <see cref="HullChart"/> answers with its own model as on the base.
    /// </summary>
    internal static class PathCache
    {
        /// <summary>
        /// True while the cache runs a vanilla path search: CWP's node-penalty postfixes must then have no side effect (no line,
        /// no count, no memory). Always false in C0.
        /// </summary>
        public static bool Querying { get; private set; }

        /// <summary>Seconds from <paramref name="bot"/> to the hull <paramref name="toHull"/> by a cached real path (NaN: not known yet; C0: never).</summary>
        public static float Seconds(Character bot, int toHull, bool running) => float.NaN;

        /// <summary>Drops every cached entry (a docking or topology change; round start). C0 stub: nothing cached.</summary>
        public static void Clear() { }
    }
}
