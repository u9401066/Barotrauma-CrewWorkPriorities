// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §9.1): the one console facade. C0 swept every former DebugConsole.NewMessage call into
// Log.Line; K1 activates the levels: Log.Line infers Problem (red/orange/yellow), Key (the key tags of LogAreas) or Detail;
// Detail prints only while its area is open (cwp_log, <Logging detail>, <Board log="all">); every line of every level goes to
// the log file (LogFile); identical lines within 30 s and more than 20 lines a second are counted, not printed. With
// <RuntimeFixes logtiers="false"> every line prints as on the base. Lint R22: DebugConsole.NewMessage only here.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The one way CWP writes to the console (2.22.2): <see cref="Problem"/>, <see cref="Key"/> and <see cref="Detail"/> say
    /// how important a line is, <see cref="Line"/> is the former DebugConsole.NewMessage (its level is inferred from the
    /// colour and the area tag), <see cref="Trace"/> prints only with cwp_trace. What is shown is decided in <see cref="Write"/>;
    /// the counters for the round line are in <see cref="LogConsole"/>.
    /// </summary>
    internal static partial class Log
    {
        /// <summary>How long an identical printed line is held back (counted as a repeat instead).</summary>
        private const double RepeatWindow = 30.0;

        /// <summary>At most this many CWP lines are printed per second; the rest are counted.</summary>
        private const int PerSecond = 20;

        /// <summary>The most texts remembered for the repeat rule before old ones are dropped.</summary>
        private const int Remembered = 2048;

        /// <summary>When each recently printed text was printed (pruned when it grows).</summary>
        private static readonly Dictionary<string, double> printed = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>What <see cref="News"/> said last, by its id (this session).</summary>
        private static readonly Dictionary<string, string> told = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The second the per-second budget counts in.</summary>
        private static double second = -1;

        /// <summary>Lines printed in <see cref="second"/>.</summary>
        private static int inSecond;

        /// <summary>Set while a line is being written, so a failing write can never recurse into itself.</summary>
        [ThreadStatic] private static bool writing;

        /// <summary>
        /// 2.22.2 review (foundation-7): a problem raised while a line was being written (the log file failing in the middle of
        /// a write): printed once the outer write is done instead of being lost.
        /// </summary>
        [ThreadStatic] private static string nested;
        [ThreadStatic] private static LogArea nestedArea;
        [ThreadStatic] private static Color? nestedColor;

        /// <summary>A line that is always shown: something went wrong (red, orange or yellow lines are Problem).</summary>
        public static void Problem(LogArea area, string text) => Write(area, LogLevel.Problem, text, Color.Red);

        /// <summary>A problem line in its own warm colour (orange for "will be handled", red for "is broken").</summary>
        public static void Problem(LogArea area, string text, Color color) => Write(area, LogLevel.Problem, text, color);

        /// <summary>A line at a level chosen by the caller (the journal's lines, whose level depends on their kind).</summary>
        public static void As(LogLevel level, LogArea area, string text, Color? color = null) => Write(area, level, text, color);

        /// <summary>A line shown by default: a decision or a summary the host reads (grants of Life/Ship work, round lines).</summary>
        public static void Key(LogArea area, string text, Color? color = null) => Write(area, LogLevel.Key, text, color);

        /// <summary>A line shown only while its area's detail is open (cwp_log); always written to the log file.</summary>
        public static void Detail(LogArea area, string text, Color? color = null) => Write(area, LogLevel.Detail, text, color);

        /// <summary>A detail line whose text is built only when it is printed or logged (no string work while the area is closed).</summary>
        public static void Detail(LogArea area, Func<string> text, Color? color = null)
        {
            if (text == null) { return; }
            if (Fixes.LogTiers.On && !LogConsole.Open(area) && !LogFile.Wanted) { LogConsole.CountSkipped(LogLevel.Detail); return; }
            string built;
            try { built = text(); }
            catch (Exception e) { ModLog.Error("Log.Detail", e); return; }
            Write(area, LogLevel.Detail, built, color);
        }

        /// <summary>
        /// 2.27.0: what is the same in most rounds (which medicine other mods bring): a key line the first time in a session and
        /// whenever it says something else, a detail line otherwise. <paramref name="what"/> is compared instead of the text (null:
        /// the text): "" is never worth a key line. Not held back by the 20 lines a second.
        /// </summary>
        public static void News(LogArea area, string id, string text, Color? color = null, string what = null)
        {
            what ??= text;
            bool same = what.Length == 0 || (told.TryGetValue(id, out string last) && last == what);
            told[id] = what;
            Write(area, same ? LogLevel.Detail : LogLevel.Key, text, color, metered: false);
        }

        /// <summary>
        /// The former DebugConsole.NewMessage (same text, same colour, same debugOnly): red, orange and yellow lines are
        /// Problem, lines with a key tag (<see cref="LogAreas.IsKeyTag"/>) are Key, the rest Detail of the tag's area.
        /// </summary>
        public static void Line(string text, Color? color = null, bool debugOnly = false)
        {
            // Vanilla never prints a debugOnly line (DebugConsole.NewMessage(string, Color?, bool); Ref R15:
            // Barotrauma/BarotraumaShared/SharedSource/DebugConsole.cs:3818 @ v1.15.40.0).
            if (debugOnly) { return; }
            Write(LogAreas.Of(text), Infer(text, color), text, color);
        }

        /// <summary>
        /// 2.22.6.1 (R1, selfcheck-15): a line of the round's closing report ([CWP 回合], [CWP RESULT]): like <see cref="Line"/>,
        /// but never held back by the 20 lines a second (the round's end prints the live check and the report in one second).
        /// </summary>
        public static void Report(string text, Color? color = null) => Write(LogAreas.Of(text), Infer(text, color), text, color, metered: false);

        /// <summary>The level a swept line gets: warm colours are problems, key tags are key lines, the rest is detail.</summary>
        internal static LogLevel Infer(string text, Color? color)
        {
            if (color.HasValue && Warm(color.Value)) { return LogLevel.Problem; }
            return LogAreas.IsKeyTag(text) ? LogLevel.Key : LogLevel.Detail;
        }

        /// <summary>Red, orange-red, orange, yellow or gold: the colours CWP has always used for "something is wrong".</summary>
        private static bool Warm(Color c) =>
            c == Color.Red || c == Color.OrangeRed || c == Color.Orange || c == Color.DarkOrange || c == Color.Yellow || c == Color.Gold;

        /// <summary>
        /// Logs the line to the file (every level) and prints it when its level and area say so and the budget allows:
        /// no identical line in the last 30 s, at most 20 lines this second (not for <paramref name="metered"/> false: the
        /// round's report). logtiers off: every line prints, as on the base.
        /// </summary>
        private static void Write(LogArea area, LogLevel level, string text, Color? color, bool metered = true)
        {
            if (string.IsNullOrEmpty(text)) { return; }
            if (writing)
            {
                if (level == LogLevel.Problem && nested == null) { nested = text; nestedArea = area; nestedColor = color; }
                return;
            }
            writing = true;
            try
            {
                // 2.24.0: the repeats below are told by the text as written, whatever language it is shown in. 2.25.0: it is put
                // into that language once, and only when it goes to the file or the console.
                string said = null;
                string Said() => said ??= InConsoleLanguage(level, text);
                if (LogFile.Wanted) { LogFile.Write(level, area, Said()); }
                if (!Fixes.LogTiers.On) { Print(Said(), color); LogConsole.CountPrinted(level); return; }
                if (!Shown(area, level)) { LogConsole.CountSkipped(level); return; }
                double now = GameClock.Real;
                if (Repeated(text, now)) { LogConsole.CountRepeat(); return; }
                // 2.22.2 review (foundation-6): a problem always prints; it still uses up the second's budget.
                if (metered && Over(now) && level != LogLevel.Problem) { LogConsole.CountOver(); return; }
                Print(Said(), color);
                LogConsole.CountPrinted(level);
            }
            catch (Exception)
            {
                // Logging must never become the error: fall back to the base's print.
                try { DebugConsole.NewMessage(text, color); } catch (Exception) { }
            }
            finally
            {
                writing = false;
                if (nested != null)
                {
                    string late = nested;
                    nested = null;
                    Write(nestedArea, LogLevel.Problem, late, nestedColor);
                }
            }
        }

        /// <summary>Problem always; Key unless its area is set off; Detail while its area is open; Trace while cwp_trace is on.</summary>
        private static bool Shown(LogArea area, LogLevel level) => level switch
        {
            LogLevel.Problem => true,
            LogLevel.Key => LogConsole.KeyShown(area),
            LogLevel.Detail => LogConsole.Open(area),
            _ => Config.Trace,
        };

        /// <summary>The same text was printed within the last 30 s (then it is counted, not printed again).</summary>
        private static bool Repeated(string text, double now)
        {
            if (printed.TryGetValue(text, out double at) && now >= at && now - at < RepeatWindow) { return true; }
            if (printed.Count > Remembered) { Prune(now); }
            printed[text] = now;
            return false;
        }

        /// <summary>Forgets texts older than the repeat window (and everything after a clock reset or a flood).</summary>
        private static void Prune(double now)
        {
            var old = new List<string>();
            foreach (var pair in printed)
            {
                if (now - pair.Value >= RepeatWindow || now < pair.Value) { old.Add(pair.Key); }
            }
            foreach (var key in old) { printed.Remove(key); }
            if (printed.Count > Remembered) { printed.Clear(); }
        }

        /// <summary>This second already printed 20 lines.</summary>
        private static bool Over(double now)
        {
            double s = Math.Floor(now);
            if (s != second) { second = s; inSecond = 0; }
            if (inSecond >= PerSecond) { return true; }
            inSecond++;
            return false;
        }

        /// <summary>The console itself (the only DebugConsole.NewMessage in CWP, lint R22).</summary>
        private static void Print(string text, Color? color) => DebugConsole.NewMessage(text, color);

        /// <summary>Round start: the repeat memory and the per-second budget start over (a new round's first lines print).</summary>
        internal static void ResetRound()
        {
            printed.Clear();
            second = -1;
            inSecond = 0;
        }
    }

    /// <summary>How important a console line is (2.22.2 §9.1).</summary>
    internal enum LogLevel
    {
        /// <summary>Something is wrong: always printed.</summary>
        Problem,
        /// <summary>A decision or summary the host reads: printed by default.</summary>
        Key,
        /// <summary>The reasoning behind it: printed only while its area's detail is open; always logged to the file.</summary>
        Detail,
        /// <summary>Only with cwp_trace.</summary>
        Trace,
    }
}
