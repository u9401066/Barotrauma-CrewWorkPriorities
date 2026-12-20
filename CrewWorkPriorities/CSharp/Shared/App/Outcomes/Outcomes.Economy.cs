// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §15.1 item 9). Owner after fan-out: K2. Registered in Outcomes.Register (C0).
// The round report's words of the board's economics (§4–§8, §25: the solves and their cost, the dead letters, the shadow
// appraisal, the path cache) and the helm (§22).
using System.Collections.Generic;
using System.Diagnostics;

namespace CrewWorkPriorities
{
    /// <summary>The round report's lines of the board's economics and the helm (ADDENDUM §4–§8, §22).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// "工作板：求解 N 次…｜每次平均 x 毫秒、最長 y 毫秒｜死信 D（人命 a、船 b）｜最常見原因：…｜派工比對…｜路徑快取…｜掌舵：換手
        /// N 次（不得已 a：…）"; the parts with nothing to say are left out ("" when the board never ticked).
        /// </summary>
        internal static string EconomyReport()
        {
            var parts = new List<string>();
            if (WorkBoard.Ticks > 0)
            {
                var slot = Perf.Of(WorkBoard.PerfTick);
                double ms = 1000.0 / Stopwatch.Frequency;
                double avg = slot.Calls > 0 ? slot.Ticks * ms / slot.Calls : 0;
                string solves = Fixes.Events.On
                    ? $"求解 {WorkBoard.Solves} 次、略過 {WorkBoard.SolvesSkipped} 次（有事 {WorkBoard.SolvesByEvent}、時限 {WorkBoard.SolvesByKnee}、逾時 {WorkBoard.SolvesByTime}）"
                    : $"求解 {WorkBoard.Solves} 次（每秒）";
                parts.Add($"工作板：{solves}｜每次平均 {avg:0.00} 毫秒、最長 {slot.MaxTicks * ms:0.0} 毫秒");
            }
            AddPart(parts, WorkBoard.DeadLetterSummary());
            AddPart(parts, WorkBoard.IsolatedSummary());
            AddPart(parts, PathCache.Summary());
            AddPart(parts, HelmWatch.ChurnSummary());
            if (WorkBoard.Recorded > 0) { parts.Add($"錄製求解 {WorkBoard.Recorded} 次"); }
            return string.Join("｜", parts);
        }

        /// <summary>Adds a part that has something to say.</summary>
        private static void AddPart(List<string> parts, string part)
        {
            if (!string.IsNullOrEmpty(part)) { parts.Add(part); }
        }
    }
}
