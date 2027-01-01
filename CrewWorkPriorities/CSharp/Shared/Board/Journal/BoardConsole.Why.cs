// 2.22.2 (K2, SPEC-2.22.2-ADDENDUM §7.3). cwp_board why <bot | key>: the cost model's terms behind a grant (gain, risk,
// absence, stock, time, the stick), the runner-up and every other bidder's cell or block; for a key without a grant its
// dead letter's reason. From the last solve's record (WorkBoard.LastCells); before the first solve, the 2.21 line only.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>cwp_board why with the cost model's terms (2.22.2 §7.3).</summary>
    internal static partial class BoardConsole
    {
        /// <summary>Other bidders listed at most.</summary>
        private const int WhyOthers = 6;

        /// <summary>cwp_board why &lt;bot | key&gt;: a crew member by name, else a live offer by its key (kind:target/sub) or label.</summary>
        private static string WhyOf(string arg)
        {
            if (arg.Length == 0) { return $"{Tag}用法：cwp_board why <名字 | 工作（種類:目標/子鍵，或名稱的一部分）>"; }
            var c = Find(arg);
            if (c != null)
            {
                string terms = BotTerms(c);
                return Tag + Journal.Why(c) + (terms.Length > 0 ? "\n" + terms : "");
            }
            var entry = WorkFeed.Live().FirstOrDefault(e => string.Equals(e.Offer.Key.ToString(), arg, StringComparison.OrdinalIgnoreCase))
                ?? WorkFeed.Live().FirstOrDefault(e => e.Offer.Label.IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0);
            if (entry != null) { return KeyTerms(entry); }
            // 2.22.8: a posted quiet dead letter has no offer (a stock row nobody can close).
            foreach (var pair in WorkBoard.DeadLetters)
            {
                var d = pair.Value;
                if (!string.Equals(pair.Key.ToString(), arg, StringComparison.OrdinalIgnoreCase) && d.Label.IndexOf(arg, StringComparison.OrdinalIgnoreCase) < 0) { continue; }
                return $"{Tag}為什麼：{d.Label}（{pair.Key}）\n  死信：沒人能去：{d.Reason}{IdOf(d.Why)}{(d.Quiet ? $"（{d.Area}，不算危機）" : "")}";
            }
            return $"{Tag}找不到「{arg}」（船員名字或工作）";
        }

        /// <summary>A bot's lease with its cell's terms and the other bidders ("" when the last solve has no cell of it).</summary>
        private static string BotTerms(Character bot)
        {
            var lease = Leases.Of(bot);
            if (lease == null || !WorkFeed.TryGet(lease.Key, out var entry) || !WorkBoard.LastCells.TryGetValue((bot.ID, lease.Key), out var cell)) { return ""; }
            var sb = new StringBuilder();
            sb.Append($"為什麼：{bot.Name} → {entry.Offer.Label}（{LayerTitle(lease.Key)}）");
            Terms(sb, bot.ID, entry.Offer, cell);
            Others(sb, lease.Key, bot.ID);
            return sb.ToString();
        }

        /// <summary>A key: its holder's terms, or the dead letter's reason, and every bidder's cell or block.</summary>
        private static string KeyTerms(FeedEntry entry)
        {
            var offer = entry.Offer;
            var key = offer.Key;
            var sb = new StringBuilder(Tag);
            sb.Append($"為什麼：{offer.Label}（{key}，{LayerTitle(key)}）");
            if (OpenWork.TreatmentHand(offer) is Character hand) { return sb.Append($"\n  {hand.Name} 治療中").ToString(); }
            var holder = Leases.Holder(key)?.Bot;
            if (holder != null && WorkBoard.LastCells.TryGetValue((holder.ID, key), out var cell))
            {
                sb.Append($"\n  {holder.Name} 在做");
                Terms(sb, holder.ID, offer, cell);
            }
            else if (holder != null) { sb.Append($"\n  {holder.Name} 在做（{(holder.IsPlayer ? "玩家" : "工作板以外的派法或上次求解沒有它的格子")}）"); }
            else if (WorkBoard.DeadLetters.TryGetValue(key, out var dead)) { sb.Append($"\n  死信：剩 {Math.Max(0f, dead.Clock):0} 秒，沒人能去：{dead.Reason}{IdOf(dead.Why)}{(dead.Quiet ? $"（{dead.Area}，不算危機）" : "")}"); }
            else if (entry.State == FeedState.Blocked) { sb.Append($"\n  做不了：{entry.Why}"); }
            else { sb.Append("\n  沒人做（上次求解沒派）"); }
            Others(sb, key, holder?.ID ?? 0, all: true);
            return sb.ToString();
        }

        /// <summary>The cell's terms in §7.3's three lines (lives in the Life and Ship layers, points in Rest).</summary>
        private static void Terms(StringBuilder sb, int bot, in WorkOffer offer, in CellTerms cell)
        {
            WorkBoard.LastStakes.TryGetValue(offer.Key, out var stake);
            WorkBoard.LastAppraisals.TryGetValue((bot, offer.Key), out var a);
            if (cell.Block != null)
            {
                sb.Append($"\n  不能：{cell.Block}");
                return;
            }
            string path = a.ExactPath ? "實際路徑" : "估計路徑";
            if (cell.Layer == Layer.Rest)
            {
                sb.Append($"\n  得：{cell.Points:0} 分＋預防 {stake.Prevented:0.00} 條命");
                sb.Append($"\n  減：自身風險 {cell.Risk:0.00}{PartsWords(cell.Parts)}｜離崗 {cell.Opp:0.00}｜耗材 {cell.Res:0.00}（×{Weights.Default.PointsPerLife:0} 分）｜時間 {cell.Time:0.0}（{a.Seconds:0} 秒，{path}）｜個人 {cell.Personal:+0;-0;0}");
                sb.Append($"\n  = {cell.Total:0} 分");
            }
            else
            {
                string what = cell.Layer == Layer.Life ? "人命" : "船沉";
                float later = Weights.Default.LaterBy(cell.Layer);
                sb.Append($"\n  得：{what} {stake.Lives:0.00} 條命 × q {stake.Q:0.00} ×（現在做 {cell.PNow:0.00} − 最快的人晚 {later:0} 秒做 {cell.PLater:0.00}）= {cell.Gain:0.000}");
                sb.Append($"\n  減：自身風險 {cell.Risk:0.000}{PartsWords(cell.Parts)}｜離崗 {cell.Opp:0.000}｜耗材 {cell.Res:0.000}｜時間 {cell.Time:0.000}（{a.Seconds:0} 秒，{path}）");
                sb.Append($"\n  = {cell.Total:0.000} 條命");
            }
            if (!stake.Explicit) { sb.Append("\n  （估計：預設的賭注；風險各項也是估計）"); }
        }

        /// <summary>The other bidders of a key: their cell, or why they can't, or the more important work they were given.</summary>
        private static void Others(StringBuilder sb, WorkKey key, int except, bool all = false)
        {
            var rows = new List<(int Bot, CellTerms Cell)>();
            foreach (var pair in WorkBoard.LastCells) { if (pair.Key.Item2.Equals(key) && pair.Key.Item1 != except) { rows.Add((pair.Key.Item1, pair.Value)); } }
            if (rows.Count == 0)
            {
                if (all) { sb.Append("\n  上次求解沒有人對它出價"); }
                return;
            }
            rows.Sort((x, y) => y.Cell.Total.CompareTo(x.Cell.Total));
            var words = new List<string>();
            foreach (var (id, cell) in rows.Take(all ? WhyOthers * 2 : WhyOthers))
            {
                string name = Journal.NameOf(id);
                var elsewhere = WorkBoard.LastGrants.Values.FirstOrDefault(g => g.MemberId == id && !g.Key.Equals(key));
                if (cell.Block != null) { words.Add($"{name} 不能（{cell.Block}）"); }
                else if (!elsewhere.Key.IsEmpty) { words.Add($"{name} 不能（{LayerTitle(elsewhere.Key)}：{LabelOf(elsewhere.Key)}）"); }
                else { words.Add($"{name} {Amount(cell)}{(cell.Risk > 0f ? $"（自身風險 {cell.Risk:0.00}：{cell.Parts.Worst()}）" : "")}"); }
            }
            sb.Append(all ? "\n  出價：" : "\n  次佳：").Append(string.Join("｜", words));
        }

        /// <summary>A key's layer in words with its number ("船，第 2 層"); "沒上板" when the last solve didn't place it.</summary>
        private static string LayerTitle(WorkKey key)
        {
            if (!WorkBoard.LastLayers.TryGetValue(key, out var layer)) { return "沒上板"; }
            return layer == Layer.Life ? "人命，第 1 層" : layer == Layer.Ship ? "船，第 2 層" : "其他，第 3 層";
        }

        /// <summary>A key's label from the feed (its key when gone).</summary>
        private static string LabelOf(WorkKey key) => WorkFeed.TryGet(key, out var e) ? e.Offer.Label : key.ToString();

        /// <summary>A cell's total with its unit.</summary>
        private static string Amount(in CellTerms cell) => cell.Layer == Layer.Rest ? $"{cell.Total:0} 分" : $"{cell.Total:0.000} 條命";

        /// <summary>The non-zero risk terms in words ("（水 0.02、火 0.01）"; "" when none).</summary>
        private static string PartsWords(in RiskParts p)
        {
            var parts = new List<string>();
            void Add(string word, float v) { if (v > 0f) { parts.Add($"{word} {v:0.00}"); } }
            Add("水壓", p.Pressure);
            Add("溺水", p.Drowning);
            Add("缺氧", p.LowAir);
            Add("火", p.Fire);
            Add("輻射", p.Radiation);
            Add("敵人", p.Hostile);
            Add("射界", p.Lane);
            return parts.Count == 0 ? "" : "（" + string.Join("、", parts) + "）";
        }

        /// <summary>2.22.10 (K1): a dead letter's reason id after its words ("［why.busy］"; empty for None).</summary>
        private static string IdOf(WhyId why) => WhyWords.Id(why) is string id && id.Length > 0 ? $"［{id}］" : "";
    }
}
