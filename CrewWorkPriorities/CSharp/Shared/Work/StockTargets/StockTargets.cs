// contract 2.22.1 (base commit). Owner after fan-out: P3 stock targets (fills the counting, the <HomeStock> settings, the
// Restock jobs of tasks Stock and Craft, and the craft-for-a-player entry; the public members are frozen).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 庫存目標 (2.22.1, SPEC §6): docked at home, every stock is brought to its target (design D5): spares moved to their
    /// home, then crafted when the materials are there and no life-critical target needs them. The gaps are what the
    /// departure readiness, the docked summary and monitor I6 read.
    /// </summary>
    internal static partial class StockTargets
    {
        /// <summary>The module: its step, its round reset and its settings element (&lt;HomeStock&gt;, P3 adds the section).</summary>
        internal static Module Register() => new Module("庫存目標")
        {
            Reset = Reset,
        };

        /// <summary>Every target's gap on a side as of the last count (met targets included). Contract stub: none.</summary>
        public static void Gaps(HomeSide side, List<StockGap> into) { }

        /// <summary>
        /// Materials a life-critical target reserves (D5): the count of <paramref name="identifier"/> no other craft or
        /// request may use. Contract stub: 0.
        /// </summary>
        public static int Reserved(string identifier) => 0;

        /// <summary>
        /// A player's "!做 / !craft": plan and publish a Craft job for <paramref name="count"/> of the prefab, delivered to
        /// <paramref name="player"/>; false with the reason in words (no recipe, lacks, reserved, no fabricator). Contract stub.
        /// </summary>
        public static bool TryCraftFor(Character player, ItemPrefab prefab, int count, out string why)
        {
            why = "還沒有內容";
            return false;
        }

        /// <summary>Round start: forgets the counts.</summary>
        private static void Reset() { }
    }
}
