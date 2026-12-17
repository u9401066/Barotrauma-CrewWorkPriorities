// contract 2.22.1 (base commit). Owner after fan-out: P3 stock targets (fills the Check body; registered in
// Outcomes.Invariants.cs by the base).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The home stocks' invariant: I6 (design §1.3) on the home port's targets.</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// I6 庫存有路（在家） (SPEC §10): docked past settle, every target below its count has a home job (open or held),
        /// is stuck and named on the shopping list (StockGap.Stuck), or a player was told; checked 60 s after the gap opened.
        /// Contract stub: looks at nothing.
        /// </summary>
        private sealed class HomeStockMonitor : InvariantMonitor
        {
            /// <summary>"I6".</summary>
            public override string Id => "I6";

            /// <summary>"庫存有路".</summary>
            public override string Words => "庫存有路";

            /// <summary>Contract stub: 0.</summary>
            public override int Check(double now, List<Violation> into) => 0;
        }
    }
}
