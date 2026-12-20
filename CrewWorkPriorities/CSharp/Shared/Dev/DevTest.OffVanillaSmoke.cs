// 2.22.9 (integrator, SPEC-2.22.9 §10.3; NOTES-K1 §2.1, NOTES-K2 §3, NOTES-K3 §2, NOTES-K4 §2): the self-check groups of "off
// means vanilla", wired at the merges from the packages' accessors: 舊路徑 (isolations said, isolated kinds off, no restore
// switch outside the kept list), 派工 (a lease of a board-solved kind comes from the solve), 手術 (a-e), 留船 (a) budget within
// its cap and (b) keepaboard held, 潛水裝 (the suit-trip hold), 設定 (every retired key noted). Read-only; only failures print.
// 舊路徑 (c) (no retired key read as false) is structural: Fixes.Retire builds a switch whose On is always true.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The 2.22.9 live-check groups: 舊路徑, 派工, 手術, 留船, 潛水裝 and 設定.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Group 舊路徑 (§10.3): (a) every isolation has its line and its kind stays off; (b) the schema has no Restore switch
        /// outside Fixes.KeptRestore (the Tier B switches kept until 2.22.10), and every kept one is still declared.
        /// </summary>
        private static void OldPathSmoke()
        {
            string isolation = WorkBoard.IsolationCheck();
            Check("舊路徑 (a)：交給原版都有說明，交給原版的種類保持關閉", isolation == null, StripCheckTag(isolation));
            var kept = new HashSet<string>(Fixes.KeptRestore, StringComparer.Ordinal);
            var stray = new List<string>();
            int restore = 0;
            foreach (var s in Schema.All)
            {
                if (s.Kind != SettingKind.Restore || s.Key == null) { continue; }
                restore++;
                if (!kept.Remove(s.Key)) { stray.Add(s.Key); }
            }
            Check($"舊路徑 (b)：開關：還原 0（暫留 {Fixes.KeptRestore.Length}，2.22.10 決定）", stray.Count == 0,
                $"不在暫留清單的還原開關 {stray.Count} 個：{string.Join("、", stray)}；還原開關共 {restore} 個");
        }

        /// <summary>Group 派工 (§10.3 (a)): every live lease of a board-solved kind was made by the clearing house's solve.</summary>
        private static void OriginSmoke()
        {
            string origin = Leases.OriginCheck();
            Check("派工 (a)：工作板以外挑人 0（R23）", origin == null, StripCheckTag(origin));
        }

        /// <summary>Group 手術 (§10.3, NOTES-K2 §3): one surgery lease per patient, no Treat while operating, a closer or a reason, the speaker, the wiring.</summary>
        private static void SurgeryBoardSmoke()
        {
            if (!SurgeryJobs.On && Surgery.WantList.Count == 0) { return; }
            string why = SurgeryJobs.Check(Timing.TotalTime);
            Check("手術 (a-e)：手術租約、治療讓開、縫合、說話的人、手術工作上板", why == null, why ?? "");
        }

        /// <summary>Group 留船 (§10.3): (a) each budget group within its cap after every solve; (b) keepaboard held while someone leaves.</summary>
        private static void KeepAboardSmoke()
        {
            string budget = WorkBoard.BudgetCheck();
            Check("留船 (a)：出水授予不超過預算", budget == null, StripCheckTag(budget));
            string broken = Boarding.Water.KeepAboardBroken();
            Check($"留船 (b)：船上至少留 {Escort.Settings.KeepAboard} 個能行動的人（玩家算在內）", broken == null, broken ?? "");
        }

        /// <summary>Group 潛水裝 (§10.3, NOTES-K4 §2): (a) no dive trip added while a kept carry was in time; (b) no hold past the carrier's own clock.</summary>
        private static void SuitHoldSmoke()
        {
            Check("潛水裝 (a)(b)：抱傷患時不去換裝、也不撐過自己的時間", DivingGear.CarryHoldFaults == 0,
                DivingGear.CarryHoldFaults == 0 ? "" : $"{DivingGear.CarryHoldFaults} 次，最後：{DivingGear.CarryHoldFault}");
        }

        /// <summary>Group 設定 (§10.3 (a)): the retired keys a settings file still sets were noted once this server start.</summary>
        private static void RetiredSettingsSmoke()
        {
            int found = SectionReader.RetiredFoundCount;
            Check("設定 (a)：設定檔裡已退役的設定都有說明（已忽略）", found == 0 || SectionReader.RetiredNoteSaid,
                $"{found} 項沒有說明");
        }

        /// <summary>A self-check line without its leading "[CWP …] " tag ("" for null).</summary>
        private static string StripCheckTag(string line)
        {
            if (string.IsNullOrEmpty(line)) { return ""; }
            int end = line.StartsWith("[", StringComparison.Ordinal) ? line.IndexOf("] ", StringComparison.Ordinal) : -1;
            return end < 0 ? line : line.Substring(end + 2);
        }
    }
}
