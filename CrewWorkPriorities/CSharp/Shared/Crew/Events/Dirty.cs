// contract 2.22.2 C0 (SPEC-2.22.2.md §2.8). Frozen after C0 (areas are appended, never renumbered).
namespace CrewWorkPriorities
{
    /// <summary>What an event touched, for consumers that re-run only when their areas changed (flags).</summary>
    [System.Flags]
    internal enum DirtyArea
    {
        /// <summary>Nothing.</summary>
        None = 0,
        /// <summary>Items and stocks.</summary>
        Items = 1,
        /// <summary>Patients and medicine.</summary>
        Medical = 2,
        /// <summary>The board (offers, leases, incidents, lanes, routes).</summary>
        Board = 4,
        /// <summary>Damage (hulls, gaps, doors, water).</summary>
        Damage = 8,
        /// <summary>Fire.</summary>
        Fire = 16,
        /// <summary>The crew (deaths, dockings).</summary>
        Crew = 32,
        /// <summary>Player orders.</summary>
        Orders = 64,
    }

    /// <summary>
    /// Dirty versions (SPEC-2.22.2 §2.8): one counter per area, bumped by <see cref="ShipEvents.Publish"/> (or a direct
    /// <see cref="Mark"/>). A consumer keeps the version it last used and re-runs when the sum of its areas moved.
    /// </summary>
    internal static partial class Dirty
    {
        /// <summary>The counters, by bit of <see cref="DirtyArea"/>.</summary>
        private static long[] versions => Mine.versions;

        /// <summary>Bumps every area in <paramref name="area"/>.</summary>
        public static void Mark(DirtyArea area)
        {
            for (int bit = 0; bit < versions.Length; bit++)
            {
                if (((int)area & (1 << bit)) != 0) { versions[bit]++; }
            }
        }

        /// <summary>The sum of the versions of every area in <paramref name="area"/> (moves when any of them was marked).</summary>
        public static long Version(DirtyArea area)
        {
            long sum = 0;
            for (int bit = 0; bit < versions.Length; bit++)
            {
                if (((int)area & (1 << bit)) != 0) { sum += versions[bit]; }
            }
            return sum;
        }

        /// <summary>Round start: every version back to 0.</summary>
        internal static void Reset() => System.Array.Clear(versions, 0, versions.Length);
    }
}
