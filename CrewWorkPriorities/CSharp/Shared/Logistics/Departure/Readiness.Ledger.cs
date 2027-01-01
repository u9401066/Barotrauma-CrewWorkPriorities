// 2.22.7 K1 (SPEC-2.22.7 §3.3, L3, D-7.3): the departure checklist reads its suits, oxygen tanks, welding fuel and medical kit
// numbers from the stock ledger (ShipLedger.TryWant: the top-up "Want", in port, so the numbers follow D5: suits crew + 1, two
// tanks per suit) instead of its own minimums. A line the ledger has no target for (a <Need> of priorities.xml without a
// ledger kind, the ledger off or not counted yet) keeps the 2.22.6 minimum. Each read is recorded for self-check 物流 (d).
// The purchase list (§3.4) is appended to cwp_ready.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The checklist's ledger reads (2.22.7 §3.3): the wanted numbers of its stock lines and kit, and the purchase list.</summary>
    internal static partial class Readiness
    {
        /// <summary>Only the configured medicine lines, with the same minimums as the departure report.</summary>
        internal static IEnumerable<(Need Line, int Want)> PortMedicine()
        {
            if (!Settings.Enabled) { yield break; }
            int crew = LivingCrew();
            foreach (var n in Settings.Needs)
            {
                if (n.Treats.Length == 0 || n.Ids.Length == 0) { continue; }
                int want = WantOf(n, crew);
                if (want > 0) { yield return (n, want); }
            }
        }


        /// <summary>The reader's name in self-check 物流 (d).</summary>
        private const string Reader = "整備";
        /// <summary>Scratch: the purchase list's lines for cwp_ready.</summary>
        private static List<string> buyLines => Mine.buyLines;

        /// <summary>
        /// How many of a stock line the checklist wants: the ledger's top-up for its kind (welding fuel: points over the points of
        /// a tank, rounded up) when the ledger wrote one, otherwise its own minimum (-1: one per crew member).
        /// </summary>
        private static int WantOf(Need need, int crew)
        {
            int own = need.Min < 0 ? crew : need.Min;
            if (need.Ledger is not StockKind kind || !StockLedger.On) { return own; }
            if (!ShipLedger.TryWant(new StockId(kind), out var want))
            {
                StockLedger.ReadMissed(Reader, new StockId(kind));
                return own;
            }
            StockLedger.ReadBy(Reader, true);
            float per = kind == StockKind.WeldFuel ? Math.Max(1f, Weights.Default.WeldFuelPerTank) : 1f;
            return Math.Max(0, (int)Math.Ceiling(want.Want / per - 0.001f));
        }

        /// <summary>A medical kit item's wanted count: the ledger's medicine row (report only) when it wrote one, else the kit's need.</summary>
        private static int KitWant(Identifier item, int need)
        {
            if (!StockLedger.On) { return need; }
            var id = new StockId(StockKind.Medicine, 0, item.Value);
            if (!ShipLedger.TryWant(id, out var want))
            {
                StockLedger.ReadMissed(Reader, id);
                return need;
            }
            StockLedger.ReadBy(Reader, true);
            return Math.Max(need, (int)Math.Ceiling(want.Want - 0.001f));
        }

        /// <summary>cwp_ready's purchase list part: "  建議購買：…" lines (nothing with &lt;StockFixes advisebuy&gt; off or nothing to buy).</summary>
        private static void BuyLines(StringBuilder sb)
        {
            if (PurchaseList.Lines(buyLines) == 0) { return; }
            sb.AppendLine($"  建議購買（船上補不到{(PurchaseList.AtStore ? "" : "，價格在有商店的前哨站才讀得到")}）：");
            foreach (var line in buyLines) { sb.AppendLine($"    · {line}"); }
            buyLines.Clear();
        }
    }
}
