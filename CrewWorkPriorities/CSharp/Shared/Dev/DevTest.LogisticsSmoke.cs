// 2.22.7 (integrator, SPEC-2.22.7 §10.3): the live check group 物流 from K1's accessor (NOTES-K1 §1): (a) every stock has a
// target and a remedy (I6), (b) every old gap in calm has its work or advice, (c) one writer per stock, (d) one target source;
// and K4's (NOTES-K4 §2): (e) the home facts match Home & Harbor's presence (R26). Read-only; only failures print.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The live check of the stock ledger (2.22.7, K1).</summary>
    internal static partial class DevTest
    {
        /// <summary>物流: the home facts (e), then the ledger's own self-check, one failure per problem; one pass when it counted and found none.</summary>
        private static void LogisticsSmoke()
        {
            string facts = HomeAndHarbor.FactsProblem();
            Check("物流：母港事實和 Home & Harbor 是否啟用一致", facts == null, facts ?? "");
            // 2.22.7 F1 (FIXPLAN-1218 S7-1): the shared "nowhere to put it" memory against a fresh search (Storage.SelfCheck).
            Storage.SelfCheck(Check);
            var rods = new StockTarget(StockKind.FuelRods, "", HomeSide.Station, TargetScale.PerMachine, 2f, 0, false, false, "");
            var fixedRods = new StockTarget(StockKind.FuelRods, "", HomeSide.Station, TargetScale.Fixed, 0f, 2, false, false, "");
            var boat = new StockTarget(StockKind.FuelRods, "", HomeSide.Sub, TargetScale.PerMachine, 2f, 0, false, false, "");
            Check("物流：無反應爐的站點不索取燃料棒，船上與固定目標仍檢查", StockLedger.IdleRodReserve(rods, 0, 0)
                && !StockLedger.IdleRodReserve(rods, 0, 1) && !StockLedger.IdleRodReserve(rods, 2, 0)
                && !StockLedger.IdleRodReserve(fixedRods, 0, 0) && !StockLedger.IdleRodReserve(boat, 0, 0)
                && StockRules.Remedies(rods.Kind, rods.Side).Count > 0);
            if (!StockLedger.On || double.IsNaN(StockLedger.CountedAt)) { return; }
            var problems = new List<string>();
            StockLedger.SelfCheck(problems);
            foreach (string problem in problems) { Check($"物流：{problem}", false); }
            if (problems.Count == 0) { Check("物流：目標、補救、一個寫入者、目標只有一個來源", true); }
        }
    }
}
