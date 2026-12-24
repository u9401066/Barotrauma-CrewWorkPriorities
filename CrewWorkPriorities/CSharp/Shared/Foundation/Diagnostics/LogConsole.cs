// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §9.1): which areas print what (cwp_log <area|all> key|detail|off, the <Logging detail>
// setting, <Board log="all"> = Board detail) and the round's console counters for the line
// "[CWP 回合] 主控台：印出 N 行（重點 a、細節 b、問題 c）｜省略 M 行（細節 x、重複 y、超量 z）｜每分鐘最多 P 行".
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The console's cwp_log (2.22.2 §9.1): which areas print their detail lines, and the round's console counters.</summary>
    internal static class LogConsole
    {
        /// <summary>What an area prints: Problem only (Off), Problem and Key (Key, the default), or everything (Detail).</summary>
        internal enum Shows { Off, Key, Detail }

        /// <summary>Areas opened by &lt;Logging detail&gt; (settings.xml or priorities.xml).</summary>
        private static readonly HashSet<LogArea> fromSettings = new HashSet<LogArea>();

        /// <summary>cwp_log's choices this session; they win over the setting until the next reload of the settings.</summary>
        private static readonly Dictionary<LogArea, Shows> typed = new Dictionary<LogArea, Shows>();

        /// <summary>&lt;Board log="all"&gt; is set (kept current by the heartbeat): the Board area prints its detail.</summary>
        internal static bool BoardAll;

        /// <summary>
        /// 2.27.0: cwp_log f3 [detail|key] on a player's own computer (QuietConsole): every line in F3 again, or the fold. Null where nobody
        /// has an F3 to fold (a server).
        /// </summary>
        internal static Func<string, string> F3;

        /// <summary>The round's counters (printed per level; held back as closed detail, repeats, over the per-second budget).</summary>
        private static int key, detail, problem, closed, repeats, over;

        /// <summary>The minute the per-minute count is in, its count and the round's highest.</summary>
        private static long minute = -1;
        private static int inMinute, peakMinute;

        /// <summary>The &lt;Logging&gt; element: detail="board,damage" opens those areas' detail lines (English or Chinese names).</summary>
        internal static readonly SettingsSection Section = new SettingsSection("Logging", Load);

        private static void Load(SectionReader r)
        {
            fromSettings.Clear();
            typed.Clear();
            foreach (var word in (r.Text("detail") ?? "").Split(new[] { ',', ' ', '，', '、' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (word.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var n in LogAreas.Names) { fromSettings.Add(n.Area); }
                }
                else if (LogAreas.TryParse(word, out var area)) { fromSettings.Add(area); }
                else { r.Warn($"<Logging detail> 不認得的區域「{word}」（可用：{string.Join("、", LogAreas.Names.Select(n => n.English))}、all）"); }
            }
        }

        /// <summary>What <paramref name="area"/> prints now.</summary>
        internal static Shows Of(LogArea area)
        {
            if (typed.TryGetValue(area, out var s)) { return s; }
            if (fromSettings.Contains(area) || (area == LogArea.Board && BoardAll)) { return Shows.Detail; }
            return Shows.Key;
        }

        /// <summary>The area prints its detail lines.</summary>
        internal static bool Open(LogArea area) => Of(area) == Shows.Detail;

        /// <summary>Key lines of the area print (every area but one set to off).</summary>
        internal static bool KeyShown(LogArea area) => Of(area) != Shows.Off;

        /// <summary>A line reached the console.</summary>
        internal static void CountPrinted(LogLevel level)
        {
            if (level == LogLevel.Problem) { problem++; }
            else if (level == LogLevel.Detail) { detail++; }
            else { key++; }
            long m = (long)Math.Floor(GameClock.Real / 60.0);
            if (m != minute) { minute = m; inMinute = 0; }
            inMinute++;
            if (inMinute > peakMinute) { peakMinute = inMinute; }
        }

        /// <summary>A line held back because its area is closed for its level.</summary>
        internal static void CountSkipped(LogLevel level) => closed++;

        /// <summary>A line held back because the same text printed within 30 s.</summary>
        internal static void CountRepeat() => repeats++;

        /// <summary>A line held back because 20 lines already printed this second.</summary>
        internal static void CountOver() => over++;

        /// <summary>The round's highest count of printed lines in one minute (RESULT log_peak).</summary>
        internal static int PeakPerMinute => peakMinute;

        /// <summary>For the self-check: lines printed (all levels) and lines left out by a closed area, this round.</summary>
        internal static (int Printed, int Closed) Totals => (key + detail + problem, closed);

        /// <summary>Round start: the counters start over (and the repeat memory, so the round's first lines print).</summary>
        internal static void ResetRound()
        {
            key = detail = problem = closed = repeats = over = 0;
            minute = -1;
            inMinute = peakMinute = 0;
            Log.ResetRound();
        }

        /// <summary>
        /// The round line "[CWP 回合] 主控台：印出 N 行（重點 a、細節 b、問題 c）｜省略 M 行（細節 x、重複 y、超量 z）｜每分鐘最多 P 行";
        /// null with logtiers off (the base printed everything and counted nothing).
        /// </summary>
        internal static string RoundLine()
        {
            if (!Fixes.LogTiers.On) { return null; }
            int shown = key + detail + problem, held = closed + repeats + over;
            return $"[CWP 回合] 主控台：印出 {shown} 行（重點 {key}、細節 {detail}、問題 {problem}）｜省略 {held} 行（細節 {closed}、重複 {repeats}、超量 {over}）｜每分鐘最多 {peakMinute} 行";
        }

        /// <summary>cwp_log: no words lists the areas; "&lt;area|all&gt; key|detail|off" sets one or all for this session; f3: <see cref="F3"/>.</summary>
        internal static string Command(string arg)
        {
            var words = (arg ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) { return Listing(); }
            if (words[0].Equals("f3", StringComparison.OrdinalIgnoreCase))
            {
                return F3?.Invoke(words.Length > 1 ? words[1] : "detail") ?? "[CWP] cwp_log f3 是給玩家自己遊戲的 F3 用的，伺服器沒有 F3 可以收";
            }
            if (words.Length < 2 || !TryShows(words[1], out var shows)) { return "[CWP] 用法：cwp_log <區域|all> key|detail|off（區域：" + string.Join("、", LogAreas.Names.Select(n => $"{n.English}/{n.Chinese}")) + "）"; }
            if (words[0].Equals("all", StringComparison.OrdinalIgnoreCase) || words[0] == "全部")
            {
                foreach (var n in LogAreas.Names) { typed[n.Area] = shows; }
            }
            else if (LogAreas.TryParse(words[0], out var area)) { typed[area] = shows; }
            else { return $"[CWP] cwp_log：不認得的區域「{words[0]}」"; }
            return Listing();
        }

        private static bool TryShows(string word, out Shows shows)
        {
            switch (word.ToLowerInvariant())
            {
                case "key": shows = Shows.Key; return true;
                case "detail": shows = Shows.Detail; return true;
                case "off": shows = Shows.Off; return true;
                default: shows = Shows.Key; return false;
            }
        }

        /// <summary>Every area and what it prints, the log file and whether the levels are on.</summary>
        private static string Listing()
        {
            string Word(Shows s) => s == Shows.Detail ? "全部" : s == Shows.Key ? "重點" : "只印問題";
            var areas = string.Join("、", LogAreas.Names.Select(n => $"{n.Chinese}（{n.English}）{Word(Of(n.Area))}"));
            string file = Fixes.LogFile.On ? (LogFile.CurrentPath ?? LogFile.Folder) + $"（已寫 {LogFile.Lines} 行）" : "關（<RuntimeFixes logfile>）";
            string tiers = Fixes.LogTiers.On ? "" : "｜分級關閉（<RuntimeFixes logtiers>）：每一行都印，和 2.22.1 一樣";
            return $"[CWP] 主控台：{areas}｜紀錄檔：{file}{tiers}";
        }
    }
}
