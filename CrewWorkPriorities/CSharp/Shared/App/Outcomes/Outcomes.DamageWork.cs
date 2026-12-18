// 2.22.8 (integrator, SPEC-2.22.8 §10.2; FIXPLAN-1218 §3.3): the round report's lines and [CWP RESULT] fields of the one-owner
// damage work (NOTES-K1 §2 火場, NOTES-K2 §4 門, NOTES-K3 §3 反應爐 and 電力, NOTES-K4 §2 the welders, NOTES-K6 §8 給藥). The
// 損管 line's 焊料用完／船外焊／泡沫 part is Dispatch.RegressionLine's own (K4). Read only at the round's end: no per-tick cost.
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>The 2.22.8 round lines and RESULT fields.</summary>
    internal static partial class Outcomes
    {
        /// <summary>Registers the 2.22.8 round lines (each "" or null when its area had nothing this round).</summary>
        private static void RegisterDamageWork()
        {
            Audit.Report("火場", FireFighting.RoundLine);
            Audit.Report("門", DoorIntents.RoundLine);
            Audit.Report("反應爐", ReactorOwner.RoundLine);
            Audit.Report("電力", PowerFeed.RoundLine);
            Audit.Report("給藥", DoseRoundLine);
        }

        /// <summary>
        /// The 給藥 line (NOTES-K6 §8): "給藥：記了 n 次，違規 w（…）；胸腔針警告 k；哨站受傷說明 s；留船值班接回 r" ("" when nothing was
        /// logged or counted).
        /// </summary>
        private static string DoseRoundLine()
        {
            if (DoseLog.Logged + DoseLog.Wrong + DoseLog.Warnings + Surgery.StationReasons + SubWatch.Rebinds == 0) { return ""; }
            string wrong = DoseLog.Wrong > 0 ? $"（{DoseLog.WrongText()}）" : "";
            return $"給藥：記了 {DoseLog.Logged} 次，違規 {DoseLog.Wrong}{wrong}；胸腔針警告 {DoseLog.Warnings}；哨站受傷說明 {Surgery.StationReasons}；留船值班接回 {SubWatch.Rebinds}";
        }

        /// <summary>
        /// The ASCII fields of the [CWP RESULT] line (§10.2): " fire_leases=… fire_unstaffed=… door_jobs=… door_refused=…
        /// door_writers2=… door_src_unknown=… reactor_owners=… reactor_nonowner=… power_feed=… power_fixed=… battery_jobs=…
        /// welders_zeroed=… dose_logged=… dose_wrong=…" (i7 is Outcomes.SingleWriter's).
        /// </summary>
        internal static string DamageWorkResultFields() =>
            string.Format(CultureInfo.InvariantCulture, " fire_leases={0} fire_unstaffed={1}{2} reactor_owners={3} reactor_nonowner={4}"
                + " power_feed={5} power_fixed={6} battery_jobs={7} welders_zeroed={8} dose_logged={9} dose_wrong={10}",
                FireFighting.RoundLeases, FireFighting.RoundUnstaffed, DoorIntents.ResultFields(), ReactorOwner.Owners, ReactorOwner.NonOwnerZeroed,
                PowerFeed.Answered, PowerFeed.Fixed, PowerFeed.BatteryJobs, Dispatch.WeldersZeroed, DoseLog.Logged, DoseLog.Wrong);
    }
}
