// 2.22.7 (integrator, SPEC-2.22.7 §10.2): the logistics wave's [CWP RESULT] fields, filled at the merges from the packages'
// accessors (NOTES-K2 §2 chores, executor and storage; NOTES-K1 §2 stock ledger and D8; NOTES-K3 salvage; NOTES-K4 turret
// rows). Read only at the round's end: no per-tick cost.
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>The round report's logistics RESULT fields (2.22.7 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// The ASCII fields of the [CWP RESULT] line (" chores_jobs=… chores_capped=… exec_refused=… exec_replaced=…
        /// exec_placefail=… storage_full=… storage_lines=…").
        /// </summary>
        internal static string LogisticsResultFields() =>
            string.Format(CultureInfo.InvariantCulture, " chores_jobs={0} chores_capped={1} exec_refused={2} exec_replaced={3} exec_placefail={4}"
                + " storage_full={5} storage_lines={6}",
                BoardJobs.ChoresGranted, BoardJobs.Capped, Executor.Trips.Refused, Executor.Trips.SilentReplaced, Executor.Trips.PlaceFailures,
                Storage.FullZones, Storage.LinesPrinted);
    }
}
