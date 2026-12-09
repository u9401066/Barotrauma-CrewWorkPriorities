using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Errors that are caught so that the rest keeps working (2.21.1, 1b): counted per call site ("where") for the round;
    /// the first three of a site print the message and the top three stack lines ("[CWP 例外] where（第 n 次）：…"), then
    /// every 100th, so one broken site can't flood the console. Module failures (Modules.Fail) count in the same table.
    /// The round's total is the "exc=" of [CWP RESULT]; each site is one 【例外】 line of the audit.
    /// </summary>
    internal static class ModLog
    {
        /// <summary>Errors per call site this round.</summary>
        private static readonly Dictionary<string, int> sites = new Dictionary<string, int>();

        /// <summary>Errors caught this round.</summary>
        public static int Total { get; private set; }

        /// <summary>Errors caught since the plugin loaded (the live check compares it before and after each group).</summary>
        public static long Ever { get; private set; }

        /// <summary>Sites with an error this round.</summary>
        internal static int Sites => sites.Count;

        /// <summary>An exception caught at <paramref name="where"/>: counted, printed the first 3 times and every 100th.</summary>
        internal static void Error(string where, Exception e) => Report(where, e, null);

        /// <summary>
        /// Counts an exception at a site and prints it when due: <paramref name="headline"/> (null: "[CWP 例外] where") with the
        /// count, the message and the top three stack lines. Returns the site's count this round. Never throws.
        /// </summary>
        internal static int Report(string where, Exception e, string headline)
        {
            where = string.IsNullOrEmpty(where) ? "?" : where;
            int n = 0;
            try
            {
                sites.TryGetValue(where, out n);
                sites[where] = ++n;
                Total++;
                Ever++;
                if (n <= 3 || n % 100 == 0)
                {
                    DebugConsole.NewMessage($"{headline ?? $"[CWP 例外] {where}"}（第 {n} 次）：{e?.GetType().Name} {e?.Message}{Stack(e)}", n <= 3 ? Color.Orange : Color.Red);
                }
                if (n == 1) { Audit.Note(Audit.Category.Exception, where, where, $"{where}：{e?.GetType().Name} {e?.Message}"); }
            }
            catch
            {
                // Logging must never become the error.
            }
            return n;
        }

        /// <summary>The top three stack lines, each on its own indented line ("" without a trace).</summary>
        private static string Stack(Exception e)
        {
            string trace = e?.StackTrace;
            if (string.IsNullOrEmpty(trace)) { return ""; }
            var lines = trace.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(3);
            return "\n    " + string.Join("\n    ", lines);
        }

        /// <summary>The sites with the most errors this round, at most <paramref name="take"/>.</summary>
        internal static IEnumerable<(string Site, int Count)> Top(int take) =>
            sites.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Take(take).Select(p => (p.Key, p.Value));

        /// <summary>Round start (from the audit's reset): forgets the round's table; <see cref="Ever"/> keeps counting.</summary>
        internal static void ResetRound()
        {
            sites.Clear();
            Total = 0;
        }
    }
}
