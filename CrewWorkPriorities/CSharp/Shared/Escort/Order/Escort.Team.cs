using Barotrauma;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>Read-only view of escort orders and reinforcements, including hands still aboard and on their way back.</summary>
    internal static partial class Escort
    {
        /// <summary>The low word of a kept reinforcement key is the guard's id. Only the call knows its leader.</summary>
        internal static int SortieLeader(WorkKey key) =>
            key.Kind == WorkKind.Job && key.Sub == (int)ErrandSource.Sortie &&
            sortieCalls.TryGetValue(key.Target, out var call) && call.Charge != null && !call.Charge.Removed ? call.Charge.ID : 0;

        /// <summary>A boarding or extraction lease can already account for the automatic escort it started.</summary>
        internal static bool EscortKey(WorkKey key) => key.Kind is WorkKind.Boarding or WorkKind.Extract ||
            (key.Kind == WorkKind.Job && key.Sub == (int)ErrandSource.Sortie);

        /// <summary>Ending a command is not evidence that a missing escort reached a crew hull.</summary>
        internal static bool ExpectedBack(Character bot) => Settings.Enabled && Mine.outstanding.ContainsKey(bot);

        /// <summary>Once per escort tick. Reuse the departure scan and check only those who really left.</summary>
        private static void CheckReturns()
        {
            var roll = Mine.outstanding;
            if (roll.Count == 0) { return; }
            if (!Settings.Enabled) { roll.Clear(); return; }
            var drop = Mine.offRoll;
            drop.Clear();
            foreach (var (bot, leader) in roll)
            {
                bool managed = Config.IsManagedBot(bot);
                if (Departure.StillMissing(managed, managed && AboardNow(bot))) { continue; }
                drop.Add(bot);
                string result = managed ? "已返船" : "已離隊，未列為返船";
                Journal.Note(Journal.Board, $"出艙點名：領隊 #{leader}，{bot.Name} {result}");
            }
            foreach (var bot in drop) { roll.Remove(bot); }
            drop.Clear();
        }

        /// <summary>Detached hands are notices, never fresh grants. Do not reveal their remote position or issue a new order.</summary>
        private static void PendingReturns(GoalView view, StringBuilder report)
        {
            foreach (var (bot, leader) in Mine.outstanding)
            {
                if (!Config.IsManagedBot(bot) || AboardNow(bot)) { continue; }
                var active = Of(bot);
                if (active != null && !active.Abandon && (report != null || active.Charge is Character owner && !owner.Removed && !owner.IsDead)) { continue; }
                string status = $"{bot.Name}（#{bot.ID}）未確認返船，陪同已中斷";
                view?.Add(GoalKind.Sortie, leader, "待點名", status, null, false);
                if (report == null) { continue; }
                if (report.Length > 0) { report.AppendLine(); }
                report.Append($"原領隊 #{leader}｜{status}");
            }
        }

        /// <summary>The order, whether issued by a player or dispatched, appears once. A parked hand is not on scene.</summary>
        internal static void AddGoals(GoalView view)
        {
            Boarding.AddGoals(view);
            if (!Settings.Enabled) { return; }
            PendingReturns(view, null);
            foreach (var bot in Character.CharacterList)
            {
                if (!Config.IsManagedBot(bot) || bot.Removed || bot.IsDead || Of(bot) is not AIObjectiveEscort escort ||
                    escort.Abandon || escort.Charge is not Character leader || leader.Removed || leader.IsDead) { continue; }
                var lease = escort.Auto ? Leases.Table.FirstOrDefault(l => l.Live && l.Bot == bot && l.Objective == escort && EscortKey(l.Key)) : null;
                // Keep the board's reason for a pause or handover instead of replacing it with a stale escort phase.
                if (lease != null && (lease.State is LeaseState.Parked or LeaseState.Relieving || bot.IsIncapacitated)) { continue; }
                bool joined = escort.JoinedLeader;
                bool ready = joined && (escort.Role != EscortRole.Guard || escort.AvailableGuard);
                string role = RoleName(escort.Role) + (escort.Auto ? "增援" : "");
                string status = escort.TeamProgress();
                if (joined && !ready) { status += "，尚無法掩護"; }
                if (lease == null) { view.Add(GoalKind.Sortie, leader.ID, role, status, bot, ready); }
                else if (lease.Kind == WorkKind.Extract) { view.Note(GoalKind.Care, lease.Key.Target, "後送", status, bot, false, lease.Key); }
                else { view.Note(GoalKind.Sortie, leader.ID, role, status, bot, ready, lease.Key); }
            }
        }

        /// <summary>Group by the current charge, including a change of charge after the party splits. Never run the kit planner here.</summary>
        internal static string TeamReport()
        {
            if (!Config.IsAuthority) { return "請在伺服器或單人遊戲查看探索隊。"; }
            if (!Config.Enabled || !Settings.Enabled) { return "陪同出艙已關閉。"; }
            var report = new StringBuilder();
            var teams = Character.CharacterList.Where(Config.IsManagedBot)
                .Select(Of).Where(e => e != null && !e.Abandon)
                .GroupBy(e => e.Charge).OrderBy(g => g.Key?.ID);
            foreach (var team in teams)
            {
                if (report.Length > 0) { report.Append('\n'); }
                var leader = team.Key;
                report.Append(leader == null ? "陪同對象待確認" : $"領隊 #{leader.ID} {leader.Name}｜{TeamPlace(leader)}");
                report.Append($"｜現令隊員在船上 {team.Count(e => AboardNow(e.character))}/{team.Count()}");
                foreach (var escort in team.OrderBy(e => e.character.ID))
                {
                    var bot = escort.character;
                    report.Append($"\n  #{bot.ID} {bot.Name}（{RoleName(escort.Role)}{(escort.Auto ? "、增援" : "")}）");
                    report.Append($"｜{TeamPlace(bot)}｜{escort.TeamProgress()}｜{escort.TeamKit()}");
                    if (escort.CanCover) { report.Append("｜可就近掩護"); }
                }
            }
            PendingReturns(null, report);
            return report.Length == 0 ? "目前沒有陪同或增援中的探索隊。" : report.ToString();
        }

        /// <summary>A docked station is home for work, but still separate from a crew vessel for the roll call.</summary>
        private static bool AboardNow(Character c) => !c.Removed && !c.IsDead &&
            (c.CurrentHull ?? c.AnimController?.CurrentHull) is Hull hull && WorldState.IsCrewSub(hull.Submarine);

        /// <summary>The actual room matters even when the objective is already in the gathering or following phase.</summary>
        private static string TeamPlace(Character c)
        {
            if (c.Removed || c.IsDead) { return "已離隊"; }
            var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
            if (hull == null) { return c.AnimController?.InWater == true ? "水中" : "位置待確認"; }
            return HomeScope.PlaceOf(hull.Submarine) switch
            {
                HomePlace.Sub when IsExit(hull) => $"船上出口（{hull.RoomName}）",
                HomePlace.Sub => $"船內（{hull.RoomName}）",
                HomePlace.Station => $"己方哨站（{hull.RoomName}）",
                _ => $"船外設施（{hull.RoomName}）"
            };
        }
    }
}
