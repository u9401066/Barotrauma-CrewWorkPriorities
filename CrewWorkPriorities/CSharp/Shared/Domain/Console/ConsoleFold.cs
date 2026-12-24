using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace CrewWorkPriorities
{
    /// <summary>What a console line is, by its colour and its words (never by a list of texts).</summary>
    internal enum LineKind { Info, Warning, Urgent, Error }

    /// <summary>Which of the game's console lines F3 shows (pure): the first of its kind; the rest is counted, by whose it is.</summary>
    internal sealed class ConsoleFold
    {
        /// <summary>An error or an orange line that comes again is shown again after this many seconds, with its count.</summary>
        internal const double Again = 60;
        /// <summary>The most lines remembered; then all are forgotten, and each is shown once more.</summary>
        private const int Most = 4096;
        /// <summary>The most new warnings kept for the file while F3 stays closed; what comes after them is new again next session.</summary>
        private const int MostFresh = 1000;

        private static readonly Regex Trouble = new Regex(@"error|exception|\bfail|warning|could ?n.t|could not|cannot|can.t\b|unable|unavailable|not found|missing|invalid", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Head = new Regex(@"^(?:(?:\[(?:CL|SV|Lua)\]|-)\s*)*(?:\[(?=[^\]\r\n]*\p{L})(?<who>[^\]\r\n]{1,60})\])?", RegexOptions.CultureInvariant);

        private static readonly Regex Ours = new Regex(@"^(?:\[(?:CL|SV|Lua)\]\s*)*\[CWP", RegexOptions.CultureInvariant);

        private readonly Dictionary<string, (double At, int Held)> seen = new Dictionary<string, (double, int)>(StringComparer.Ordinal);

        /// <summary>Held lines by package ("" the game's own, "LuaCs" a print without a name).</summary>
        internal readonly Dictionary<string, int> Held = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>All held lines, and those of them that were a warning's or an error's repeats.</summary>
        internal int Total, Repeats;

        /// <summary>The warnings this computer has shown before, in any session (logs/console_seen.txt), and the new ones, added there once F3 is open.</summary>
        private readonly HashSet<string> earlier;
        internal readonly List<string> Fresh = new List<string>();

        internal ConsoleFold(IEnumerable<string> shownBefore = null) => earlier = new HashSet<string>(shownBefore ?? Array.Empty<string>(), StringComparer.Ordinal);

        internal static LineKind KindOf(string text, byte r, byte g, byte b, bool error)
        {
            if (error || (r >= 128 && g < r / 2 && b < r * 3 / 5)) { return LineKind.Error; }
            if (r >= 200 && b < r / 2 && g >= r / 2) { return g < r * 4 / 5 ? LineKind.Urgent : LineKind.Warning; }
            int end = text.IndexOf('\n');
            return Trouble.IsMatch(end < 0 ? text : text.Substring(0, end)) ? LineKind.Warning : LineKind.Info;
        }

        /// <summary>Whose line it is: the package in its first brackets (a name has a letter: "[12:34:56]" is none); "LuaCs"; "" for the game itself.</summary>
        internal static string Who(string text)
        {
            var head = Head.Match(Plain(text));
            return head.Groups["who"].Success ? head.Groups["who"].Value : head.Length > 0 ? "LuaCs" : "";
        }

        /// <summary>A line of CWP's own, straight or by way of the server or Lua: always shown.</summary>
        internal static bool IsOurs(string text) => Ours.IsMatch(text);

        /// <summary>The line is held back. <paramref name="before"/>: how many like it were, since it was last shown.</summary>
        internal bool Hold(string text, LineKind kind, double now, out int before)
        {
            string who = Who(text), key = kind == LineKind.Error ? text : Shape(text, words: kind == LineKind.Info);
            bool known = seen.TryGetValue(key, out var last);
            bool hold = kind switch
            {
                LineKind.Info => known || who.Length > 0,
                LineKind.Warning => known || earlier.Contains(OneRow(key)),
                _ => known && now >= last.At && now - last.At < Again,
            };
            before = last.Held;
            if (!known && seen.Count >= Most) { seen.Clear(); }
            seen[key] = hold ? (known ? last.At : now, last.Held + 1) : (now, 0);
            if (!hold)
            {
                if (kind == LineKind.Warning && Fresh.Count < MostFresh && earlier.Add(OneRow(key))) { Fresh.Add(OneRow(key)); }
                return false;
            }
            Held[who] = Held.TryGetValue(who, out int n) ? n + 1 : 1;
            Total++;
            if (kind != LineKind.Info) { Repeats++; }
            return true;
        }

        /// <summary>Numbers as "#"; with <paramref name="words"/> also what stands in quotes or round brackets as "~".</summary>
        private static string Shape(string text, bool words)
        {
            var s = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsDigit(c))
                {
                    if (s.Length == 0 || s[s.Length - 1] != '#') { s.Append('#'); }
                    continue;
                }
                char close = !words ? '\0' : c == '"' ? '"' : c == '\'' ? '\'' : c == '(' ? ')' : '\0';
                int end = close == '\0' ? -1 : text.IndexOf(close, i + 1);
                if (end < 0) { s.Append(c); continue; }
                s.Append('~');
                i = end;
            }
            return s.ToString();
        }

        /// <summary>A warning as one row of the file: its first 300 characters.</summary>
        private static string OneRow(string key) => (key.Length > 300 ? key.Substring(0, 300) : key).Replace('\r', ' ').Replace('\n', ' ');

        /// <summary>Without the game's colour marks ("‖color:…‖").</summary>
        private static string Plain(string text)
        {
            if (text.IndexOf('‖') < 0) { return text; }
            var s = new StringBuilder(text.Length);
            bool mark = false;
            foreach (char c in text)
            {
                if (c == '‖') { mark = !mark; }
                else if (!mark) { s.Append(c); }
            }
            return s.ToString();
        }
    }
}
