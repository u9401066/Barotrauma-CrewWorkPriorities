// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §15.1 item 9). Owner after fan-out: K1. Registered in Outcomes.Register (C0).
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The round report's lines of logging, settings, mod safety and compatibility (ADDENDUM §9, §10, §11, §24; the round's own lines in Outcomes.Safety.cs).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// The "紀錄與相容" part of the report line: the log file, the user settings, the integrations enabled, the unknown
        /// items found in the save ("" when there is nothing to say).
        /// </summary>
        internal static string OpsReport()
        {
            var parts = new List<string>();
            if (Fixes.LogFile.On && LogFile.Lines > 0) { parts.Add($"紀錄檔 {LogFile.Lines} 行"); }
            // 2.22.2 review (spec-11, SPEC §3.5 row 4): the item moves per minute (report only; 2.22.5's baseline).
            double minutes = (Barotrauma.Timing.TotalTime - startedAt) / 60.0;
            if (Ownership.Moves > 0 && minutes > 0.0) { parts.Add($"物品移動 {Ownership.Moves / minutes:0.#} 次/分（共 {Ownership.Moves}）"); }
            if (UserSettings.Used) { parts.Add($"使用者設定 {UserSettings.Overrides} 項"); }
            int on = Integrations.All.Count(i => Fixes.AdapterOn(i.Key) && SafeFound(i));
            if (Integrations.All.Count > 0) { parts.Add($"整合 {on}/{Integrations.All.Count} 個啟用"); }
            if (SaveGuard.Scanned && SaveGuard.Unknown > 0) { parts.Add($"存檔裡模組沒載入的物品 {SaveGuard.Unknown} 件"); }
            if (ModList.MissingLine().Length > 0) { parts.Add("有上次啟用、這次沒有的模組"); }
            return string.Join("、", parts);
        }

        /// <summary>The adapter's mod is enabled (a failing detection counts as not).</summary>
        private static bool SafeFound(IIntegration i)
        {
            try { return i.Detect().Found; }
            catch (System.Exception) { return false; }
        }
    }
}
