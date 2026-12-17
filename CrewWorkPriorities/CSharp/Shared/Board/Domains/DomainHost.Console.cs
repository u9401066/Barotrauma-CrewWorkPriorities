// 2.22.0 P1 matrix. Connected by the base: the plugin's "cwp.matrix" hook and the Lua command cwp_matrix (with words) call
// Command.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// cwp_matrix (2.22): the ship's capability matrix as the domains answered it this round, made from the cells' last
    /// answers (2.22 design §2: the table is no longer written by hand). No words: one line per domain with each stage's
    /// mark and what it produced; a domain's name (or its number, or its class name) prints its five notes in full; "全部"
    /// (or "all") prints every domain's. Faulted cells are also printed red in the console.
    /// </summary>
    internal static partial class DomainHost
    {
        /// <summary>The matrix's console tag.</summary>
        private const string MatrixTag = "[CWP 矩陣] ";

        /// <summary>cwp_matrix [領域 | 編號 | 全部]: the matrix, or the notes of one domain or of all; never throws.</summary>
        internal static string Command(string args = null)
        {
            try { return Matrix((args ?? "").Trim()); }
            catch (Exception e) { return $"{MatrixTag}指令出錯：{e.GetType().Name} {e.Message}"; }
        }

        /// <summary>Dispatches one cwp_matrix command.</summary>
        private static string Matrix(string args)
        {
            if (!Config.IsAuthority) { return MatrixTag + "矩陣只在伺服器（或單人遊戲）上跑"; }
            if (domains.Count == 0) { return MatrixTag + "還沒有登記任何領域"; }
            var sb = new StringBuilder();
            sb.AppendLine(MatrixHeader());
            if (args.Length == 0)
            {
                for (int i = 0; i < domains.Count; i++) { sb.AppendLine(MatrixRow(i)); }
                sb.AppendLine(MatrixTotals());
                sb.Append("看某一列每一格的原因：cwp_matrix <領域或編號>；全部的原因：cwp_matrix 全部");
            }
            else if (args == "全部" || args.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < domains.Count; i++) { MatrixNotes(i, sb); }
                sb.Append(MatrixTotals());
            }
            else
            {
                int found = FindDomain(args);
                if (found < 0) { return $"{MatrixTag}不認得「{args}」：cwp_matrix [領域或編號 1–{domains.Count} | 全部]；領域：{DomainNames()}"; }
                MatrixNotes(found, sb);
                sb.Length -= Environment.NewLine.Length;
            }
            SayFaulted();
            return sb.ToString();
        }

        /// <summary>The first line: how many domains, when the host last ran (round time), and whether CWP is on at all.</summary>
        private static string MatrixHeader()
        {
            string when = double.IsNegativeInfinity(lastTick) || double.IsNaN(lastTick)
                ? "這一回合還沒跑過（沒有回合，或回合剛開始）"
                : $"最後一次在回合第 {Clock(lastTick - WorldState.RoundStart)}（{Math.Max(0, Timing.TotalTime - lastTick):0} 秒前）";
            string off = Config.Enabled ? "" : "；CWP 已關閉（<CrewWorkPriorities enabled=\"false\">）：下面是程式涵蓋的範圍，現在全部是原版行為";
            return $"{MatrixTag}全船能力矩陣：{domains.Count} 個領域 × 5 格，{when}{off}" + Environment.NewLine +
                "● 有　◐ 部分　○ 只有原版　✕ 沒有　關 設定關閉　故障 本回合停用　？ 還沒回答；數字是那一格這一秒產生的筆數";
        }

        /// <summary>One domain's row: its number and name, then each stage's mark and count ("維生｜準備 ◐｜察覺 ● 12｜…"); a faulted row starts with "！".</summary>
        private static string MatrixRow(int i)
        {
            var sb = new StringBuilder();
            bool faulted = false;
            sb.Append($"{i + 1,2}. {domains[i].Name}");
            for (int s = 0; s < Stages; s++)
            {
                var answer = last[i, s];
                faulted |= answer.State == StageState.Faulted;
                sb.Append($"｜{Stage.Words((ShipStage)s)} {Stage.Mark(answer.State)}");
                if (answer.Produced > 0) { sb.Append($" {answer.Produced}"); }
            }
            return faulted ? "！" + sb : sb.ToString();
        }

        /// <summary>One domain's five cells in full: the mark, the note (the gap, reason, vanilla's part or switch) and the count.</summary>
        private static void MatrixNotes(int i, StringBuilder sb)
        {
            sb.AppendLine($"{MatrixTag}{i + 1}. {domains[i].Name}：");
            for (int s = 0; s < Stages; s++)
            {
                var answer = last[i, s];
                string note = answer.State switch
                {
                    StageState.Unset => "還沒回答（這一回合還沒跑到）",
                    StageState.Ran => "有",
                    _ => answer.Note,
                };
                string count = answer.Produced > 0 ? $"（這一秒 {answer.Produced} 筆）" : "";
                sb.AppendLine($"  {Stage.Words((ShipStage)s)} {Stage.Mark(answer.State)}：{note}{count}");
            }
        }

        /// <summary>The count of each mark over every cell.</summary>
        private static string MatrixTotals()
        {
            var counts = new int[(int)StageState.Faulted + 1];
            for (int i = 0; i < domains.Count; i++)
            {
                for (int s = 0; s < Stages; s++)
                {
                    int state = (int)last[i, s].State;
                    if (state >= 0 && state < counts.Length) { counts[state]++; }
                }
            }
            return $"合計 {domains.Count * Stages} 格：● {counts[(int)StageState.Ran]}、◐ {counts[(int)StageState.Partial]}、" +
                $"○ {counts[(int)StageState.Vanilla]}、✕ {counts[(int)StageState.NotCovered]}、關 {counts[(int)StageState.Off]}、" +
                $"故障 {counts[(int)StageState.Faulted]}、？ {counts[(int)StageState.Unset]}";
        }

        /// <summary>Each faulted cell, red in the console (the text returned to a remote admin carries its "故障" mark).</summary>
        private static void SayFaulted()
        {
            for (int i = 0; i < domains.Count; i++)
            {
                for (int s = 0; s < Stages; s++)
                {
                    var answer = last[i, s];
                    if (answer.State != StageState.Faulted) { continue; }
                    DebugConsole.NewMessage($"{MatrixTag}故障：「{domains[i].Name}」的{Stage.Words((ShipStage)s)}：{answer.Note}", Color.Red);
                }
            }
        }

        /// <summary>The domain a word names: its number (1-based), its name, its class name ("Medical", "MedicalDomain"), or the one name containing it (−1: none, or several).</summary>
        private static int FindDomain(string word)
        {
            if (int.TryParse(word, out int number)) { return number >= 1 && number <= domains.Count ? number - 1 : -1; }
            int partial = -1, partials = 0;
            for (int i = 0; i < domains.Count; i++)
            {
                string name = domains[i].Name, type = domains[i].GetType().Name;
                if (name == word || type.Equals(word, StringComparison.OrdinalIgnoreCase) ||
                    type.Equals(word + "Domain", StringComparison.OrdinalIgnoreCase)) { return i; }
                if (name.Contains(word)) { partial = i; partials++; }
            }
            return partials == 1 ? partial : -1;
        }

        /// <summary>Every domain's number and name, for the "unknown word" answer.</summary>
        private static string DomainNames()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < domains.Count; i++) { sb.Append(i == 0 ? "" : "、").Append($"{i + 1} {domains[i].Name}"); }
            return sb.ToString();
        }

        /// <summary>Round seconds as "M 分 S 秒".</summary>
        private static string Clock(double seconds)
        {
            int total = (int)Math.Max(0, seconds);
            return $"{total / 60} 分 {total % 60} 秒";
        }
    }
}
