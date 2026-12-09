// 2.21.1 (Q1): what the audit keeps for a round and the lines of the closing report it hands to Outcomes (App).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The audit's round records (anomaly keys, counts, samples, monitors, losses) and the report lines built from them.</summary>
    internal static partial class Audit
    {
        /// <summary>A measured series: its count, maximum and the first <see cref="Cap"/> values (for the median).</summary>
        private sealed class Series
        {
            /// <summary>Values kept for the median.</summary>
            public const int Cap = 4096;
            /// <summary>The kept values.</summary>
            public readonly List<double> Values = new List<double>();
            /// <summary>Samples taken.</summary>
            public long Count;
            /// <summary>The largest sample.</summary>
            public double Max = double.NegativeInfinity;

            /// <summary>Adds one sample.</summary>
            public void Add(double value)
            {
                Count++;
                if (value > Max) { Max = value; }
                if (Values.Count < Cap) { Values.Add(value); }
            }

            /// <summary>The median of the kept values (NaN: none).</summary>
            public double Median()
            {
                if (Values.Count == 0) { return double.NaN; }
                var sorted = Values.OrderBy(v => v).ToList();
                int mid = sorted.Count / 2;
                return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
            }
        }

        /// <summary>One lost crew member or patient: who, what acted, the state at the time and the owner's evidence.</summary>
        internal sealed class LostRecord
        {
            /// <summary>The character's name.</summary>
            public string Name = "";
            /// <summary>The mechanism that had the work (Treat, a lease's owner, Vanilla).</summary>
            public string Mechanism = "";
            /// <summary>Room, cause, suit, objective, leases, orders (Describe at the time of the record).</summary>
            public string Context = "";
            /// <summary>The owner's evidence (who was near, free, treating); "" when none came.</summary>
            public string Evidence = "";
            /// <summary>Died (false: lost some other way).</summary>
            public bool Dead;
        }

        /// <summary>Lines kept in the ring for cwp_status.</summary>
        private const int RecentCap = 64;
        /// <summary>Distinct anomaly lines kept per round at most (the rest are only counted, as an overflow).</summary>
        private const int NotedCap = 4096;
        /// <summary>A count is printed at most this often per counter with lines="all" (seconds).</summary>
        private const double CountGap = 10.0;

        /// <summary>The (category|key) pairs noted this round.</summary>
        private static readonly HashSet<string> noted = new HashSet<string>();
        /// <summary>Anomaly lines per category this round.</summary>
        private static readonly Dictionary<string, int> categories = new Dictionary<string, int>();
        /// <summary>The last anomaly lines.</summary>
        private static readonly Queue<string> recent = new Queue<string>();
        /// <summary>Round counters per (mechanism, counter).</summary>
        private static readonly Dictionary<(string Mech, string Name), long> counts = new Dictionary<(string, string), long>();
        /// <summary>When each counter was last printed (lines="all").</summary>
        private static readonly Dictionary<(string, string), double> countPrinted = new Dictionary<(string, string), double>();
        /// <summary>Round samples per (mechanism, series).</summary>
        private static readonly Dictionary<(string Mech, string Name), Series> samples = new Dictionary<(string, string), Series>();
        /// <summary>Cases each monitor looked at this round, and the inputs its source had.</summary>
        private static readonly Dictionary<(string Mech, string Name), (long Looked, long Inputs)> watched = new Dictionary<(string, string), (long, long)>();
        /// <summary>The round's losses by character id.</summary>
        private static readonly Dictionary<int, LostRecord> lost = new Dictionary<int, LostRecord>();
        /// <summary>The closing report's providers (kept across rounds).</summary>
        private static readonly List<(string Mech, Func<string> Line)> providers = new List<(string, Func<string>)>();
        /// <summary>The audit's own exceptions this round (swallowed: an audit never breaks a tick).</summary>
        private static int ownErrors;
        /// <summary>Anomaly lines dropped this round because <see cref="NotedCap"/> was reached.</summary>
        private static int overflow;
        /// <summary>The last one's message.</summary>
        private static string ownError = "";
        /// <summary>The audit's own time (a part: it runs inside the features that call it).</summary>
        private static Perf.Slot slot;

        /// <summary>
        /// A crew member's state in words for a loss or casualty line ("在 機艙｜原因 …｜潛水衣 有｜在做 …｜租約 …｜命令 …"):
        /// connected by Outcomes (App), which may read the leases; the default here knows only the room.
        /// </summary>
        public static Func<Character, string> Describe = c => $"在 {c?.CurrentHull?.DisplayName?.Value ?? "艙外"}";

        /// <summary>The audit's perf part.</summary>
        private static Perf.Slot Slot => slot ??= Perf.Part("稽核");

        /// <summary>Anomaly lines recorded this round (the "audit=" of [CWP RESULT]).</summary>
        internal static int Notes => noted.Count;

        /// <summary>Losses recorded this round (the "lost=" of [CWP RESULT]).</summary>
        internal static int LostCount => lost.Count;

        /// <summary>The round's losses.</summary>
        internal static IEnumerable<LostRecord> Losses => lost.Values;

        /// <summary>Anomaly lines of one category this round.</summary>
        internal static int Noted(string category) => categories.TryGetValue(category ?? "", out int n) ? n : 0;

        /// <summary>A character is already recorded as lost this round.</summary>
        internal static bool WasLost(Character who) => who != null && lost.ContainsKey(who.ID);

        /// <summary>Prints one line (never throws).</summary>
        private static void Print(string line, Color color)
        {
            try { DebugConsole.NewMessage(line, color); }
            catch (Exception e) { Failed(e); }
        }

        /// <summary>Keeps a line in the ring.</summary>
        private static void Keep(string line)
        {
            recent.Enqueue(line);
            while (recent.Count > RecentCap) { recent.Dequeue(); }
        }

        /// <summary>The audit's own exception: counted, never rethrown, never sent to ModLog (which notes into the audit).</summary>
        private static void Failed(Exception e)
        {
            ownErrors++;
            ownError = e?.Message ?? "";
        }

        /// <summary>lines="all": a counter as it changes, at most every <see cref="CountGap"/> s per counter.</summary>
        private static void PrintCount((string Mech, string Name) key, int n, long total)
        {
            double now = Timing.TotalTime;
            if (countPrinted.TryGetValue(key, out double last) && now - last < CountGap) { return; }
            countPrinted[key] = now;
            Print($"[CWP 稽核] 計數 {key.Mech}：{key.Name} {(n > 0 ? "+" : "")}{n}（本回合 {total}）", Color.LightGray);
        }

        /// <summary>Lost's body: the first record of a character prints its 【傷亡】 line; a later call only adds missing evidence.</summary>
        private static void Record(Character who, string mechanism, string evidence)
        {
            evidence ??= "";
            if (lost.TryGetValue(who.ID, out var known))
            {
                if (evidence.Length == 0 || known.Evidence.Length > 0) { return; }
                known.Evidence = evidence;
                Note(Category.Casualty, mechanism, $"證據:{who.ID}", $"{known.Name} 的證據：{evidence}");
                return;
            }
            string context;
            try { context = Describe?.Invoke(who) ?? ""; }
            catch (Exception e) { Failed(e); context = ""; }
            var r = new LostRecord { Name = who.Name ?? "?", Mechanism = mechanism ?? Mechanism.Vanilla, Context = context, Evidence = evidence, Dead = who.IsDead };
            lost[who.ID] = r;
            Note(Category.Casualty, r.Mechanism, $"失去:{who.ID}",
                $"{r.Name} {(r.Dead ? "死亡" : "失去")}：{(context.Length > 0 ? context : "沒有細節")}{(evidence.Length > 0 ? $"｜證據：{evidence}" : "")}");
        }

        /// <summary>The anomaly counts per category ("失手 1、傷亡 2"; "沒有異常").</summary>
        internal static string CategoryLine()
        {
            if (categories.Count == 0) { return "沒有異常"; }
            return string.Join("、", categories.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}")) +
                (overflow > 0 ? $"（超過 {NotedCap} 行，沒記的 {overflow} 行）" : "");
        }

        /// <summary>
        /// Every monitor's count ("時鐘監看 看了 3600 件"): one that had inputs and looked at none is flagged as probably reading
        /// the wrong data; one that had nothing to look at all round says so ("本回合沒有對象", a calm round).
        /// </summary>
        internal static string WatchLine()
        {
            if (watched.Count == 0) { return "沒有監看回報"; }
            var parts = watched.OrderBy(p => p.Key.Mech).ThenBy(p => p.Key.Name)
                .Select(p => p.Value.Looked > 0 ? $"{p.Key.Name} 看了 {p.Value.Looked} 件"
                    : p.Value.Inputs > 0 ? $"{p.Key.Name} 看了 0 件（輸入 {p.Value.Inputs} 件，資料可能接錯）"
                    : $"{p.Key.Name} 本回合沒有對象");
            return string.Join("、", parts);
        }

        /// <summary>
        /// Each report provider's line, prefixed with its mechanism ("名冊：…"); a provider that throws says so. A line that
        /// starts with its own console tag ("[CWP 心智] …") loses it: inside the round report it would read as a second line
        /// of that journal (and the digest would count it as one).
        /// </summary>
        internal static List<string> ProviderLines()
        {
            var lines = new List<string>();
            foreach (var (mech, line) in providers)
            {
                string text;
                try { text = line(); }
                catch (Exception e) { text = $"出錯（{e.GetType().Name}：{e.Message}）"; }
                if (string.IsNullOrEmpty(text)) { continue; }
                if (text.StartsWith("[CWP ") && text.IndexOf(']') is int close && close > 0) { text = text.Substring(close + 1).TrimStart(); }
                if (!string.IsNullOrEmpty(text)) { lines.Add(text.StartsWith(mech) ? text : $"{mech}：{text}"); }
            }
            return lines;
        }

        /// <summary>The counters and samples grouped by mechanism ("交班：到達÷預估 中位 1.40 最大 3.20（12 筆）、拒絕 3｜顧爐：…").</summary>
        internal static string TallyLine()
        {
            var byMech = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var p in counts.Where(p => p.Value != 0))
            {
                if (!byMech.TryGetValue(p.Key.Mech, out var list)) { byMech[p.Key.Mech] = list = new List<string>(); }
                list.Add($"{p.Key.Name} {p.Value}");
            }
            foreach (var p in samples)
            {
                if (!byMech.TryGetValue(p.Key.Mech, out var list)) { byMech[p.Key.Mech] = list = new List<string>(); }
                list.Add(string.Format(CultureInfo.InvariantCulture, "{0} 中位 {1:0.00} 最大 {2:0.00}（{3} 筆）", p.Key.Name, p.Value.Median(), p.Value.Max, p.Value.Count));
            }
            if (byMech.Count == 0) { return ""; }
            return string.Join("｜", byMech.Select(p => $"{p.Key}：{string.Join("、", p.Value)}"));
        }

        /// <summary>cwp_status: on or off, the lines setting, this round's anomalies, losses, exceptions and the last line.</summary>
        internal static string Summary()
        {
            if (!Settings.Enabled) { return "稽核：關（<Audit enabled=\"false\">）"; }
            var sb = new StringBuilder($"稽核：開（lines={Settings.Lines}）｜本回合 {noted.Count} 行：{CategoryLine()}｜失去 {lost.Count}｜例外 {ModLog.Total}");
            if (ownErrors > 0) { sb.Append($"｜稽核本身出錯 {ownErrors} 次：{ownError}"); }
            if (overflow > 0) { sb.Append($"｜超過 {NotedCap} 行，沒記的 {overflow} 行"); }
            if (recent.Count > 0) { sb.Append($"\n  最後一行：{recent.Last()}"); }
            return sb.ToString();
        }

        /// <summary>The audit's own exceptions this round (for the round report; 0 normally).</summary>
        internal static int OwnErrors => ownErrors;
    }
}
