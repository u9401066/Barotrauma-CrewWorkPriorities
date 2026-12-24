using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.2 (K1; ADDENDUM §9, §11, §21.2): what the round report needs from logging, speech, mod safety and medicine. At
    /// the round start the save is scanned for items whose mod isn't loaded (backed up once), the mods missing since the last
    /// session are said again, and the round's counts start over; at the end their round lines are printed with the others.
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>The round lines (each with its own switch; null or "" prints nothing), in print order.</summary>
        private static readonly (string What, Func<string> Make)[] OpsRoundLines =
        {
            ("主控台", LogConsole.RoundLine),
            ("台詞", Speech.CapsRoundLine),
            ("搭檔", Speech.TellRoundLine), // 2.25.2
            ("物品移除", ItemLedger.RoundLine),
            ("缺藥原因", RescueGate.MissingRoundLine),
            // 2.22.3 (C0): the settings' writes (K2), the evacuation and the pressure doors (K3), the starved loads (K4); null: no line.
            ("設定", SettingsService.RoundLine),
            ("撤離", SuitRun.EvacRoundLine),
            ("關門保乾", PressureDoors.RoundLine),
            ("缺電", DamageControl.StarvedRoundLine),
            // 2.22.7 (C0, SPEC-2.22.7 §10.2): the stock ledger (K1), the wave-2 chores (K2), wreck and ruin salvage (K3); "": no line.
            ("庫存", StockLine), // 2.22.10: with the recount's 重算 part (Outcomes.Consolidation.cs)
            ("雜務", BoardJobs.ChoresRoundLine),
            ("閒置", IdleWatch.RoundLine), // 2.25.0 W3
            ("大批搬運", BulkHaul.RoundLine), // 2.23.0 K4
            ("哨站居民", StationHands.RoundLine), // 2.26.2
            ("拾回", SalvageSites.RoundLine),
            ("收納", Storage.RoundLine), // 2.22.7 K2 merge (NOTES-K2 §2): storage rows, sale pile and the [CWP 收納] line count
        };

        /// <summary>Round start (before the audit's own check): mod safety first, then the round's counts.</summary>
        private static void SafetyRoundStarted()
        {
            if (!Config.IsAuthority) { return; }
            Guard("模組安全：存檔", SaveGuard.RoundStarted);
            Guard("模組安全：模組", ModList.RoundStarted);
            Guard("相容：跳過計數", Compat.ResetSkips);
            Guard("物品移除", ItemLedger.ResetRound);
        }
    }
}
