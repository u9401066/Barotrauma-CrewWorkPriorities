using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>One console snapshot. Read live work, claims made by independent owners and actual field orders once.</summary>
    internal sealed class GoalView
    {
        internal static Action<GoalView> FieldOrders;

        /// <summary>A ready station or a partner in sight is a milestone. Only a publisher can finish a task.</summary>
        private sealed class Row
        {
            internal GoalLink Link;
            internal WorkKey Key;
            internal string Status;
            internal Character Hand;
            internal bool Ready, Waiting, Ended, Notice, Done;
        }

        private readonly List<Row> rows = new List<Row>();
        private readonly Dictionary<WorkKey, Row> byKey = new Dictionary<WorkKey, Row>();

        internal void Add(GoalKind kind, int target, string role, string status, Character hand, bool ready) =>
            Note(kind, target, role, status, hand, ready, default);

        internal void Note(GoalKind kind, int target, string role, string status, Character hand, bool ready, WorkKey key)
        {
            var row = new Row { Link = new GoalLink(kind, target, role), Key = key, Hand = hand, Status = status, Ready = ready };
            row.Notice = hand == null;
            row.Waiting = hand?.IsIncapacitated == true;
            if (!key.IsEmpty)
            {
                if (byKey.TryGetValue(key, out var old))
                {
                    if (old.Waiting && old.Hand != null) { return; }
                    rows.Remove(old);
                }
                byKey[key] = row;
            }
            if (row.Waiting) { row.Ready = false; row.Status = "失去行動能力，等待接替"; }
            rows.Add(row);
        }

        private void Task(WorkOffer offer, BoardLease lease, FeedEntry entry)
        {
            var key = entry == null ? lease.Key : offer.Key;
            var goal = WorkFeed.Classify?.Invoke(key) ?? default;
            if (goal.Kind == GoalKind.None) { return; }
            var row = new Row { Link = goal, Key = key };
            string label = entry == null ? lease.Label : offer.Label;
            if (entry != null && OpenWork.TreatmentHand(offer) is Character medic)
            {
                row.Hand = medic;
                row.Ready = true;
                row.Status = "治療中";
            }
            else if (entry?.State == FeedState.Blocked)
            {
                row.Status = $"等待：{entry.Why}";
                row.Waiting = true;
            }
            else if (lease?.Live == true && lease.Bot is Character bot && !bot.Removed && !bot.IsDead)
            {
                row.Hand = bot;
                row.Status = lease.State switch
                {
                    LeaseState.Parked => $"暫停：{lease.ParkWhy}",
                    LeaseState.Relieving => "交接中",
                    _ when key.Kind == WorkKind.Standby => "已預留，可隨時支援",
                    LeaseState.Working => "處理中",
                    _ => "已派，趕路中"
                };
                row.Waiting = lease.State is LeaseState.Parked or LeaseState.Relieving || bot.IsIncapacitated;
                if (bot.IsIncapacitated) { row.Status = "失去行動能力，等待接替"; }
            }
            else if (entry != null && offer.Advisory)
            {
                row.Status = OpenWork.Carrier(offer) ?? "僅提示";
                row.Notice = true;
            }
            else
            {
                row.Status = WorkBoard.DeadLetters.TryGetValue(key, out var dead) ? $"缺人：{dead.Reason}" : "等候派工";
                row.Waiting = true;
            }
            if (!string.IsNullOrEmpty(label)) { row.Status += $"　{label}"; }
            byKey[key] = row;
            rows.Add(row);
        }

        private void Read()
        {
            foreach (var entry in WorkFeed.Live()) { Task(entry.Offer, Leases.Holder(entry.Offer.Key), entry); }
            foreach (var l in Leases.Table)
            {
                if (l.Live && !byKey.ContainsKey(l.Key)) { Task(l.Offer, l, null); }
            }
            FieldOrders?.Invoke(this);
            foreach (var pair in WorkFeed.Ended)
            {
                if (byKey.ContainsKey(pair.Key) || GameClock.Now - pair.Value.At > WorkFeed.HistorySeconds) { continue; }
                rows.Add(new Row { Link = pair.Value.Goal, Key = pair.Key, Status = pair.Value.Status, Ended = true, Done = pair.Value.Done });
            }
        }

        private static string Label(GoalKind kind) => kind switch
        {
            GoalKind.Battle => "戰鬥整備", GoalKind.Sortie => "組隊出艙", GoalKind.Care => "救護",
            GoalKind.Fire => "滅火", GoalKind.Leak => "堵漏", GoalKind.Flood => "控水",
            GoalKind.Power => "供電", GoalKind.Repair => "維修", GoalKind.Door => "艙門",
            GoalKind.Restore => "復原", GoalKind.Battery => "電池", GoalKind.Nest => "清除蟲巢",
            GoalKind.Request => "玩家請求", GoalKind.Supply => "協助補給", GoalKind.Salvage => "殘骸搜救",
            GoalKind.Station => "站點撤離", GoalKind.Departure => "離港", GoalKind.Watch => "值班",
            GoalKind.Armory => "軍備", GoalKind.Refit => "戰後整備", GoalKind.Stock => "補庫",
            GoalKind.Cargo => "搬運", GoalKind.Protection => "個人防護", GoalKind.Survey => "調查",
            GoalKind.Clinic => "醫務準備", GoalKind.Dialogue => "玩家決策", GoalKind.Cleanup => "整理", _ => kind.ToString()
        };

        private string Render(string filter)
        {
            var args = filter.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var kind = GoalKind.None;
            if (args.Length > 2 || (args.Length >= 1 && (!Enum.TryParse(args[0], true, out kind) ||
                !Enum.IsDefined(typeof(GoalKind), kind) || kind == GoalKind.None)) ||
                (args.Length > 1 && kind != GoalKind.Stock && !int.TryParse(args[1].TrimStart('#'), out _)))
            {
                return "用法：cwp_board goals [類別] [目標編號]，例如 cwp_board goals care";
            }
            string target = args.Length > 1 ? args[1].TrimStart('#') : null;
            var groups = rows.Where(r => (kind == GoalKind.None || r.Link.Kind == kind) &&
                (target == null || string.Equals(r.Link.StockKey ?? r.Link.Target.ToString(), target, StringComparison.OrdinalIgnoreCase)))
                .GroupBy(r => (r.Link.Kind, r.Link.Target, r.Link.StockKey))
                .OrderBy(g => g.All(r => r.Ended)).ThenBy(g => g.Key.Kind).ThenBy(g => g.Key.Target).ThenBy(g => g.Key.StockKey);
            var sb = new StringBuilder();
            foreach (var group in groups)
            {
                var active = group.Where(r => !r.Ended && !r.Notice).ToList();
                int hands = active.Where(r => !r.Waiting && r.Hand != null).Select(r => r.Hand.ID).Distinct().Count();
                if (sb.Length != 0) { sb.AppendLine(); }
                sb.Append($"{Label(group.Key.Kind)} ({group.Key.Kind}) #{group.Key.StockKey ?? group.Key.Target.ToString()}｜進行與待辦 {active.Count}｜已派 {hands} 人｜等待 {active.Count(r => r.Waiting)}｜確認到位 {active.Count(r => r.Ready)}");
                int recent = group.Count(r => r.Ended);
                if (recent > 0)
                {
                    int done = group.Count(r => r.Done);
                    sb.Append($"｜近 {WorkFeed.HistorySeconds:0} 秒完成 {done}、其他結束 {recent - done}");
                }
                foreach (var r in group.OrderBy(r => r.Ended).ThenBy(r => r.Key.Kind).ThenBy(r => r.Key.Sub))
                {
                    string who = r.Hand == null ? "" : r.Hand.Name + " ";
                    string prefix = r.Ended ? "最近結束" : r.Notice ? "提示" : r.Ready ? "已到位" : "";
                    sb.Append($"\n  {r.Link.Role}　{who}{r.Status}");
                    if (prefix.Length > 0) { sb.Append($"（{prefix}）"); }
                    if (!r.Key.IsEmpty) { sb.Append($" [{r.Key}]"); }
                }
            }
            return sb.Length > 0 ? sb.ToString() : "目前沒有相符的合作目標";
        }

        internal static string Report(string filter)
        {
            if (!WorkBoard.Active || !Config.Enabled) { return "工作板已關閉"; }
            var view = new GoalView();
            view.Read();
            return view.Render(filter);
        }
    }
}
