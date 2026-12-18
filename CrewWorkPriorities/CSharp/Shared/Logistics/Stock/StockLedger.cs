// contract 2.22.7 C0 (SPEC-2.22.7 §3.1, §3.2, §4.3). Owner after fan-out: K1 (every body; the parts go in StockLedger.Count.cs,
// StockLedger.Needs.cs, StockLedger.Explain.cs). The signatures below are frozen: App/Domains/LogisticsDomain calls Count
// (Detect) and Respond, App/BoardKinds.cs wires Publish as a board-job source, K2's Empties reads Needs, K4's AmmoStock
// writes Turret rows, K3's salvage reads GapLives. Until K1 merges: no rows, no wants, no needs, no jobs (2.22.6: StockTargets
// counts itself docked; every reader keeps its old source).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 庫存帳 (2.22.7 §3.1, design B1, &lt;StockFixes ledger&gt;): one target table (StockRules), one count at sea and in port, one
    /// writer of each stock's level and target (ShipLedger.Stock, ShipLedger.Want), and every gap a need with its remedies in
    /// order (move, refill, recycle, craft, salvage, advise, announce); the owning publisher turns the first possible one into
    /// a board job (§3.2). Calm only (ShipMode Cruising or Docked); the 2.22.6 crisis craft is the one exception.
    /// </summary>
    internal static partial class StockLedger
    {
        /// <summary>The ledger is in force: &lt;StockFixes ledger&gt; (off in a cwp_board legacy round).</summary>
        internal static bool On => Fixes.StockLedger.On;

        /// <summary>
        /// The Detect stage (Logistics domain, once a second): counts at most every 5 s (Cadence), writes each row's level and
        /// target into the ledger (one writer per StockId, I7). C0: nothing.
        /// </summary>
        internal static void Count(DetectContext c) { }

        /// <summary>The Respond stage: raises each gap as a need with its remedies in order (§3.2). C0: nothing.</summary>
        internal static void Respond(RespondContext c) { }

        /// <summary>
        /// The rows of one side as gaps (the docked view StockTargets reads, §3.1 "Docked view"), into <paramref name="into"/>
        /// (cleared first); the count. C0: none (StockTargets counts itself).
        /// </summary>
        internal static int Rows(HomeSide side, List<StockGap> into)
        {
            into?.Clear();
            return 0;
        }

        /// <summary>One stock's row in words (cwp_ready, F3): have, target, reorder point, rate, remedies. C0: "" (no row).</summary>
        internal static string Explain(StockId id) => "";

        /// <summary>
        /// The needs whose first possible remedy is <paramref name="remedy"/> (Empties takes Refill and Recycle, §3.2), into
        /// <paramref name="into"/> (cleared first); the count. C0: none.
        /// </summary>
        internal static int Needs(RemedyKind remedy, List<Need> into)
        {
            into?.Clear();
            return 0;
        }

        /// <summary>
        /// B13 (K4's AmmoStock writes it, the row API is K1's): one turret's ammunition row: the rounds loaded and in its spare
        /// box(es) against the turret's target (loaded + AmmoStock's spare). C0: ignored.
        /// </summary>
        internal static void Turret(Item turret, int have, int want) { }

        /// <summary>
        /// S4 (K3's salvage reads it): the lives an item would prevent by closing a ledger gap (the gap's Prevented, §3.2); 0
        /// when it closes none. C0: 0.
        /// </summary>
        internal static float GapLives(ItemPrefab prefab) => 0f;

        /// <summary>The board-job source (App wires it, once a second): the ledger's own moves and crafts at sea (ErrandSource.StockMove, StockCraft). C0: nothing.</summary>
        internal static void Publish(double now) { }

        /// <summary>The round line 庫存 (§10.2; "" prints nothing). C0: "".</summary>
        internal static string RoundLine() => "";

        /// <summary>Round start. C0: nothing.</summary>
        internal static void Reset() { }
    }
}
