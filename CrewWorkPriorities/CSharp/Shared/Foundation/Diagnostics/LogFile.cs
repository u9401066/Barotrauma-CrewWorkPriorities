// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §9.1): nothing is lost when the console shows less. Every CWP line of every level is
// written with a timestamp to ModConfigs/CrewWorkPriorities/logs/cwp_<yyyyMMdd_HHmmss>.log: buffered, flushed at most once a
// second (from the heartbeat; 2.22.2 review: also at round end and when the plugin is disposed, a reload or the server's
// shutdown), one file per server start, the last 10 kept. Switch <RuntimeFixes logfile>. 2.25.1: a multiplayer client writes
// client_<…>.log, the last 3: on the host's computer it runs beside the server and used up half of the server's ten files.
using Barotrauma;
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The CWP log file (2.22.2 §9.1): every line of every level, with time, level and area.</summary>
    internal static class LogFile
    {
        /// <summary>How many log files are kept (the oldest are deleted when a new one starts).</summary>
        private const int Kept = 10;
        private const int KeptClient = 3;

        /// <summary>The buffer is written out at least this often (milliseconds of wall clock).</summary>
        private const long FlushEvery = 1000;

        /// <summary>A buffer this large is written out at once.</summary>
        private const int FlushSize = 64 * 1024;

        /// <summary>Lines not written yet.</summary>
        private static readonly StringBuilder buffer = new StringBuilder();

        /// <summary>This is a multiplayer client (seen when a line was written: on the way out the connection is gone first).</summary>
        private static bool client;

        /// <summary>This server start's file (null until the first line).</summary>
        private static string path;

        /// <summary>Writing failed once (a read-only disk, a path problem): the file is given up for this session.</summary>
        private static bool broken;

        /// <summary>When the buffer was last written (Environment.TickCount64).</summary>
        private static long flushedAt;

        /// <summary>2.22.2 review (runtime-4): the write's time, its own slot (the disk is not charged to whatever logged).</summary>
        private static readonly Perf.Slot perf = Perf.Own("紀錄檔寫入");

        /// <summary>Lines written this session (cwp_log's listing).</summary>
        internal static long Lines { get; private set; }

        /// <summary>The folder of the log files.</summary>
        internal static string Folder => HostFiles.Path("logs");

        /// <summary>This session's file, or null before the first line or with the file off.</summary>
        internal static string CurrentPath => path;

        /// <summary>The file is on and working (a lazy Detail line is built for it even while its area is closed).</summary>
        internal static bool Wanted => !broken && Fixes.LogFile.On;

        /// <summary>One line into the buffer ("12:34:56.789 K 損管 …"); written out when a second has passed or the buffer is large.</summary>
        internal static void Write(LogLevel level, LogArea area, string text)
        {
            if (!Wanted) { return; }
            client |= !Config.IsAuthority;
            buffer.Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append(' ').Append(Letter(level)).Append(' ')
                .Append(LogAreas.NameOf(area)).Append(' ').Append(text.Replace("\r", "").Replace("\n", "\n    ")).Append('\n');
            Lines++;
            if (buffer.Length >= FlushSize) { Flush(); }
        }

        /// <summary>From the heartbeat: writes the buffer out when a second has passed since the last write.</summary>
        internal static void Tick()
        {
            if (buffer.Length == 0) { return; }
            if (Environment.TickCount64 - flushedAt < FlushEvery) { return; }
            Flush();
        }

        /// <summary>Writes the buffer to this session's file (creating it, and pruning old files, on the first write).</summary>
        internal static void Flush()
        {
            if (buffer.Length == 0 || broken) { buffer.Clear(); return; }
            flushedAt = Environment.TickCount64;
            long started = Perf.Begin();
            try
            {
                if (path == null) { path = Start(); }
                File.AppendAllText(path, buffer.ToString(), Encoding.UTF8);
            }
            catch (Exception e)
            {
                broken = true;
                // The console line goes through Log, which no longer writes here (broken), so it cannot loop.
                Log.Problem(LogArea.Report, $"[CWP 紀錄] 紀錄檔寫不進去，這次開伺服器不再寫：{e.Message}");
            }
            finally { Perf.End(perf, started); }
            buffer.Clear();
        }

        /// <summary>A new file for this server start; keeps the newest <see cref="Kept"/> files of its kind (this one included).</summary>
        private static string Start()
        {
            Directory.CreateDirectory(Folder);
            string kind = client ? "client_" : "cwp_";
            string file = Path.Combine(Folder, $"{kind}{DateTime.Now:yyyyMMdd_HHmmss}.log");
            var old = Directory.GetFiles(Folder, kind + "*.log").OrderByDescending(f => f, StringComparer.Ordinal).Skip((client ? KeptClient : Kept) - 1).ToList();
            foreach (var f in old)
            {
                try { File.Delete(f); } catch (Exception) { /* in use by another server: kept */ }
            }
            return file;
        }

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
