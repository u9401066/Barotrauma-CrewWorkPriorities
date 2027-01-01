// contract 2.21.0 (base commit, revision 2), filled by WP2 core-runtime (the minds sub-commands are delegated to
// Minds.Command; "check" to a delegate the integrator connects in App/BoardKinds.cs; 2.22.9: "legacy" is retired and only
// says so). The dump: BoardConsole.Dump.cs.
using Barotrauma;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// cwp_board: the board as text. No argument: the open tasks, the leases, the backlog line. "who": one line per crew
    /// member. "why &lt;name | key&gt;": that bot's reasons, or a task's (2.22.2: the cost model's terms, BoardConsole.Why.cs). "log [n]": the journal. "on|off|shadow [kind]": the switches at run time.
    /// "legacy" (2.22.9 D1): retired, it says so (switching a feature off is vanilla now). "check": the read-only live checks of 2.21 on
    /// this round (also run by itself at the round's end; 2.26.0: during play only with &lt;Board livecheck&gt;). "minds …" and "trait …": handed to the minds (Minds.Command).
    /// "dump": the snapshot as JSON next to the console logs. "record on|off" (2.22.2): the solve recorder.
    /// </summary>
    internal static partial class BoardConsole
    {
        /// <summary>
        /// The read-only live checks (Dev/DevTest.LiveCheck: each package's smoke checks without their invasive parts, which
        /// need devtest.flag); returns the summary line "[CWP 自檢] 通過 N、失敗 M（…）". Connected in App/BoardKinds.cs.
        /// </summary>
        public static Func<string> Check = () => "[CWP 自檢] 這個版本還沒有工作板的自檢";

        /// <summary>
        /// 2.26.0: the same checks a group at a step, for a spread job (&lt;Board livecheck="spread"&gt;); the last step hands the summary
        /// line on. Connected like <see cref="Check"/>.
        /// </summary>
        public static Func<Action<string>, IEnumerator> CheckSteps = done => Array.Empty<object>().GetEnumerator();

        /// <summary>The check running now runs by itself (not typed): it lists nothing, only failures and the summary.</summary>
        public static bool Automatic { get => Mine.Automatic; private set => Mine.Automatic = value; }

        /// <summary>The whole of <see cref="Check"/> run by itself (the round's end; WorkBoard's tick with livecheck="start").</summary>
        public static string CheckAutomatically()
        {
            string line = null;
            RunAutomatically(() => line = Check());
            return line;
        }

        /// <summary>Runs <paramref name="check"/> (a whole check, or one step) as one that wasn't typed.</summary>
        internal static void RunAutomatically(Action check)
        {
            Automatic = true;
            try { check(); }
            finally { Automatic = false; }
        }

        /// <summary>This summary line of a check says that something failed.</summary>
        internal static bool Failed(string line) => line != null && !line.Contains("失敗 0");

        /// <summary>The summary line of a check that ran by itself, red when something failed.</summary>
        internal static void SayCheck(string line) => Journal.Line(line, bad: Failed(line));

        /// <summary>On-demand reports from the features wired at startup.</summary>
        internal static Func<string> TeamReport;
        /// <summary>Battle stations, with a temporary order available to the same managers as board switches.</summary>
        internal static Func<string, string> BattleReport;
        /// <summary>Pre-departure briefing, registered by App.</summary>
        internal static Func<string, string> AssaultReport;
        /// <summary>The retrieval job source registered by the medical feature at startup.</summary>
        internal static int RetrievalSource = -1;

        /// <summary>The console's tag.</summary>
        private const string Tag = "[CWP 工作板] ";

        /// <summary>Runs one cwp_board command and returns the text to print.</summary>
        public static string Command(string args)
        {
            try { return Run((args ?? "").Trim()); }
            catch (Exception e) { return $"{Tag}指令出錯：{e.GetType().Name} {e.Message}"; }
        }

        /// <summary>Dispatches one command.</summary>
        private static string Run(string args)
        {
            if (!Config.IsAuthority) { return $"{Tag}工作板只在伺服器（或單人遊戲）上跑"; }
            var words = args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string verb = words.Length > 0 ? words[0].ToLowerInvariant() : "";
            string rest = words.Length > 1 ? string.Join(" ", words.Skip(1)) : "";
            switch (verb)
            {
                case "": return Overview();
                case "who": return $"{Tag}船員：\n{Journal.Who()}";
                case "why": return WhyOf(rest);
                case "log": return Log(rest);
                case "on": return Switch(BoardMode.On, rest);
                case "off": return Switch(BoardMode.Off, rest);
                case "shadow": return Switch(BoardMode.Shadow, rest);
                case "legacy": return Tag + Lines.Get("board.legacy.retired", "cwp_board legacy 已在 2.22.9 退役：關掉某個功能現在就是原版行為。");
                case "check": return Check();
                case "emergency": return Emergency();
                case "goals": return Tag + GoalView.Report(rest);
                case "team": return Tag + TeamReport?.Invoke();
                case "battle": return Tag + BattleReport?.Invoke(rest);
                case "assault": return Tag + AssaultReport?.Invoke(rest);
                case "minds":
                case "trait": return Minds.Command(args);
                case "dump": return Dump();
                case "record": return Record(rest);
                default:
                    return $"{Tag}不認得「{verb}」：cwp_board [who | goals [類別] [目標編號] | team | battle [start|stop] | assault [ship|station|prepare ship|prepare station|stop] | emergency | why <名字|工作> | log [n] | on|off|shadow [種類] | check | minds <0..1> | trait <名字> <特質> | dump | record on|off]";
            }
        }

        /// <summary>Mode, kinds, the open tasks, the leases, the backlog.</summary>
        private static string Overview()
        {
            var sb = new StringBuilder();
            double now = GameClock.Now;
            sb.Append(Tag).Append("模式：").Append(WorkBoard.ModeLine());
            sb.Append($"\n  待辦 {WorkFeed.Count} 件、租約 {Leases.Count} 個、排隊中的動作 {WorkBoard.Queued} 個、海圖第 {HullChart.Version} 版");
            var attended = new HashSet<WorkKey>();
            foreach (var e in WorkFeed.Live().OrderBy(e => e.Offer.Class).ThenBy(e => e.Offer.Clock))
            {
                var o = e.Offer;
                var holder = Leases.Holder(o.Key);
                string clock = o.HasClock ? $"，剩 {o.Clock:0} 秒" : "";
                string status = holder != null ? $"{holder.Bot?.Name}{(holder.State == LeaseState.Parked ? $"（暫停：{holder.ParkWhy}）" : "")}"
                    : e.State == FeedState.Blocked ? $"做不了：{e.Why}" : "沒人";
                if (OpenWork.TreatmentHand(o) is Character hand)
                {
                    status = $"{hand.Name} 治療中";
                    attended.Add(o.Key);
                }
                sb.Append($"\n  {WorkKinds.Label(o.Key.Kind)}｜{o.Label}｜{Journal.ClassWords(o.Class)}{clock}，{now - e.FirstSeen:0} 秒前｜{status}");
            }
            foreach (var l in Leases.Table)
            {
                if (WorkFeed.TryGet(l.Key, out var e) && e.IsLive) { continue; }
                sb.Append($"\n  （沒公告的租約）{l.Label}｜{l.Bot?.Name}｜{(l.State == LeaseState.Parked ? "暫停：" + l.ParkWhy : l.State.ToString())}");
            }
            // A bedside handoff may be newer than the last forecast. Keep the other roles for the same casualty.
            var backlog = WorkBoard.LastBacklog.Where(row => !attended.Contains(row.Key)).ToList();
            if (backlog.Count > 0)
            {
                int unstaffed = backlog.Count(r => r.Status == BacklogStatus.Unstaffed), late = backlog.Count(r => r.Status == BacklogStatus.Late);
                sb.Append($"\n  人手：沒人做 {unstaffed} 件、會來不及 {late} 件、做不了 {backlog.Count(r => r.Status == BacklogStatus.Blocked)} 件");
            }
            if (WorkBoard.Reentries > 0 || WorkBoard.Mutations > 0) { sb.Append($"\n  重入 {WorkBoard.Reentries} 次、決策時改到工作清單 {WorkBoard.Mutations} 次"); }
            // 2.22.7 K2 merge (NOTES-K2 §1): the one executor's refusals, silent replacements and placing failures (-1: no previous round).
            sb.Append($"\n  執行器：拒絕取代 {Executor.Trips.Refused}、被同類默默取代 {Executor.Trips.SilentReplaced}、放置失敗 {Executor.Trips.PlaceFailures}（上一局 {(Executor.Trips.PlaceFailuresLast < 0 ? "—" : Executor.Trips.PlaceFailuresLast.ToString())}）");
            return sb.ToString();
        }

        /// <summary>cwp_board record on|off (2.22.2 §8): the solve recorder for the replay tool, this round.</summary>
        private static string Record(string word)
        {
            string w = word.Trim().ToLowerInvariant();
            if (w != "on" && w != "off") { return $"{Tag}用法：cwp_board record on|off（現在：{(Fixes.Record.On ? "開" : "關")}）"; }
            return Tag + WorkBoard.SetRecording(w == "on");
        }

        /// <summary>cwp_board log [n].</summary>
        private static string Log(string n)
        {
            int count = int.TryParse(n, out int k) ? Math.Max(1, Math.Min(k, Journal.Keep)) : 30;
            var lines = Journal.Recent(count);
            return lines.Count == 0 ? $"{Tag}紀錄是空的" : $"{Tag}最近 {lines.Count} 行：\n" + string.Join("\n", lines);
        }

        /// <summary>cwp_board on|off|shadow [kind].</summary>
        private static string Switch(BoardMode mode, string kindWord)
        {
            if (kindWord.Length == 0) { return WorkBoard.SetMode(mode); }
            var kinds = new List<WorkKind>();
            if (!WorkKinds.TryParse(kindWord, kinds)) { return $"{Tag}不認得的種類「{kindWord}」（treat, carry, seekcare, selfcare, gun, watch, helm, standby, suit, fuel, help, cover, fireteam, duty, door, errand）"; }
            string line = "";
            foreach (var k in kinds) { line = WorkBoard.SetMode(mode, k); }
            return line;
        }

        /// <summary>A crew member by name (exact, then prefix, then contained; ignoring case).</summary>
        private static Character Find(string name)
        {
            var crew = Character.CharacterList.Where(c => c != null && !c.Removed && c.IsHuman && c.OnOurTeam()).ToList();
            return crew.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? crew.FirstOrDefault(c => c.Name != null && c.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                ?? crew.FirstOrDefault(c => c.Name != null && c.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
