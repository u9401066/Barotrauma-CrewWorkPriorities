// 2.22.7 (integrator, SPEC-2.22.7 §10.2): the logistics wave's [CWP RESULT] fields, filled at the merges from the packages'
// accessors (NOTES-K2 §2 chores, executor and storage; NOTES-K1 §2 stock ledger and D8; NOTES-K3 salvage; NOTES-K4 §2 turret
// rows: the last survey's per-turret ledger rows). Read only at the round's end: no per-tick cost.
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>The round report's logistics RESULT fields (2.22.7 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// The ASCII fields of the [CWP RESULT] line (" stock_gaps=… stock_jobs=… stock_advise=… stock_none=…
        /// stock_rows_known=… persist_ok=… chores_jobs=… chores_capped=… exec_refused=… exec_replaced=… exec_placefail=…
        /// storage_full=… storage_lines=… stock_turret_rows=… salvage_sites=… salvage_items=… salvage_aborts=…"; 2.23.0 K4: " bulk_hauls=…
        /// bulk_pieces=… bulk_s=… bulk_single_s=…", the seconds worked and the estimate for one piece per trip).
        /// </summary>
        internal static string LogisticsResultFields()
        {
            var stock = StockLedger.Result();
            var salvage = SalvageSites.Result();
            var bulk = BulkHaul.Result();
            return string.Format(CultureInfo.InvariantCulture, " stock_gaps={0} stock_jobs={1} stock_advise={2} stock_none={3} stock_rows_known={4}"
                + " persist_ok={5} chores_jobs={6} chores_capped={7} exec_refused={8} exec_replaced={9} exec_placefail={10}"
                + " storage_full={11} storage_lines={12} stock_turret_rows={13} salvage_sites={14} salvage_items={15} salvage_aborts={16}"
                + " bulk_hauls={17} bulk_pieces={18} bulk_s={19} bulk_single_s={20}",
                stock.Gaps, stock.Jobs, stock.Advise, stock.None, stock.RowsKnown, ConsumptionFile.Ok ? 1 : 0,
                BoardJobs.ChoresGranted, BoardJobs.Capped, Executor.Trips.Refused, Executor.Trips.SilentReplaced, Executor.Trips.PlaceFailures,
                Storage.FullZones, Storage.LinesPrinted, AmmoStock.TurretRows, salvage.Sites, salvage.Items, salvage.Aborts,
                bulk.Hauls, bulk.Pieces, bulk.Seconds, bulk.Estimate);
        }
    }
}
