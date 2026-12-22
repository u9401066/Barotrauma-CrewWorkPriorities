// 2.22.1 P1 home loop: cwp_home (SPEC §3, §8.4): the home port's state on the console, and "bring …" for the character
// of whoever typed it (P2's PlayerRequests.FromConsole). Runs where the hook runs: the server, or single player.
using Barotrauma;
using Barotrauma.Networking;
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
        /// holders, the rest, Harbor.Summary); "bring &lt;item&gt; [n]" (also 拿, 送) asks for it for the character of
        /// <paramref name="sender"/>, the player who sent the command; for the host's when it was typed at the server.
        /// </summary>
        public static string Command(string args, Client sender = null)
        {
            try
            {
                string text = (args ?? "").Trim();
                int space = text.IndexOf(' ');
                string verb = space < 0 ? text : text.Substring(0, space);
                if (verb.Equals("bring", StringComparison.OrdinalIgnoreCase) || verb == "拿" || verb == "送")
                {
                    if (!Config.Enabled) { return "[CWP 母港] CWP 這一回合沒有在動作，沒有人會送"; }
                    var who = Asker(sender);
                    if (who == null) { return sender != null ? "[CWP 母港] 你現在沒有活著的角色可以送" : "[CWP 母港] 找不到主機的角色（要有一個活著的玩家角色）"; }
                    return PlayerRequests.FromConsole(space < 0 ? "" : text.Substring(space + 1).Trim(), who);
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
            }
            var watcher = SubWatch.Watcher;
            string watch = watcher == null ? (SubWatch.Wanted ? "還沒有人" : "不需要")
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
            string house = Household.Status();
            if (house.Length > 0) { sb.Append('\n').Append(house); }
            return sb.ToString();
        }

        /// <summary>
        /// The character of who typed a console command: 2.25.1, the player's who sent it (an admin's own, never the host's); the
        /// host's when it was typed at the server. Null: that player has no living character.
        /// </summary>
        internal static Character Asker(Client sender) =>
            sender == null ? HostCharacter() : sender.Character is Character c && !c.IsDead && !c.Removed ? c : null;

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
