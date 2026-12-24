// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §9.1): nothing is lost when the console shows less. Every CWP line of every level is
// written with a timestamp to ModConfigs/CrewWorkPriorities/logs/cwp_<yyyyMMdd_HHmmss>.log: buffered, flushed at most once a
// second (every frame looks; 2.22.2 review: also at round end and when the plugin is disposed, a reload or the server's
// shutdown), one file per server start, the last 10 kept. Switch <RuntimeFixes logfile>. 2.25.1: a multiplayer client writes
// client_<…>.log, the last 3: on the host's computer it runs beside the server and used up half of the server's ten files.
// 2.27.0: the buffer, the write and the pruning are RollingFile's.
using System;

namespace CrewWorkPriorities
{
    /// <summary>The CWP log file (2.22.2 §9.1): every line of every level, with time, level and area.</summary>
    internal static class LogFile
    {
        /// <summary>How many log files are kept (the oldest are deleted when a new one starts).</summary>
        private const int Kept = 10;
        private const int KeptClient = 3;

        /// <summary>This is a multiplayer client (seen when a line was written: on the way out the connection is gone first).</summary>
        private static bool client;

        /// <summary>This server start's file.</summary>
        private static readonly RollingFile file = new RollingFile(() => client ? "client_" : "cwp_", () => client ? KeptClient : Kept, 0, Perf.Own("紀錄檔寫入"),
            // The console line goes through Log, which no longer writes here (broken), so it cannot loop.
            why => Log.Problem(LogArea.Report, $"[CWP 紀錄] 紀錄檔寫不進去，這次開伺服器不再寫：{why}"));

        /// <summary>Lines written this session (cwp_log's listing).</summary>
        internal static long Lines { get; private set; }

        /// <summary>The folder of the log files.</summary>
        internal static string Folder => RollingFile.Folder;

        /// <summary>This session's file, or null before the first line or with the file off.</summary>
        internal static string CurrentPath => file.Current;

        /// <summary>The file is on and working (a lazy Detail line is built for it even while its area is closed).</summary>
        internal static bool Wanted => !file.Broken && Fixes.LogFile.On;

        /// <summary>One line into the buffer ("12:34:56.789 K 損管 …"); written out when a second has passed or the buffer is large.</summary>
        internal static void Write(LogLevel level, LogArea area, string text)
        {
            if (!Wanted) { return; }
            client |= !Config.IsAuthority;
            Lines++;
            file.Line($"{DateTime.Now:HH:mm:ss.fff} {Letter(level)} {LogAreas.NameOf(area)} {text.Replace("\r", "").Replace("\n", "\n    ")}");
        }

        /// <summary>Every frame: writes the buffer out when a second has passed since the last write.</summary>
        internal static void Tick() => file.Tick();

        /// <summary>Writes the buffer to this session's file (creating it, and pruning old files, on the first write).</summary>
        internal static void Flush() => file.Flush();

        /// <summary>The level as one letter: P problem, K key, D detail, T trace.</summary>
        private static char Letter(LogLevel level) => level switch
        {
            LogLevel.Problem => 'P',
            LogLevel.Key => 'K',
            LogLevel.Detail => 'D',
            _ => 'T',
        };
    }
}
