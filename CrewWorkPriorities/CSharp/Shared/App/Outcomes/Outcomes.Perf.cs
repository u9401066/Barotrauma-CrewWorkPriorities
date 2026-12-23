// 2.22.4 (K1; SPEC-2.22.4 §10.2, §11): the frame driver's round line and its [CWP RESULT] fields. Registered in
// Outcomes.Register ("效能") and appended to the RESULT line (C0, integrator). Only read at the round's end: no per-tick cost.
using System.Globalization;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The round report's frame and phase line, and its RESULT fields (2.22.4 §10.2, §11).</summary>
    internal static partial class Outcomes
    {
        /// <summary>The Departure check's Perf name (its own module and its spread job count there).</summary>
        private const string DepartPerf = "出航安全檢查";

        /// <summary>
        /// The round line of the frame driver ("" before Perf's warm-up ended): "最慢畫格 X 毫秒、超過 8 毫秒 N 格（the three slowest,
        /// each with why）；工作板 平均 a / 最慢 b 毫秒；出航檢查 最慢 c；相位最慢「P」d；退回舊路 L；過期 S", then the phases over
        /// budget and deferred, the patch clock, and the slicer when off (A17). Prefixed 「效能：」 by the report.
        /// </summary>
        internal static string FrameReport()
        {
            if (!Perf.Warm) { return ""; }
            var sb = new StringBuilder();
            sb.Append($"最慢畫格 {Perf.FrameMark.WorstMs:0.0} 毫秒、超過 8 毫秒 {Perf.FrameMark.Slow} 格");
            if (Perf.FrameMark.Round.Slowest.Count > 0) { sb.Append($"（{string.Join("、", Perf.FrameMark.Round.Slowest)}）"); }
            sb.Append($"；工作板 平均 {Perf.FrameMark.BoardAvgMs:0.00} / 最慢 {Perf.FrameMark.BoardMaxMs:0.00} 毫秒");
            sb.Append($"；出航檢查 最慢 {Perf.MaxMs(DepartPerf):0.0} 毫秒");
            var (phase, phaseMs) = Phases.Slowest();
            sb.Append(phase.Length > 0 ? $"；相位最慢「{phase}」{phaseMs:0.0} 毫秒" : "；相位：沒有跑");
            sb.Append($"；退回舊路 {FrameDriver.LazyRuns} 次");
            if (FrameDriver.Fallbacks > 0) { sb.Append($"（畫格驅動停了 {FrameDriver.Fallbacks} 回）"); }
            var (stale, worst) = Spread.StaleTotal();
            sb.Append(stale > 0 ? $"；過期 {stale} 次（最多：{worst}）" : "；過期 0");
            int over = Phases.OverTotal(), skipped = Phases.SkippedTotal();
            if (over > 0) { sb.Append($"；相位超過預算 {over} 次"); }
            if (skipped > 0) { sb.Append($"、延後 {skipped} 次"); }
            string clock = PatchClock.Words();
            if (clock.Length > 0) { sb.Append($"；{clock}"); }
            // 2.22.10 (NOTES-K1 §1.2, §10.2): "｜計時器：錯開 N 個、同一幀最多 M 個".
            sb.Append($"｜{Cadence.Words()}");
            return sb.ToString();
        }

        /// <summary>
        /// The ASCII fields of the [CWP RESULT] line, each with a leading space: frame_max (ms), frame_slow (frames over 8 ms),
        /// phase_max (the slowest phase's run, ms), lazy (lazy chain runs), board_avg and board_max (phase 5 + phase 6 of one
        /// cycle, or the lazy tick, ms), depart_max (the Departure check's longest call or slice, ms). After Perf's warm-up. 2.26.0: then
        /// what the table counts (Perf.CostFields).
        /// </summary>
        internal static string FrameResultFields()
        {
            var (_, phaseMs) = Phases.Slowest();
            return string.Format(CultureInfo.InvariantCulture,
                " frame_max={0:0.0} frame_slow={1} phase_max={2:0.0} lazy={3} board_avg={4:0.00} board_max={5:0.00} depart_max={6:0.0}",
                Perf.FrameMark.WorstMs, Perf.FrameMark.Slow, phaseMs, FrameDriver.LazyRuns, Perf.FrameMark.BoardAvgMs,
                Perf.FrameMark.BoardMaxMs, Perf.MaxMs(DepartPerf)) + Perf.CostFields();
        }
    }
}
