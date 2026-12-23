// 2.22.7 review (ledger-1, ledger-7): two reads of the ledger's rows for its readers. The surplus of a kind above the
// row's target (the sale pile's pick, Storage.SaleCandidate), and the lives a set of items prevents bounded by the gap they
// close: one missing unit is counted once per offer, never once per matching item (the expected-lives rule, I6). Several
// offers of one publish may still each count the same gap (A-7.14: each offer alone never claims more than the gap; only
// one of them is usually taken). No allocation: one reused dictionary.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 review: the ledger's surplus and its gap lives bounded by what is missing.</summary>
    internal static partial class StockLedger
    {
        /// <summary>Units of each row already counted by the offer being priced (<see cref="BeginSpend"/> clears it).</summary>
        private static Dictionary<Row, int> spent => Mine.spent;

        /// <summary>A new offer is priced: no unit of any gap is counted yet.</summary>
        internal static void BeginSpend() => spent.Clear();

        /// <summary>
        /// The lives one more item of <paramref name="prefab"/> prevents in the offer being priced: the lives per unit of the
        /// best sub row it fits that still has a missing unit not counted by this offer (the unit is then counted); 0 when none.
        /// </summary>
        internal static float SpendGapLives(ItemPrefab prefab)
        {
            if (prefab == null || !On) { return 0f; }
            Row best = null;
            foreach (var row in order)
            {
                if (row.Missing <= 0 || row.Side != HomeSide.Sub || !Fits(row, prefab)) { continue; }
                spent.TryGetValue(row, out int used);
                if (used >= row.Missing) { continue; }
                if (best == null || row.LivesPerUnit > best.LivesPerUnit) { best = row; }
            }
            if (best == null) { return 0f; }
            spent.TryGetValue(best, out int n);
            spent[best] = n + 1;
            return best.LivesPerUnit;
        }

        /// <summary>
        /// 2.22.7 recheck 5 (r5a-4): when the rows' Have was last counted (set at the start of a count, before its remedies are
        /// decided; NaN: not yet). A sale done after it still sits in Have; one done at or before it is already out of it.
        /// </summary>
        internal static double HaveAt { get => Mine.HaveAt; private set => Mine.HaveAt = value; }

        /// <summary>
        /// The units of the sub row <paramref name="prefab"/> fits above that row's target and the surplus margin
        /// (&lt;HomeFixes surplusmargin&gt;), less <paramref name="sold"/>'s count for the row's target (recheck 5, r5a-3: the
        /// sales of every kind the row counts, not of this prefab alone): the sale pile may take one when positive.
        /// int.MinValue: no row of the ledger counts this kind (the ledger has no target for it).
        /// </summary>
        internal static int SurplusOf(ItemPrefab prefab, Func<StockTarget, int> sold = null)
        {
            if (prefab == null || !On) { return int.MinValue; }
            int surplus = int.MinValue;
            int margin = (int)Math.Round(Fixes.SurplusMargin.Value);
            foreach (var row in order)
            {
                if (row.Side != HomeSide.Sub || row.Count == null || !Fits(row, prefab)) { continue; }
                int above = (int)Math.Floor(row.Have) - row.Want - margin - (sold?.Invoke(row.Count.Target) ?? 0);
                // Two rows count the kind: the smaller surplus stands (never sell what one of them still needs).
                surplus = surplus == int.MinValue ? above : Math.Min(surplus, above);
            }
            return surplus;
        }

        /// <summary>
        /// 2.22.7 recheck 5 (r5a-2): the station's spares of the sub row <paramref name="prefab"/> fits (stored in the station's
        /// cabinets, StockTargets.Row.Spares) above what the station keeps for the sub's draws (StockTargets.Row.Reserve) and the
        /// surplus margin, less <paramref name="sold"/>'s count for the row's target; never above 0 while the sub row is short
        /// (the sub draws those spares). int.MinValue: no row of the ledger counts this kind.
        /// </summary>
        internal static int StationSurplusOf(ItemPrefab prefab, Func<StockTarget, int> sold = null)
        {
            if (prefab == null || !On) { return int.MinValue; }
            int surplus = int.MinValue;
            int margin = (int)Math.Round(Fixes.SurplusMargin.Value);
            foreach (var row in order)
            {
                if (row.Side != HomeSide.Sub || row.Count == null || !Fits(row, prefab)) { continue; }
                int above = row.Count.Spares.Count - row.Count.Reserve - margin - (sold?.Invoke(row.Count.Target) ?? 0);
                if (row.Have < row.Want) { above = Math.Min(above, 0); }
                surplus = surplus == int.MinValue ? above : Math.Min(surplus, above);
            }
            return surplus;
        }

        /// <summary>The item kind counts for the row (its target's prefab rule; a medicine row by its identifier).</summary>
        private static bool Fits(Row row, ItemPrefab prefab) =>
            row.Count != null ? StockTargets.PrefabMay(row.Count.Target, prefab)
                : row.Id.Kind == StockKind.Medicine && row.Id.Variant != null && prefab.Identifier == row.Id.Variant;
    }
}
