// 2.22.1 P1 home loop: cwp_home (SPEC §3, §8.4): the home port's state on the console, and "bring …" for the host's
// character (P2's PlayerRequests.FromConsole). Runs where the hook runs: the server, or single player.
using Barotrauma;
using System;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>cwp_home: the mode, the watch, the backlog, the open home jobs, the rest and the docked summary; "bring …".</summary>
    internal static partial class HomeLoop
    {
        /// <summary>The open jobs listed at most (the rest counted).</summary>
        private const int JobLines = 12;

        /// <summary>
        /// cwp_home: the home port's state (mode and docked minutes, the watch, the backlog, the open home jobs with their
        /// holders, the rest, Harbor.Summary); "bring &lt;item&gt; [n]" (also 拿, 送) asks for it for the host's character.
        /// </summary>
        public static string Command(string args)
        {
            try
            {
                string text = (args ?? "").Trim();
                int space = text.IndexOf(' ');
                string verb = space < 0 ? text : text.Substring(0, space);
                if (verb.Equals("bring", StringComparison.OrdinalIgnoreCase) || verb == "拿" || verb == "送")
                {
                    var host = HostCharacter();
                    if (host == null) { return "[CWP 母港] 找不到主機的角色（要有一個活著的玩家角色）"; }
                    return PlayerRequests.FromConsole(space < 0 ? "" : text.Substring(space + 1).Trim(), host);
                }
                return Report(Timing.TotalTime);
            }
            catch (Exception e)
            {
                ModLog.Error("HomeLoop.Command", e);
                return $"[CWP 母港] 出錯了：{e.Message}";
            }
        }

        /// <summary>The state in a few lines (the summary last, when P4's Harbor.Summary has one).</summary>
        private static string Report(double now)
        {
            var sb = new StringBuilder();
            sb.Append("[CWP 母港] ").Append(HomeModes.Words(Mode));
            if (Stay != HomeMode.Away)
            {
                sb.Append($"｜停靠 {HomeScope.StationName(HomeScope.Station)} {DockedFor(now) / 60.0:0} 分");
                if (!Fixes.DockedLoop.On) { sb.Append("（<HomeFixes loop=\"false\">：家裡的工作不上工作板）"); }
            }
            var watcher = SubWatch.Watcher;
            string watch = !Fixes.HomeWatch.On ? "關閉（<Home subwatch> 照舊）"
                : watcher == null ? (SubWatch.Wanted ? "還沒有人" : "不需要")
                : watcher == SubWatch.Warden() ? $"{watcher.Name}（顧反應爐）" : watcher.Name;
            sb.Append($"｜值班：{watch}");
            sb.Append($"｜待辦：{HomeBacklog.Words()}");
            sb.Append(Resting ? "｜休息中" : "");
            sb.Append($"｜本回合：上板 {HomeJobs.Published}、做完 {HomeJobs.Finished}、撤回 {HomeJobs.Withdrawn}、放棄 {HomeJobs.GivenUp}、值班 {SubWatch.Grants} 次、休息 {RestPeriods} 次");
            var jobs = HomeJobs.All;
            foreach (var job in jobs.Take(JobLines))
            {
                var key = job.Offer.Key;
                string holder = HomeJobs.HolderOf(job)?.Name;
                string state = holder != null ? $"→ {holder}"
                    : WorkFeed.TryGet(key, out var entry) && entry.State == FeedState.Blocked ? $"等（{entry.Why}）" : "還沒人做";
                sb.Append($"\n  {WorkKinds.Label(key.Kind)}｜{HomeTasks.Label(HomeTasks.Of(key))}｜{job.Offer.Label}{(job.Place == HomePlace.Station ? "（哨站）" : "")} {state}");
            }
            if (jobs.Count > JobLines) { sb.Append($"\n  …還有 {jobs.Count - JobLines} 件"); }
            string summary = SummaryText();
            if (summary.Length > 0) { sb.Append('\n').Append(summary); }
            return sb.ToString();
        }

        /// <summary>
        /// The host's character: single player's controlled character; on a server the owner client's (GameServer.OwnerConnection);
        /// else the only living human player on our team. Null: none of these.
        /// </summary>
        private static Character HostCharacter()
        {
            if (GameMain.NetworkMember == null && Character.Controlled is Character controlled && !controlled.IsDead) { return controlled; }
#if SERVER
            var server = GameMain.Server;
            if (server?.OwnerConnection != null)
            {
                var owner = server.ConnectedClients.FirstOrDefault(c => c.Connection == server.OwnerConnection)?.Character;
                if (owner != null && !owner.IsDead && !owner.Removed) { return owner; }
            }
#endif
            var players = Character.CharacterList.Where(c => c.IsHuman && !c.IsBot && !c.IsDead && !c.Removed && c.OnOurTeam()).ToList();
            return players.Count == 1 ? players[0] : null;
        }
    }
}
