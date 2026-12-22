// contract 2.21.0 (base commit), filled by WP2 core-runtime: console lines with the area tag under <Board log>, the 30 s
// repeat limit, the 200-line ring for cwp_board log, the red problem lines (once per text per round) and the lease lines.
// Why and Who: Journal.People.cs.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The board's journal: every grant, park, resume, end, decline, draft and backlog change as one console line with its
    /// area tag ("[CWP 工作板]", "[CWP 交班]", "[CWP 人手]", "[CWP 心智]", "[CWP 燃料]"…), the last 200 kept for
    /// cwp_board log, and the per-bot "why" behind cwp_board why / who. Nothing an NPC does differently from the neutral
    /// choice goes unrecorded (I16).
    /// </summary>
    internal static partial class Journal
    {
        /// <summary>Area tag: the board itself.</summary>
        public const string Board = "工作板";
        /// <summary>Area tag: leases changing hands.</summary>
        public const string Handover = "交班";
        /// <summary>Area tag: the backlog (what isn't getting done).</summary>
        public const string Hands = "人手";
        /// <summary>Area tag: the roster and the players.</summary>
        public const string Roster = "名冊";
        /// <summary>Area tag: minds (declines, volunteers, drafts, asks).</summary>
        public const string Mind = "心智";
        /// <summary>Area tag: traits (unknown trait, overrides).</summary>
        public const string Trait = "性格";
        /// <summary>Area tag: the reactor's fuel and its warden.</summary>
        public const string Fuel = "燃料";
        /// <summary>How many lines cwp_board log keeps.</summary>
        public const int Keep = 200;
        /// <summary>An identical line is printed at most once in this many seconds.</summary>
        public const double RepeatGap = 30.0;

        /// <summary><see cref="Lease"/>'s verb: granted.</summary>
        public const string VerbGranted = "拿到";
        /// <summary><see cref="Lease"/>'s verb: parked.</summary>
        public const string VerbParked = "暫停";
        /// <summary><see cref="Lease"/>'s verb: resumed.</summary>
        public const string VerbResumed = "繼續";
        /// <summary><see cref="Lease"/>'s verb: ended.</summary>
        public const string VerbEnded = "結束";
        /// <summary><see cref="Lease"/>'s verb: expired without presence.</summary>
        public const string VerbExpired = "租約逾時";
        /// <summary><see cref="Lease"/>'s verb: handed over by the lease core (2.21.1: the watchdog, the absence budget).</summary>
        public const string VerbHanded = "交出";

        /// <summary>
        /// What a bot is doing, in words, for the journal and cwp_board who (vanilla's objectives by name; App may connect
        /// Executor.Trips.Describe for CWP's trips).
        /// </summary>
        public static Func<AIObjective, string> Describe = DescribeVanilla;

        /// <summary>The last lines, oldest first.</summary>
        private static readonly Queue<string> ring = new Queue<string>();
        /// <summary>When each line was last printed (the repeat limit).</summary>
        private static readonly Dictionary<string, double> printed = new Dictionary<string, double>();
        /// <summary>Problem lines said this round.</summary>
        private static readonly HashSet<string> problems = new HashSet<string>();

        /// <summary>One line "[CWP tag] text" to the console (and the ring buffer); <paramref name="always"/> ignores &lt;Board log&gt;.</summary>
        public static void Note(string tag, string text, bool always = false)
        {
            if (string.IsNullOrEmpty(text)) { return; }
            string line = $"[CWP {tag}] {text}";
            Store(line);
            if (!always && WorkBoard.Settings.Log == "off") { return; }
            // 2.22.2 (K1, §9.1): a board line is Board detail (shown while the area is open; <Board log="all"> opens it);
            // an "always" line is a key line.
            Print(line, Color.LightSteelBlue, always ? LogLevel.Key : LogLevel.Detail);
        }

        /// <summary><see cref="Note(string, string, bool)"/> for a line given as <c>$"…"</c>: its parts are kept for the console's language (2.24.0).</summary>
        public static void Note(string tag, LineText text, bool always = false) => Note(tag, text.Noted(), always);

        /// <summary>A line only printed with &lt;Board log="all"&gt; (shadow decisions, per-tick notes); always kept in the ring.</summary>
        public static void Verbose(string tag, string text)
        {
            if (string.IsNullOrEmpty(text)) { return; }
            string line = $"[CWP {tag}] {text}";
            Store(line);
            // 2.22.2 (K1, §9.1): with the levels on it is Board detail (printed while the area is open, which <Board log="all">
            // and cwp_log board detail do); with logtiers off it prints only with <Board log="all">, as on the base.
            if (Fixes.LogTiers.On || WorkBoard.Settings.Log == "all") { Print(line, Color.LightGray, LogLevel.Detail); }
        }

        /// <summary>A red line for a broken invariant or a strike (always printed, once per text per round).</summary>
        public static void Problem(string text)
        {
            if (string.IsNullOrEmpty(text) || !problems.Add(text)) { return; }
            string line = $"[CWP {Board}] {text}";
            Store(line);
            Raw(line, Color.Red, LogLevel.Problem);
        }

        /// <summary>A line that carries its own tag (the live check's summary), printed and kept.</summary>
        public static void Line(string line, bool bad = false)
        {
            if (string.IsNullOrEmpty(line)) { return; }
            Store(line);
            Raw(line, bad ? Color.Red : Color.LightGreen, bad ? LogLevel.Problem : LogLevel.Key);
        }

        /// <summary>
        /// A lease's change ("砲位（下右）：Brady 拿到｜…"), with the bot, the verb and why; an end, an expiry or a hand-over
        /// also carries its cause in words (2.21.1 4c, "｜原因：沒出發"), which cwp_board why shows with the bot's last event.
        /// </summary>
        public static void Lease(BoardLease lease, string verb, string why)
        {
            if (lease == null) { return; }
            string name = lease.Bot?.Name ?? "?";
            why ??= "";
            bool ending = verb == VerbExpired || verb == VerbEnded || verb == VerbHanded;
            string cause = ending && lease.EndCause != EndCause.Unknown ? $"｜原因：{EndCauses.Words(lease.EndCause)}" : "";
            string text = verb switch
            {
                VerbExpired => $"租約逾時：{name} 的 {lease.Label}（在做 {(why.Length > 0 ? why : "別的")}）→ 開放{cause}",
                VerbEnded => $"{lease.Label}：{name} 結束{(why.Length > 0 ? "：" + why : "")}{cause}",
                VerbHanded => $"{lease.Label}：{name} {why} → 交出{cause}",
                _ => $"{lease.Label}：{name} {verb}{(why.Length > 0 ? "｜" + why : "")}",
            };
            Note(Handover, text);
            Remember(lease.Bot, verb == VerbGranted ? $"拿到 {lease.Label}" : $"{lease.Label} {verb}", (why + cause).TrimStart('｜'));
        }

        /// <summary>The last <paramref name="count"/> lines, oldest first.</summary>
        public static IReadOnlyList<string> Recent(int count)
        {
            var lines = new List<string>(ring);
            if (count < lines.Count) { lines.RemoveRange(0, lines.Count - Math.Max(0, count)); }
            return lines;
        }

        /// <summary>Forgets the lines (round start).</summary>
        public static void Reset()
        {
            ring.Clear();
            printed.Clear();
            problems.Clear();
            ForgetPeople();
        }

        /// <summary>Keeps a line in the ring with the round's clock in front.</summary>
        private static void Store(string line)
        {
            double t = Math.Max(0.0, Timing.TotalTime - WorldState.RoundStart);
            ring.Enqueue($"{(int)(t / 60):00}:{(int)(t % 60):00} {line}");
            while (ring.Count > Keep) { ring.Dequeue(); }
        }

        /// <summary>Prints a line unless the same line was printed within <see cref="RepeatGap"/>.</summary>
        private static void Print(string line, Color color, LogLevel level)
        {
            double now = Timing.TotalTime;
            if (printed.TryGetValue(line, out double at) && now - at < RepeatGap) { return; }
            if (printed.Count > 512) { printed.Clear(); }
            printed[line] = now;
            Raw(line, color, level);
        }

        /// <summary>Writes to the console at its level and its tag's area (2.22.2 §9.1), catching what the console throws.</summary>
        private static void Raw(string line, Color color, LogLevel level)
        {
            try { Log.As(level, LogAreas.Of(line), line, color); }
            catch (Exception e) { ModLog.Error("Journal.Note", e); }
        }

        /// <summary>Vanilla's objectives in words ("原版 修理"), else the objective's identifier and option.</summary>
        private static string DescribeVanilla(AIObjective o) => o switch
        {
            null => "沒有工作",
            AIObjectiveIdle => "閒著",
            AIObjectiveRepairItems or AIObjectiveRepairItem => "原版 修理",
            AIObjectiveFixLeaks or AIObjectiveFixLeak => "原版 補洞",
            AIObjectiveRescueAll or AIObjectiveRescue => "原版 急救",
            AIObjectiveCombat => "原版 戰鬥",
            AIObjectiveExtinguishFires or AIObjectiveExtinguishFire => "原版 滅火",
            AIObjectiveCleanupItems or AIObjectiveCleanupItem => "原版 整理",
            AIObjectiveFindSafety => "原版 避難",
            AIObjectiveOperateItem operate => $"操作 {operate.Component?.Item?.Name ?? "裝置"}",
            AIObjectiveGoTo => "走過去",
            // 2.22.2 review (spec-13): a stamped CWP objective by its own name, not the crew-list label it carries (§2.7).
            _ => o.Option.IsEmpty ? Labels.Original(o).Value : $"{Labels.Original(o)}({o.Option})",
        };
    }
}
