// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §9.1). Owner after fan-out: K1 (levels, the log file, the budget, cwp_log).
// C0 is the facade and the sweep only: every former DebugConsole.NewMessage call is Log.Line with the same text and colour,
// and every level prints, so a C0 round prints exactly what the base printed. Lint R22: DebugConsole.NewMessage only here.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The one way CWP writes to the console (2.22.2): <see cref="Problem"/>, <see cref="Key"/> and <see cref="Detail"/> say
    /// how important a line is, <see cref="Line"/> is the former DebugConsole.NewMessage (its level is inferred from the
    /// colour and the area tag once K1 activates the levels), <see cref="Trace"/> prints only with cwp_trace. In C0 every
    /// level prints unchanged.
    /// </summary>
    internal static class Log
    {
        /// <summary>A line that is always shown: something went wrong (red, orange or yellow lines are Problem).</summary>
        public static void Problem(LogArea area, string text) => Write(area, LogLevel.Problem, text, Color.Red);

        /// <summary>A line shown by default: a decision or a summary the host reads (grants of Life/Ship work, round lines).</summary>
        public static void Key(LogArea area, string text, Color? color = null) => Write(area, LogLevel.Key, text, color);

        /// <summary>A line shown only while its area's detail is open (cwp_log); always written to the log file (K1).</summary>
        public static void Detail(LogArea area, string text, Color? color = null) => Write(area, LogLevel.Detail, text, color);

        /// <summary>A detail line whose text is built only when it is printed or logged (no string work while the area is closed).</summary>
        public static void Detail(LogArea area, Func<string> text, Color? color = null)
        {
            if (text == null) { return; }
            string built;
            try { built = text(); }
            catch (Exception e) { ModLog.Error("Log.Detail", e); return; }
            Write(area, LogLevel.Detail, built, color);
        }

        /// <summary>
        /// The former DebugConsole.NewMessage (same text, same colour, same debugOnly): the C0 sweep's target. K1 infers its
        /// level from the colour and the [CWP tag]; in C0 it prints exactly as the base did.
        /// </summary>
        public static void Line(string text, Color? color = null, bool debugOnly = false) => DebugConsole.NewMessage(text, color, debugOnly);

        /// <summary>A trace line ([CWP 追蹤]): printed only while cwp_trace is on (K1); in C0 the callers still decide, so it prints.</summary>
        public static void Trace(string text, Color? color = null) => Write(LogArea.Other, LogLevel.Trace, text, color);

        /// <summary>Every level reaches the console in C0 (K1 adds the area filter, the budget and the log file here).</summary>
        private static void Write(LogArea area, LogLevel level, string text, Color? color)
        {
            if (string.IsNullOrEmpty(text)) { return; }
            DebugConsole.NewMessage(text, color);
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
