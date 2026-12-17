// contract 2.22.0 (base commit). Owner after fan-out: P3 invariants. The API is frozen: P4 (the ascend, HelmWatch) asks
// Since/Who through Actuate; DomainHost calls Refresh once a second before the stages.
// TODO(P3): fill Refresh (players' selected items, a terminal linked to a device counts for the device) and the lookups.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 玩家碰過 (2.22 design I5): which doors, helms, switches and devices a human player used lately, so CWP never changes
    /// what a player just set (within <see cref="Window"/> seconds) without saying so first. Read-only observation; it never
    /// changes anything itself.
    /// </summary>
    internal static class PlayerTouch
    {
        /// <summary>Seconds after a player's touch during which CWP leaves the device alone (I5).</summary>
        public const double Window = 10.0;

        /// <summary>Seconds since a human player last used <paramref name="item"/> (+infinity: not this round). Stub: always +infinity until P3.</summary>
        public static double Since(Item item, double now) => double.PositiveInfinity;

        /// <summary>The player who last used <paramref name="item"/> (null: nobody this round). Stub: null until P3.</summary>
        public static Character Who(Item item) => null;

        /// <summary>Once a second, from DomainHost before the stages: notes what every human player is using now. Stub: nothing until P3.</summary>
        internal static void Refresh(double now) { }

        /// <summary>Round start: forgets every touch. Stub: nothing to forget until P3.</summary>
        internal static void Reset() { }
    }
}
