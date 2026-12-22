// 2.22.10 (integrator, SPEC-2.22.10 §10.2; NOTES-K1 §1.2, NOTES-K3 §5): the round report's 出港 line and the 2.22.10 [CWP RESULT]
// fields: the departure recall (K3), the timers (K1's Cadence peak), the reasons spoken without an id, the failed invariant
// parts and the docked roster scope. The 效能 line's 計時器 part is in Outcomes.Perf.cs, the 庫存 line's 重算 part below. Read only
// at the round's end: no per-tick cost.
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>The 2.22.10 round lines and RESULT fields.</summary>
    internal static partial class Outcomes
    {
        /// <summary>The stock ledger's own perf slot (StockLedger.Count.cs: <c>Perf.Own("庫存帳")</c>): the whole pass.</summary>
        private const string LedgerPerf = "庫存帳";
        /// <summary>2.22.10 audit (perf-2): the rows' count alone (StockLedger.Count.cs: <c>Perf.Part("庫存重算")</c>), the 重算.</summary>
        private const string RecountPerf = "庫存重算";

        /// <summary>Registers the 2.22.10 round lines (each "" when its area had nothing this round).</summary>
        private static void RegisterConsolidation()
        {
            Audit.Report("出港", DepartureLine);
        }

        /// <summary>
        /// The 出港 line (§10.2): "出港：召回 n 次、回船 a 人、沒回 m 人（倒下 x、受傷 h、命令 y、走不到 z、在救人 s、不明 u）、離港時在外面
        /// l 人" ("" when nothing was recalled and nobody was left outside).
        /// </summary>
        private static string DepartureLine() =>
            Departure.Recalls + Departure.RecallLeft == 0 ? "" : Departure.RoundLine();

        /// <summary>
        /// The 庫存 line (§10.2): the ledger's own line, then "｜重算 平均 a 毫秒、最慢 b 毫秒（整個帳 最慢 c 毫秒）": the rows'
        /// count alone (2.22.10 audit perf-2: the allocation-free part), then the whole pass with the slow rows and the sea
        /// plan (after Perf's warm-up). "" when the ledger has nothing to say.
        /// </summary>
        private static string StockLine()
        {
            string line = StockLedger.RoundLine();
            if (string.IsNullOrEmpty(line) || !Perf.Warm || Perf.MaxMs(LedgerPerf) <= 0.0) { return line; }
            return string.Format(CultureInfo.InvariantCulture, "{0}｜重算 平均 {1:0.00} 毫秒、最慢 {2:0.00} 毫秒（整個帳 最慢 {3:0.00} 毫秒）", line,
                Perf.AvgMs(RecountPerf), Perf.MaxMs(RecountPerf), Perf.MaxMs(LedgerPerf));
        }

        /// <summary>
        /// The 2.22.10 RESULT fields (§10.2): " recalls=n recall_back=n recall_missing=n recall_left=n recall_unknown=n
        /// timers_peak=n why_none=n invariant_fail=n dock_scoped=n"; 2.25.0: " idle=n idle_open=n idle_rest=n" (percent of the crew's time).
        /// </summary>
        internal static string ConsolidationResultFields() =>
            string.Format(CultureInfo.InvariantCulture, " recalls={0} recall_back={1} recall_missing={2} recall_left={3} recall_unknown={4}"
                + " timers_peak={5} why_none={6} invariant_fail={7} dock_scoped={8} idle={9} idle_open={10} idle_rest={11}",
                Departure.Recalls, Departure.RecallBack, Departure.RecallMissing, Departure.RecallLeft, Departure.RecallUnknown,
                Cadence.Peak, WhyWords.NoneSpoken, WorkBoard.InvariantFailures, WorkBoard.DockScoped,
                IdleWatch.IdleShare, IdleWatch.OpenShare, IdleWatch.PurposeShare);
    }
}
