// 2.27.0 (Q): the one writer of the log folder: a buffer, written at most once a second, the newest files of a kind kept. Two
// users: CWP's own lines (LogFile, 2.22.2) and everything the console gets (ConsoleLog). The game's thread only.
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>A log file of one kind in ModConfigs/CrewWorkPriorities/logs: buffered, dated, pruned, and split when it is large (2.27.0).</summary>
    internal sealed class RollingFile
    {
        /// <summary>The buffer is written out at least this often (milliseconds of wall clock).</summary>
        private const long FlushEvery = 1000;

        /// <summary>A buffer this large is written out at once.</summary>
        private const int FlushSize = 64 * 1024;

        /// <summary>The folder of the log files.</summary>
        internal static string Folder => HostFiles.Path("logs");

        /// <summary>What the names start with, asked when a file starts ("cwp_").</summary>
        private readonly Func<string> kind;
        /// <summary>How many files of the kind stay, the new one included.</summary>
        private readonly Func<int> kept;
        /// <summary>Past this many bytes the next file starts (0: never).</summary>
        private readonly long most;
        /// <summary>Told once why the file can't be written; it is given up for this session.</summary>
        private readonly Action<string> failed;
        /// <summary>2.22.2 review (runtime-4): the write's time, its own slot (the disk is not charged to whatever logged).</summary>
        private readonly Perf.Slot perf;
        /// <summary>Lines not written yet.</summary>
        private readonly StringBuilder buffer = new StringBuilder();
        /// <summary>When the buffer was last written (Environment.TickCount64).</summary>
        private long flushedAt;
        /// <summary>Bytes in the current file.</summary>
        private long size;
        /// <summary>When the first file was started, in its name and in those of its later parts ("_002"), and how many there were.</summary>
        private string stamp;
        private int parts;

        /// <summary>The current file (null before the first line).</summary>
        internal string Current { get; private set; }

        /// <summary>Writing failed once (a read-only disk, a path problem).</summary>
        internal bool Broken { get; private set; }

        internal RollingFile(Func<string> kind, Func<int> kept, long most, Perf.Slot perf, Action<string> failed)
        {
            this.kind = kind;
            this.kept = kept;
            this.most = most;
            this.perf = perf;
            this.failed = failed;
        }

        /// <summary>One line, without its end; a full buffer is written out.</summary>
        internal void Line(string text)
        {
            if (Broken) { return; }
            buffer.Append(text).Append('\n');
            if (buffer.Length >= FlushSize) { Flush(); }
        }

        /// <summary>Every frame: writes the buffer out when a second has passed since the last write.</summary>
        internal void Tick()
        {
            if (buffer.Length > 0 && Environment.TickCount64 - flushedAt >= FlushEvery) { Flush(); }
        }

        /// <summary>Writes the buffer to the file (starting one, and pruning old ones, when there is none or it is full).</summary>
        internal void Flush()
        {
            if (buffer.Length == 0 || Broken) { buffer.Clear(); return; }
            flushedAt = Environment.TickCount64;
            long started = Perf.Begin();
            string why = null;
            try
            {
                if (Current == null || (most > 0 && size >= most)) { Current = Start(); }
                string text = buffer.ToString();
                File.AppendAllText(Current, text, Encoding.UTF8);
                size += Encoding.UTF8.GetByteCount(text);
            }
            catch (Exception e)
            {
                Broken = true;
                why = e.Message;
            }
            finally { Perf.End(perf, started); }
            buffer.Clear();
            if (why != null) { failed(why); }
        }

        /// <summary>A new file; the newest of its kind stay, as many as are kept with this one.</summary>
        private string Start()
        {
            Directory.CreateDirectory(Folder);
            string name = kind();
            stamp ??= DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string file = Path.Combine(Folder, $"{name}{stamp}{(++parts > 1 ? $"_{parts:000}" : "")}.log");
            foreach (var old in Directory.GetFiles(Folder, name + "*.log").OrderByDescending(f => f, StringComparer.Ordinal).Skip(kept() - 1).ToList())
            {
                try { File.Delete(old); } catch (Exception) { /* in use by another server: kept */ }
            }
            size = 0;
            return file;
        }
    }
}
