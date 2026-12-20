// 2.22.9 (integrator, SPEC-2.22.9 §10.3; NOTES-K1 §2.1, NOTES-K2 §3, NOTES-K3 §2, NOTES-K4 §2): the self-check groups of "off
// means vanilla", wired at the merges from the packages' accessors: 舊路徑 (isolations said, isolated kinds off, no restore
// switch outside the kept list), 派工 (a lease of a board-solved kind comes from the solve), 手術 (a-e), 留船 (a) budget within
// its cap and (b) keepaboard held, 潛水裝 (the suit-trip hold), 設定 (a) every retired key noted and (b) no live note promises a
// fallback that no longer exists. Read-only; only failures print. 舊路徑 (c) (no retired key read as false) is structural: the
// retired fields are gone (2.22.9 settle), only Fixes.Retired.cs rows remain. 派工 (b) (R26, no module names in the core) is not
// a live line: the LINT ratchet enforces it at every commit and a runtime line could never fail (decisionLog G22).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace CrewWorkPriorities
{
    /// <summary>The 2.22.9 live-check groups: 舊路徑, 派工, 手術, 留船, 潛水裝 and 設定.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Group 舊路徑 (§10.3): (a) every isolation has its line and its kind stays off; (b) the schema has no Restore switch
        /// outside Fixes.KeptRestore (the Tier B switches kept until 2.23, 2.22.10 D-10.1), and every kept one is still declared.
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
            Check($"舊路徑 (b)：開關：還原 0（暫留 {Fixes.KeptRestore.Length}，2.23 決定）", stray.Count == 0 && kept.Count == 0,
                (stray.Count == 0 ? "" : $"不在暫留清單的還原開關 {stray.Count} 個：{string.Join("、", stray)}；")
                + (kept.Count == 0 ? "" : $"KeptRestore 有 {kept.Count} 個沒有宣告：{string.Join("、", kept)}；")
                + $"還原開關共 {restore} 個");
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

        /// <summary>Group 留船 (§10.3): (a) each budget group within its cap after every solve; (b) nobody more sent out while the ship is short of keepaboard.</summary>
        private static void KeepAboardSmoke()
        {
            string budget = WorkBoard.BudgetCheck();
            Check("留船 (a)：出水授予不超過預算", budget == null, StripCheckTag(budget));
            string broken = Boarding.Water.KeepAboardBroken();
            Check($"留船 (b)：船上留不到 {Escort.Settings.KeepAboard} 個能行動的人（玩家算在內）時，沒有再派人出艙", broken == null, broken ?? "");
        }

        /// <summary>Group 潛水裝 (§10.3, NOTES-K4 §2): (a) no dive trip added while a kept carry was in time; (b) no hold past the carrier's own clock.</summary>
        private static void SuitHoldSmoke()
        {
            Check("潛水裝 (a)(b)：抱傷患時不去換裝、也不撐過自己的時間", DivingGear.CarryHoldFaults == 0,
                DivingGear.CarryHoldFaults == 0 ? "" : $"{DivingGear.CarryHoldFaults} 次，最後：{DivingGear.CarryHoldFault}");
        }

        /// <summary>
        /// Group 設定 (§10.3): (a) the retired keys a settings file still sets were noted once this server start; (b) no live note
        /// promises a fallback; (c) (2.22.10 review spec-8) every fix= of the loaded medical XML names a live fix switch. The
        /// round-start line's keys need no part: Fixes.Describe builds it from the Switch objects themselves, so every key it
        /// names is in the schema by construction; the static SETTINGS check (settings_labels.py) checks fix= too.
        /// </summary>
        private static void RetiredSettingsSmoke()
        {
            int found = SectionReader.RetiredFoundCount;
            Check("設定 (a)：設定檔裡已退役的設定都有說明（已忽略）", found == 0 || SectionReader.RetiredNoteSaid,
                $"{found} 項沒有說明");
            notesVerdict ??= StaleNotes();
            Check("設定 (b)：priorities.xml 的說明沒有承諾已刪除的退路（2.20.7、舊路徑、cwp_board legacy）", notesVerdict.Length == 0, notesVerdict);
            string badFix = null;
            int badFixes = 0;
            foreach (var w in MedicalKnowledge.TableWarnings)
            {
                if (w.Contains("不是一個修正開關")) { badFixes++; badFix ??= w; }
            }
            Check("設定 (c)：medical.xml 的 fix= 都是現有的修正開關", badFixes == 0, badFixes == 0 ? "" : $"{badFixes} 個，第一個：{badFix}");
        }

        /// <summary>The 設定 (b) verdict, read once per server start ("" when the notes are clean).</summary>
        private static string notesVerdict;

        /// <summary>Fallback phrases a live note must not use since 2.22.9 (version stamps such as "（2.20.7）" are fine).</summary>
        private static readonly Regex StaleNote = new Regex(
            @"cwp_board legacy(?! 已在 2\.22\.9 退役)|舊路徑|(?:回到|改回|退回|照) ?2\.20\.7", RegexOptions.CultureInvariant);

        /// <summary>Scans the shipped priorities.xml after its release-notes block for fallback phrases; "" when none, else the first lines found.</summary>
        private static string StaleNotes()
        {
            string path = Path.Combine(Config.ModDir ?? "", "priorities.xml");
            if (!File.Exists(path)) { return ""; }
            string[] lines = File.ReadAllLines(path);
            var bad = new List<string>();
            bool live = false;
            for (int i = 0; i < lines.Length; i++)
            {
                if (!live) { live = lines[i].Contains("<CrewWorkPriorities "); continue; }
                if (StaleNote.IsMatch(lines[i]) && bad.Count < 3) { bad.Add($"第 {i + 1} 行：{lines[i].Trim()}"); }
            }
            return bad.Count == 0 ? "" : string.Join("｜", bad);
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
