// 2.22.1 P3: invariant I6 on the home port's stock targets (SPEC §10), once a second and read-only (registered in
// Outcomes.Invariants.cs by the base).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The home stocks' invariant: I6 (design §1.3) on the home port's targets.</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// I6 庫存有路（在家） (SPEC §10): docked past settle (HomeLoop's Docked mode) with the loop and the stock targets on,
        /// every sub target below its count for 60 s has a home job (open or held) or a run making it, is stuck (nothing to
        /// move, draw or craft: StockGap.Stuck, which the summary names), or waits on something that is no fault (a machine or
        /// item in use, the board not taking work). Anything else is one red line per target per stay, with why nothing started.
        /// </summary>
        private sealed class HomeStockMonitor : InvariantMonitor
        {
            /// <summary>An open gap gets this long before it is a fault.</summary>
            private const double Grace = 60.0;
            /// <summary>The stay (counted at each Docked start): a target is reported once per stay.</summary>
            private int stay;
            /// <summary>The mode seen at the last check.</summary>
            private HomeMode lastMode = HomeMode.Away;

            /// <summary>"I6".</summary>
            public override string Id => "I6";

            /// <summary>"庫存有路".</summary>
            public override string Words => "庫存有路";

            /// <summary>Checks every open sub gap of the last count; returns how many open gaps it looked at.</summary>
            public override int Check(double now, List<Violation> into)
            {
                var mode = HomeLoop.Mode;
                if (mode == HomeMode.Docked && lastMode != HomeMode.Docked) { stay++; }
                lastMode = mode;
                var rows = StockTargets.Rows;
                if (mode != HomeMode.Docked || !Fixes.DockedLoop.On || !Fixes.HomeStock.On) { return 0; }
                int looked = 0;
                foreach (var row in rows)
                {
                    var g = row.Gap;
                    if (row.Target.Side != HomeSide.Sub || g.Missing == 0) { continue; }
                    looked++;
                    double since = StockTargets.OpenSince(row.Target);
                    if (g.Stuck || row.Why == null || row.Wait || double.IsNaN(since) || now - since < Grace) { continue; }
                    into.Add(new Violation(Id, $"{row.Target.Key}:{stay}",
                        $"I6 {row.Target.Label} {g.Have}/{g.Want}：缺了 {now - since:0} 秒沒有人去補（{row.Why}；散落 {row.Loose.Count}、哨站可拿 {g.Drawable}、可做 {g.Craftable}）",
                        WorkClass.Upkeep, Audit.Mechanism.Stock));
                }
                return looked;
            }

            /// <summary>Round start: the stays count again.</summary>
            public override void Reset()
            {
                stay = 0;
                lastMode = HomeMode.Away;
            }
        }
    }
}
