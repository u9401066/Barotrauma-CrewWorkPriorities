using Barotrauma;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The restock pass's cost (2.21.1, P2, &lt;StationFixes perf&gt;). With the fix, a scan for one loadout entry walks the
    /// shared item snapshot (ItemScan.For, 2.22.7; the items whose prefab could be the entry's) instead of every item in the world, and
    /// the entries' 10-15 s answers fall due spread over a few seconds instead of all in one bot's call. Off: the whole item
    /// list and the plain intervals, 2.21.0. The scans have their own parts of 「工作排程與補貨」 in cwp_perf either way.
    /// </summary>
    internal static partial class Loadout
    {
        /// <summary>The largest extra delay before an entry's answer is looked at again (spreads the entries over this many seconds).</summary>
        private const double SpreadSeconds = 5.0;

        // Where the restock pass's scans spend their time (cwp_perf; parts of 工作排程與補貨).
        private static readonly Perf.Slot PStock = Perf.Part("補貨：物資吃緊（數船上的）"), PAboard = Perf.Part("補貨：船上有沒有（掃描）"),
            PUpgrade = Perf.Part("補貨：找更好的（掃描）");

        /// <summary>
        /// The round report's line (Audit.Report, mechanism 工作排程與補貨): the longest single call of each restock scan
        /// this round, longest first, with the switch's state, so the round's perf_max can be laid at one scan's door.
        /// </summary>
        internal static string PerfReport()
        {
            double msPerTick = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            var parts = new[] { ("船上有沒有", PAboard), ("物資吃緊", PStock), ("找更好的", PUpgrade) }
                .Where(p => p.Item2.Calls > 0).OrderByDescending(p => p.Item2.MaxTicks)
                .Select(p => $"{p.Item1} {p.Item2.MaxTicks * msPerTick:0.0} 毫秒（{p.Item2.Calls} 次）").ToList();
            if (parts.Count == 0) { return null; }
            return $"補貨掃描單次最長：{string.Join("、", parts)}；上一次的候選 {scanList.Count} 件（perf {(Fixes.RestockPerf.On ? "開" : "關")}）";
        }

        /// <summary>The candidates of the last <see cref="Scan"/> (reused: every caller reads it through before the next scan).</summary>
        private static readonly List<Item> scanList = new List<Item>();

        /// <summary>
        /// The items a scan for <paramref name="entry"/> looks at: with the fix the candidates of the item snapshot
        /// (ItemScan.For: its by-prefab lists while fresh, else one walk of the world; 2.22.7: ItemIndex is gone), else every item.
        /// </summary>
        private static IEnumerable<Item> Scan(GearEntry entry, bool fill)
        {
            if (!Fixes.RestockPerf.On) { return ItemScan.World; }
            ItemScan.For(entry, fill, scanList);
            return scanList;
        }

        /// <summary>
        /// The entry's own extra delay (0 to <see cref="SpreadSeconds"/>, the same every time for the same entry) with the
        /// fix, else 0: a bot's entries first asked in one call don't all fall due again in one call.
        /// </summary>
        private static double Spread(GearEntry entry) =>
            Fixes.RestockPerf.On && entry != null ? (RuntimeHelpers.GetHashCode(entry) & 1023) / 1023.0 * SpreadSeconds : 0.0;
    }
}
