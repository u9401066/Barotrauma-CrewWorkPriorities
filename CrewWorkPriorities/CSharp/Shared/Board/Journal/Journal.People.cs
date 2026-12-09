using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The journal's per-person part: why a bot does what it does (cwp_board why, cwp_status) and one line per crew member (who).</summary>
    internal static partial class Journal
    {
        /// <summary>A decline is shown this long.</summary>
        private const double DeclineShown = 120.0;

        /// <summary>Each bot's last lease event (what, why, when).</summary>
        private static readonly Dictionary<Character, (string What, string Why, double At)> lastEvent = new Dictionary<Character, (string, string, double)>();
        /// <summary>Each bot's recent declines (label, reason, when).</summary>
        private static readonly Dictionary<Character, List<(string Label, string Reason, double At)>> declines = new Dictionary<Character, List<(string, string, double)>>();

        /// <summary>Records a decline (a mind's refusal of a request or a bid), for who and why.</summary>
        internal static void Declined(Character bot, string label, string reason)
        {
            if (bot == null) { return; }
            if (!declines.TryGetValue(bot, out var list)) { declines[bot] = list = new List<(string, string, double)>(); }
            double now = Timing.TotalTime;
            list.RemoveAll(d => d.Label == label || now - d.At > DeclineShown);
            list.Add((label ?? "", reason ?? "", now));
        }

        /// <summary>Why the bot does what it does now: its lease and its reason, what it declined, what it would do next.</summary>
        public static string Why(Character bot)
        {
            if (bot == null) { return ""; }
            if (PlayerWatch.IsHuman(bot)) { return $"玩家 {bot.Name}｜{PlayerWords(PlayerWatch.Doing(bot))}（玩家只觀察，不指派）"; }
            var sb = new StringBuilder();
            sb.Append(bot.Name).Append('：');
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            var leases = Leases.All(bot).ToList();
            if (leases.Count == 0) { sb.Append("沒有租約｜在做 ").Append(Leases.Doing(manager)); }
            double now = Timing.TotalTime;
            bool first = true;
            foreach (var l in leases)
            {
                if (!first) { sb.Append("；"); }
                first = false;
                sb.Append(l.Label).Append('（').Append(HoldWords(l)).Append($"，{now - l.GrantedAt:0} 秒前拿到");
                if (l.State == LeaseState.Parked) { sb.Append($"，暫停中：{l.ParkWhy}"); }
                if (l.Drafted) { sb.Append("，規則指派"); }
                sb.Append('）');
                if (l.Reason.Length > 0) { sb.Append("理由：").Append(l.Reason); }
                if (WorkBoard.LastGrants.TryGetValue(l.Key, out var g) && g.MemberId == bot.ID && g.RunnerUp != 0)
                {
                    sb.Append("｜次佳：").Append(NameOf(g.RunnerUp));
                }
            }
            if (lastEvent.TryGetValue(bot, out var ev) && now - ev.At < 60.0)
            {
                sb.Append($"｜{now - ev.At:0} 秒前：{ev.What}{(ev.Why.Length > 0 ? "（" + ev.Why + "）" : "")}");
            }
            sb.Append("｜拒絕：").Append(DeclineWords(bot, now));
            sb.Append("｜下一件：").Append(NextWords(bot));
            return sb.ToString();
        }

        /// <summary>One line per crew member: trait, state, lease, next, declines (cwp_board who); players included.</summary>
        public static string Who()
        {
            var sb = new StringBuilder();
            double now = Timing.TotalTime;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsOnPlayerTeam || !c.IsHuman) { continue; }
                if (PlayerWatch.IsHuman(c))
                {
                    if (sb.Length > 0) { sb.Append('\n'); }
                    sb.Append($"玩家 {c.Name}｜{PlayerWords(PlayerWatch.Doing(c))}");
                    continue;
                }
                if (!Config.IsManagedBot(c)) { continue; }
                if (sb.Length > 0) { sb.Append('\n'); }
                var manager = (c.AIController as HumanAIController)?.ObjectiveManager;
                string trait = TraitSource.NameOf(c);
                string mind = Minds.WhoLine(c);
                sb.Append(c.Name).Append('｜').Append(c.Info?.Job?.Name?.Value ?? "無職業");
                // The minds' line starts with the trait itself ("膽小｜壓力 72 …"); the trait alone only when the minds have none.
                if (!string.IsNullOrEmpty(mind)) { sb.Append('｜').Append(mind); }
                else if (!string.IsNullOrEmpty(trait)) { sb.Append('｜').Append(trait); }
                sb.Append("｜現在：").Append(NowWords(c, manager));
                sb.Append("｜下一件：").Append(NextWords(c));
                sb.Append("｜拒絕：").Append(DeclineWords(c, now));
            }
            return sb.Length == 0 ? "（現在沒有船員）" : sb.ToString();
        }

        /// <summary>Records a bot's last lease event for <see cref="Why"/>.</summary>
        private static void Remember(Character bot, string what, string why)
        {
            if (bot != null) { lastEvent[bot] = (what ?? "", why ?? "", Timing.TotalTime); }
        }

        /// <summary>Forgets the per-person records (round start).</summary>
        private static void ForgetPeople()
        {
            lastEvent.Clear();
            declines.Clear();
        }

        /// <summary>"燃料留守（反應爐，最快 75 秒，栓繩 45 秒）" or what the bot does without a lease.</summary>
        private static string NowWords(Character bot, AIObjectiveManager manager)
        {
            var parts = new List<string>();
            foreach (var l in Leases.All(bot))
            {
                string state = l.State == LeaseState.Parked ? $"，暫停：{l.ParkWhy}" : "";
                string tether = l.Hold == LeaseHold.Tether && !float.IsInfinity(l.Leash) ? $"，栓繩 {l.Leash:0} 秒" : "";
                parts.Add($"{l.Label}{(state.Length + tether.Length > 0 ? $"（{(state + tether).TrimStart('，')}）" : "")}");
            }
            if (parts.Count == 0) { return Leases.Doing(manager); }
            return string.Join("；", parts);
        }

        /// <summary>The bot's next agenda step after the current one (the small crew's sequencer), or 無.</summary>
        private static string NextWords(Character bot)
        {
            AgendaRow? next = null;
            foreach (var a in WorkBoard.LastAgenda)
            {
                if (a.MemberId != bot.ID) { continue; }
                var current = Leases.Holder(a.Key);
                if (current != null && current.Bot == bot && current.State != LeaseState.Parked) { continue; }
                if (next == null || a.Step < next.Value.Step) { next = a; }
            }
            if (next == null) { return "無"; }
            string label = WorkFeed.TryGet(next.Value.Key, out var e) ? e.Offer.Label : next.Value.Key.ToString();
            return $"{label}（約 {next.Value.Start:0} 秒後{(next.Value.Resume ? "，回去接著做" : "")}）";
        }

        /// <summary>The bot's recent declines in words, or 無.</summary>
        private static string DeclineWords(Character bot, double now)
        {
            if (!declines.TryGetValue(bot, out var list) || list.Count == 0) { return "無"; }
            var shown = list.Where(d => now - d.At <= DeclineShown).Select(d => $"{d.Label}（{d.Reason}）").ToList();
            return shown.Count == 0 ? "無" : string.Join("、", shown);
        }

        /// <summary>What holding a lease does, in words.</summary>
        private static string HoldWords(BoardLease l) => l.Hold switch
        {
            LeaseHold.Tether => float.IsInfinity(l.Leash) ? "栓著" : $"栓繩 {l.Leash:0} 秒",
            LeaseHold.Pinned => "自己的事",
            LeaseHold.Reserve => "待命",
            _ => ClassWords(l.Class),
        };

        /// <summary>A class in words.</summary>
        internal static string ClassWords(WorkClass cls) => cls switch
        {
            WorkClass.Life => "人命",
            WorkClass.Ship => "船",
            WorkClass.Station => "崗位",
            WorkClass.Support => "支援",
            WorkClass.Upkeep => "維護",
            _ => "雜務",
        };

        /// <summary>What a player is seen doing, in words.</summary>
        internal static string PlayerWords(PlayerDoing doing) => doing switch
        {
            PlayerDoing.Helm => "在駕駛台",
            PlayerDoing.Turret => "在砲塔",
            PlayerDoing.Reactor => "在反應爐",
            PlayerDoing.Patient => "在照顧傷患",
            PlayerDoing.Welding => "在焊破洞",
            PlayerDoing.Repairing => "在修理",
            PlayerDoing.Fabricator => "在製造機",
            PlayerDoing.Outside => "在船外",
            _ => "沒在做工作板上的事",
        };

        /// <summary>A character's name by entity id ("#id" when gone).</summary>
        internal static string NameOf(int id) =>
            id > 0 && id <= ushort.MaxValue && Entity.FindEntityByID((ushort)id) is Character c ? c.Name : $"#{id}";
    }
}
