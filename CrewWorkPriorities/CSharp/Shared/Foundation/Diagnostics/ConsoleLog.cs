// 2.27.0 (Q3, <RuntimeFixes quietf3>): everything the console of this computer gets, from the game and every mod, in
// ModConfigs/CrewWorkPriorities/logs/console_cl_<time>.log (a server: console_sv_), so that what F3 folds (QuietConsole) can be
// read. The game's own hook, no patch; it is called on any thread, so it only puts the line in a queue. What came before CWP was
// loaded is written first. Ref R15: DebugConsole.cs (NewMessage: the queue, then MessageHandler), NamedEvent.cs.
using Barotrauma;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The file of everything the console gets (2.27.0): a line's time, a letter for its kind and its text, repeats counted.</summary>
    internal static class ConsoleLog
    {
        /// <summary>A file is about this large, then the next one starts; this many of a side stay.</summary>
        internal const long FileSize = 4 * 1024 * 1024;
        internal const int Kept = 5;

#if CLIENT
        private const string Kind = "console_cl_";
#else
        private const string Kind = "console_sv_";
#endif

        /// <summary>Lines from any thread, not written yet (null: the file is off).</summary>
        private static ConcurrentQueue<ColoredText> queue;
        private static RollingFile file;

        /// <summary>The line written last, and how often and until when it came again since.</summary>
        private static string last;
        private static int again;
        private static string until;

        /// <summary>The folder with the Windows name in it, in both spellings.</summary>
        private static readonly string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        private static readonly string homeSlashes = home.Replace('\\', '/');

        private static Identifier HookId => "cwp.console".ToIdentifier();

        /// <summary>Lines go into the file: off, or given up after a failed write, false (then F3 holds nothing back either).</summary>
        internal static bool Running => queue != null;

        /// <summary>The name of the file ("" before it is written or with it off).</summary>
        internal static string Name => file?.Current is string path ? System.IO.Path.GetFileName(path) : "";

        /// <summary>Starts the file with what the console got before; nothing when it runs already.</summary>
        internal static void Start()
        {
            if (queue != null) { return; }
            var lines = new ConcurrentQueue<ColoredText>();
            queue = lines;
            file = new RollingFile(() => Kind, () => Kept, FileSize, Perf.Own("主控台檔寫入"), why =>
            {
                Stop();
                Log.Problem(LogArea.Report, $"[CWP 紀錄] 主控台檔寫不進去，這次不再寫：{why}");
            });
            DebugConsole.MessageHandler.RegisterOverwriteExisting(HookId, lines.Enqueue);
            // Mods load within one frame: the lines of those before CWP still wait to be shown. One that comes now can be in both.
            var waiting = DebugConsole.queuedMessages.ToArray();
            var both = new HashSet<string>(waiting.Select(m => m.Text), ReferenceEqualityComparer.Instance);
            file.Line("—— 之前 / before CWP ——");
            foreach (var m in Before()) { Write(m); }
            foreach (var m in waiting) { Write(m); }
            while (lines.TryDequeue(out var m)) { if (!both.Contains(m.Text)) { Write(m); } }
            End();
            file.Line("—— CWP ——");
        }

        /// <summary>What the console has shown so far: what the game keeps for its own file, or its list, whichever has more.</summary>
        internal static List<ColoredText> Before() =>
            new List<ColoredText>(DebugConsole.unsavedMessages.Count > DebugConsole.Messages.Count ? DebugConsole.unsavedMessages : DebugConsole.Messages);

        /// <summary>Every frame (the game's thread): the lines since the last one, and the file once a second.</summary>
        internal static void Tick()
        {
            if (queue == null) { return; }
            while (queue != null && queue.TryDequeue(out var m)) { Write(m); }
            file?.Tick();
        }

        /// <summary>Lets go of the game's hook (or an unloaded CWP would stay in memory) and writes the rest.</summary>
        internal static void Stop()
        {
            if (queue == null) { return; }
            DebugConsole.MessageHandler.Deregister(HookId);
            // A write that fails in here comes back into Stop: then there is no queue any more.
            while (queue != null && queue.TryDequeue(out var m)) { Write(m); }
            End();
            queue = null;
            file.Flush();
        }

        /// <summary>One line; the same one again is counted.</summary>
        private static void Write(ColoredText m)
        {
            // "12/24/2026 09:09:56", the game's own (invariant culture).
            string time = m.Time.Substring(m.Time.IndexOf(' ') + 1);
            if (m.Text == last) { again++; until = time; return; }
            End();
            last = m.Text;
            char letter = m.IsCommand ? 'C' : ConsoleFold.KindOf(m.Text, m.Color.R, m.Color.G, m.Color.B, m.IsError) switch
            {
                LineKind.Error => 'E', LineKind.Urgent => 'U', LineKind.Warning => 'W', _ => ' ',
            };
            file.Line($"{time} {letter} {Private(m.Text).Replace("\r", "").Replace("\n", "\n    ")}");
        }

        /// <summary>How often the last line came again, when it did.</summary>
        private static void End()
        {
            if (again > 0) { file.Line($"    ×{again} → {until}"); }
            again = 0;
            last = null;
        }

        /// <summary>Without the name of the Windows user in a path (a home that is the root of a drive, "/", names nobody).</summary>
        internal static string Private(string text) => home.Length < 4 ? text
            : text.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase).Replace(homeSlashes, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
    }
}
