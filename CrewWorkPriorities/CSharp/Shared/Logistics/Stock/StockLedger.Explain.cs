// 2.22.7 K1 (SPEC-2.22.7 §10.1, §10.2, §10.3): the ledger in words. "[CWP 庫存]" lines when a row's state changes (Key for the
// targets, Detail for the battery, storage, medicine, blood and turret rows; at most one a row every 30 s), Explain (cwp_ready),
// the round line 庫存, the readers' target sources and the self-check group 物流 (a)-(d), which prints only what is wrong.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The ledger's lines, its round line and its self-checks.</summary>
    internal static partial class StockLedger
    {
        /// <summary>A row says its state at most this often (s, §10.1).</summary>
        private const double SayGap = 30.0;
        /// <summary>A gap this old in a calm mode must have its work, its advice or its announcement (self-check (b), s).</summary>
        private const double GapGrace = 30.0;
        /// <summary>Each reader's last target read: from the ledger, whether the ledger had targets then, when (self-check (d)).</summary>
        private static Dictionary<string, (bool Ledger, bool Wants, double At)> reads => Mine.reads;
        /// <summary>Game seconds the ship was last seen outside a calm mode (self-check (b) gives a calm stretch its grace).</summary>
        private static ref double unCalmAt => ref Mine.unCalmAt;

        /// <summary>One "[CWP 庫存]" line (a key line prints with &lt;Board log&gt; off too).</summary>
        private static void Note(string text, bool key = false) => Journal.Note(Tag, text, always: key);

        /// <summary>
        /// A reader of targets (Recovery, Readiness, Harbor; HazardMap keeps its own) records where its last target came from:
        /// the ledger, or its own fallback (self-check 物流 (d)).
        /// </summary>
        internal static void ReadBy(string reader, bool fromLedger)
        {
            if (string.IsNullOrEmpty(reader)) { return; }
            reads[reader] = (fromLedger, ShipLedger.Wants.Count > 0, GameClock.Now);
        }

        /// <summary>
        /// A reader found no ledger target for <paramref name="id"/> and used its own: recorded as such only when the ledger has a
        /// row for it (it counted the stock but published no target: two sources); a stock the ledger doesn't count is no fault.
        /// </summary>
        internal static void ReadMissed(string reader, StockId id)
        {
            if (byId.ContainsKey(id)) { ReadBy(reader, false); }
        }

        /// <summary>A row's line when its state changed (met, or its first remedy), at most one every 30 s a row.</summary>
        private static void Say(Row row, double now)
        {
            if (!ShipMode.Gate(ShipGate.Ledger)) { unCalmAt = now; }
            string state = row.Missing > 0 ? row.First.ToString() : "met";
            if (state == row.Said || now - row.SaidAt < SayGap) { return; }
            if (row.Said.Length == 0 && row.Missing == 0) { return; }
            row.Said = state;
            row.SaidAt = now;
            string text = row.Missing == 0 ? $"{row.Label} 補齊了（{HaveText(row)}/{WantText(row)}）"
                : $"{row.Label} {HaveText(row)}/{WantText(row)}{RateText(row)} → {RemedyWord(row)}（{row.Why}）";
            if (row.Count != null) { Note(text, key: true); }
            else { Log.Detail(LogArea.Logistics, $"[CWP {Tag}] {text}"); }
        }

        /// <summary>
        /// Once a round, in the log: more suits than places for them, so some of them lie on the floor whatever the crew does. (A row with
        /// loose units of a lasting stock; the places are the fixed cabinets' slots that take one.)
        /// </summary>
        private static void SayPlaces(Row row)
        {
            int loose = LooseOnes(row);
            if (loose == 0 || placesSaid || row.Side != HomeSide.Sub || row.Count.Loose[0]?.Prefab is not ItemPrefab sample) { return; }
            int all = (int)Math.Floor(row.Have) + loose, places = Storage.PlacesFor(sample, HomePlace.Sub);
            if (places == 0 || all <= places) { return; }
            placesSaid = true;
            Log.Detail(LogArea.Logistics, $"[CWP {Tag}] {row.Label} {all} 套、放得下 {places} 套：{all - places} 套只能放地上");
        }

        /// <summary><see cref="SayPlaces"/> has spoken this round.</summary>
        private static ref bool placesSaid => ref Mine.placesSaid;

        /// <summary>The have in words (the battery in percent; what lasts with what lies about: "10＋散落 6").</summary>
        private static string HaveText(Row row) =>
            row.Id.Kind == StockKind.Battery ? $"{Percent(row.Have, row.Capacity)}%"
            : LooseOnes(row) is > 0 and int loose ? $"{row.Have:0.#}＋散落 {loose}" : row.Have.ToString("0.#");

        /// <summary>The whole-unit target in words (the battery's in percent).</summary>
        private static string WantText(Row row) =>
            row.Id.Kind == StockKind.Battery ? $"目標 {Percent(row.Base, row.Capacity)}%" : row.Want.ToString();

        /// <summary>A share of a capacity in whole percent.</summary>
        private static int Percent(float amount, float capacity) => capacity > 0f && !float.IsInfinity(capacity) ? (int)Math.Round(amount / capacity * 100f) : 0;

        /// <summary>The reorder point and the rate, when there is a rate ("（補貨點 2.5，每小時 0.5）").</summary>
        private static string RateText(Row row) =>
            row.Rate <= 0f ? "" : $"（補貨點 {row.Reorder:0.#}，每小時 {row.Rate:0.##}{(row.RateKnown ? "" : "，預設")}）";

        /// <summary>The first remedy in words with the missing count.</summary>
        private static string RemedyWord(Row row) => row.First switch
        {
            RemedyKind.Move => $"搬 {row.Missing}",
            RemedyKind.Refill => $"充 {row.Missing}",
            RemedyKind.Recycle => $"回收 {row.Missing}",
            RemedyKind.Craft => $"做 {row.Missing}",
            RemedyKind.Load => "裝填",
            RemedyKind.Charge => "調高充電",
            RemedyKind.DeconBin => "送拆解",
            RemedyKind.SalePile => "放待售櫃",
            RemedyKind.Advise => $"建議買 {row.Missing}",
            RemedyKind.Announce => "沒有人能處理",
            _ => "沒辦法",
        };

        /// <summary>A remedy's word in the remedy list (Explain).</summary>
        private static string Word(RemedyKind kind) => kind switch
        {
            RemedyKind.Move => "搬",
            RemedyKind.Refill => "充",
            RemedyKind.Recycle => "回收",
            RemedyKind.Craft => "做",
            RemedyKind.Load => "裝填",
            RemedyKind.Salvage => "拾回",
            RemedyKind.Charge => "充電",
            RemedyKind.DeconBin => "拆解箱",
            RemedyKind.SalePile => "待售櫃",
            RemedyKind.Advise => "建議購買",
            RemedyKind.Announce => "報告",
            _ => kind.ToString(),
        };

        /// <summary>
        /// One stock's row in words (cwp_ready, F3): have, target, top-up, reorder point, rate and its source, lead, the remedies
        /// with the first possible one marked, and why. "" when the ledger has no such row.
        /// </summary>
        internal static string Explain(StockId id)
        {
            var row = Of(id);
            if (row == null) { return ""; }
            var sb = new StringBuilder();
            sb.Append(row.Label).Append("：有 ").Append(HaveText(row)).Append("，目標 ").Append(WantText(row));
            if (row.Id.Kind != StockKind.Battery)
            {
                sb.Append("（補足 ").Append(row.TopUp.ToString("0.#")).Append("、補貨點 ").Append(row.Reorder.ToString("0.#"))
                    .Append("、每小時 ").Append(row.Rate.ToString("0.##")).Append(row.RateKnown ? "（這團的紀錄）" : "（預設）")
                    .Append("、前置 ").Append((row.Lead * 60f).ToString("0")).Append(" 分）");
            }
            sb.Append(" → 補救：");
            for (int i = 0; i < row.Remedies.Count; i++)
            {
                var kind = row.Remedies[i];
                sb.Append(i > 0 ? "、" : "").Append(kind == row.First && row.Missing > 0 ? $"[{Word(kind)}]" : Word(kind));
            }
            if (row.Missing > 0) { sb.Append("（").Append(row.Why).Append("）"); }
            if (row.ReportOnly) { sb.Append("｜只報告"); }
            return sb.ToString();
        }

        /// <summary>
        /// The round line 庫存 (§10.2): "庫存：缺口 N（工作 a、建議購買 b、沒辦法 c）｜本趟用掉：…｜補回：搬 x、充 y、回收 z、做 w、拾回 v｜製作用掉材料：…";
        /// "" with the ledger off or nothing to say.
        /// </summary>
        internal static string RoundLine()
        {
            if (!On) { return ""; }
            int gaps = 0, work = 0, advise = 0, none = 0;
            foreach (var row in order)
            {
                if (row.Missing <= 0) { continue; }
                gaps++;
                if (row.First == RemedyKind.Advise) { advise++; }
                else if (row.First == RemedyKind.Announce || row.First == RemedyKind.None) { none++; }
                else { work++; }
            }
            string used = UsedWords(6);
            int mv = RestoredBy(RemedyKind.Move), rf = RestoredBy(RemedyKind.Refill), rc = RestoredBy(RemedyKind.Recycle);
            int cr = RestoredBy(RemedyKind.Craft), sv = RestoredBy(RemedyKind.Salvage);
            if (order.Count == 0 && used.Length == 0 && mv + rf + rc + cr + sv == 0) { return ""; }
            return $"庫存：缺口 {gaps}（工作 {work}、建議購買 {advise}、沒辦法 {none}）｜本趟用掉：{(used.Length > 0 ? used : "沒有")}｜補回：搬 {mv}、充 {rf}、回收 {rc}、做 {cr}、拾回 {sv}{MaterialWords()}";
        }

        /// <summary>The RESULT fields (§10.2): open gaps, gaps with work, with advice, with nothing; rows whose rate is this campaign's.</summary>
        internal static (int Gaps, int Jobs, int Advise, int None, int RowsKnown) Result()
        {
            int gaps = 0, jobs = 0, advise = 0, none = 0, known = 0;
            foreach (var row in order)
            {
                if (row.RateKnown) { known++; }
                if (row.Missing <= 0) { continue; }
                gaps++;
                if (row.First == RemedyKind.Advise) { advise++; }
                else if (row.First == RemedyKind.Announce || row.First == RemedyKind.None) { none++; }
                else { jobs++; }
            }
            return (gaps, jobs, advise, none, known);
        }

        /// <summary>
        /// Self-check 物流 (§10.3, printed only when wrong), into <paramref name="problems"/>: (a) every row has a target (or is
        /// report only) and a remedy (I6); (b) every gap older than 30 s of calm has its work, its advice or its announcement;
        /// (c) one writer per stock (no StockId twice in the last second's levels); (d) every reader read the ledger's target
        /// while the ledger wrote targets (Recovery, Readiness, Harbor and HazardMap's welding fuel reserve); 2.22.10.2 K5 (e)
        /// the surgical rows (SurgicalStock.SelfCheck).
        /// </summary>
        internal static void SelfCheck(List<string> problems)
        {
            if (problems == null || !On || double.IsNaN(CountedAt)) { return; }
            double now = GameClock.Now;
            int ok = 0;
            string bad = null;
            foreach (var row in order)
            {
                bool fine = (row.Want > 0 || row.ReportOnly || row.Id.Kind == StockKind.Battery) && row.Remedies.Count > 0;
                if (fine) { ok++; } else { bad ??= row.Label; }
            }
            if (bad != null) { problems.Add($"每種庫存都有目標和至少一個補救方式（I6）{ok}/{order.Count}：{bad} 沒有"); }
            foreach (var row in order)
            {
                if (GapUncovered(row, now) is string why) { problems.Add($"缺口沒有變成工作或建議：{row.Label}（{why}）"); }
            }
            if (TwoWriters() is string twice) { problems.Add($"一個庫存只有一個寫入者：{twice} 這一秒寫了兩次"); }
            foreach (var pair in reads)
            {
                if (!pair.Value.Ledger && pair.Value.Wants) { problems.Add($"目標只有一個來源：{pair.Key} 用了自己的目標（{now - pair.Value.At:0} 秒前）"); }
            }
            if (HazardMap.ReserveSource.Length > 0 && HazardMap.ReserveSource != Source && ShipLedger.TryWant(new StockId(StockKind.WeldFuel), out _))
            {
                problems.Add($"目標只有一個來源：焊料保留量用了 {HazardMap.ReserveSource}");
            }
            SurgicalStock.SelfCheck(problems); // 2.22.10.2 K5: off means 2.22.10.1; on, the closing item has its row.
        }

        /// <summary>
        /// Why an old gap in calm has nothing (null: fine): the ledger's own move or craft with no job lately and no wait; a
        /// refill or recycle with no Empties job; an announcement or nothing-possible not said. Docked at home StockTargets'
        /// own monitor (I6) covers the moves and crafts.
        /// </summary>
        private static string GapUncovered(Row row, double now)
        {
            if (row.Missing <= 0 || row.ReportOnly || double.IsNaN(row.OpenSince)) { return null; }
            if (now - row.OpenSince < GapGrace || now - unCalmAt < GapGrace || !ShipMode.Gate(ShipGate.Ledger)) { return null; }
            switch (row.First)
            {
                case RemedyKind.Move:
                case RemedyKind.Craft:
                    if (Covered || !BoardJobs.On || row.Wait != null) { return null; }
                    return !double.IsNaN(row.JobAt) && now - row.JobAt <= GapGrace ? null : "沒有工作";
                case RemedyKind.Refill:
                case RemedyKind.Recycle:
                    return !BoardJobs.On || BoardJobs.CountOf((int)ErrandSource.EmptiesTrip) > 0 ? null : "空罐沒有工作";
                case RemedyKind.Charge:
                    // 2.22.8 (K3): a charge gap has PowerFeed's job on the board.
                    return !BoardJobs.On || BoardJobs.CountOf((int)ErrandSource.BatteryCharge) > 0 ? null : "充電沒有工作";
                case RemedyKind.SalePile:
                    // 2.22.7 review (ledger-1): a sale-pile gap has a move to the pile lately.
                    return now - Storage.SaleWantAt <= GapGrace ? null : "待售櫃沒有搬運";
                case RemedyKind.Announce:
                case RemedyKind.None:
                    return row.Said.Length > 0 ? null : "沒說";
                default: return null;
            }
        }

        /// <summary>A stock written twice in the last second's picture (null: none).</summary>
        private static string TwoWriters()
        {
            var stocks = ShipLedger.Stocks;
            for (int i = 0; i < stocks.Count; i++)
            {
                for (int j = i + 1; j < stocks.Count; j++)
                {
                    if (stocks[i].Id.Equals(stocks[j].Id)) { return stocks[i].Id.ToString(); }
                }
            }
            return null;
        }
    }
}
