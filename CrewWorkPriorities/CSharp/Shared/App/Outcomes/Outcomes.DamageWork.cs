// 2.22.8 (integrator, SPEC-2.22.8 §10.2; FIXPLAN-1218 §3.3): the round report's lines and [CWP RESULT] fields of the one-owner
// damage work (TESTING 2.22.8 round lines: 火場, 門, 反應爐 and 電力, the welders, 給藥, 哨站 and 戰鬥協助). The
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
            Audit.Report("哨站", StationRoundLine);
            Audit.Report("戰鬥協助", CombatAssistRoundLine);
            Audit.Report("攻防", Gunnery.FightRoundLine); // 2.25.2
            Audit.Report("值班", ShipWatch.RoundLine); // 2.27.0
            Audit.Report("受傷", InjuryLog.RoundLine); // 2.26.0
        }

        /// <summary>
        /// The 給藥 line (D-8.33): "給藥：記了 n 次，違規 w（…）；胸腔針警告 k" ("" when no dose was logged or flagged; review
        /// experience-6: the station and watch counts have their own line).
        /// </summary>
        private static string DoseRoundLine()
        {
            if (DoseLog.Logged + DoseLog.Wrong + DoseLog.Warnings == 0) { return ""; }
            string wrong = DoseLog.Wrong > 0 ? $"（{DoseLog.WrongText()}）" : "";
            return $"給藥：記了 {DoseLog.Logged} 次，違規 {DoseLog.Wrong}{wrong}；胸腔針警告 {DoseLog.Warnings}";
        }

        /// <summary>The 哨站 line (review experience-6): "哨站：受傷說明 s" ("" when 0).</summary>
        private static string StationRoundLine() => Surgery.StationReasons == 0 ? "" : $"哨站：受傷說明 {Surgery.StationReasons}";

        /// <summary>
        /// The 戰鬥協助 line (FIXPLAN-1218 §3.2, reviews combat-6 and spec-5): the K5 counters, "" when all are 0. Gunnery's own
        /// defence line keeps its second-gunner part; this one adds the shortest gap and the other switches' counts.
        /// </summary>
        private static string CombatAssistRoundLine()
        {
            int total = Gunnery.MatePicks + Boarding.TenureKept + Boarding.TenureReleased + Boarding.CoverChurn + AIObjectiveEscort.GapEntries +
                AIObjectiveEscort.AmmoDrops + Armory.SortieTopUps + StayInside.SettledCloses + SubAlert.StableHeld;
            if (total == 0) { return ""; }
            string shortest = double.IsInfinity(Gunnery.MateShortest) ? "—" : Gunnery.MateShortest.ToString("0", CultureInfo.InvariantCulture);
            return $"戰鬥協助：第二砲手換上 {Gunnery.MatePicks} 次（緩衝擋下 {Gunnery.MateHeld}、最短間隔 {shortest} 秒、太快 {Gunnery.MateTooSoon}）；" +
                $"掩護任期擋下 {Boarding.TenureKept} 人次、提早交還 {Boarding.TenureReleased}、一分鐘內第三人接手 {Boarding.CoverChurn}；" +
                $"護衛從破洞進房 {AIObjectiveEscort.GapEntries}；丟雜物換彈藥 {AIObjectiveEscort.AmmoDrops}；自行出艙補到彈藥 {Armory.SortieTopUps}；" +
                $"敵船壓制後解除留艙 {StayInside.SettledCloses}；倒地改說有人過去 {SubAlert.StableHeld}";
        }

        /// <summary>
        /// The ASCII fields of the [CWP RESULT] line (§10.2): " fire_leases=… fire_unstaffed=… door_jobs=… door_refused=…
        /// door_writers2=… door_src_unknown=… reactor_owners=… reactor_nonowner=… power_feed=… power_fixed=… battery_jobs=…
        /// welders_zeroed=… dose_logged=… dose_wrong=…", then the ship's watch's own (i7 is Outcomes.SingleWriter's).
        /// </summary>
        internal static string DamageWorkResultFields() =>
            string.Format(CultureInfo.InvariantCulture, " fire_leases={0} fire_unstaffed={1}{2} reactor_owners={3} reactor_nonowner={4}"
                + " power_feed={5} power_fixed={6} battery_jobs={7} welders_zeroed={8} dose_logged={9} dose_wrong={10}",
                FireFighting.RoundLeases, FireFighting.RoundUnstaffed, DoorIntents.ResultFields(), ReactorOwner.Owners, ReactorOwner.NonOwnerZeroed,
                PowerFeed.Answered, PowerFeed.Fixed, PowerFeed.BatteryJobs, Dispatch.WeldersZeroed, DoseLog.Logged, DoseLog.Wrong) + ShipWatch.ResultFields();
    }
}
