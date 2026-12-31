// 2.26.0 (H1): what each feature cost, in the log. Until 2.25.2 no log said it: cwp_perf showed it to whoever typed it in the round.
// One block every 600 s of the round and one at its end, into the log file (the console only with "cwp_log report detail"). The
// figures count from the end of the warm-up, so a log that is cut off still has the last block, and two blocks can be subtracted.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The performance table ([CWP 量測]), cwp_perf's rows, and the RESULT fields made from the same figures.</summary>
    internal static partial class Perf
    {
        /// <summary>Seconds between two tables.</summary>
        private const double TableEvery = 600.0;
        /// <summary>A row of its own from this many ms a second, or a longest call of this many ms; the rest is one row.</summary>
        private const double RowShare = 0.05, RowLongest = 4.0;
        /// <summary>The features named for the round's first seconds.</summary>
        private const int StartNamed = 3;
        /// <summary>Bytes in a KB and a MB.</summary>
        private const double KiloByte = 1024.0, MegaByte = 1024.0 * 1024.0;

        /// <summary>Game seconds of the next table.</summary>
        private static double nextTable;

        /// <summary>
        /// 2.26.0 (H3): the methods compiled ahead of the round so far, and all of them (null: nothing compiles them ahead). Set by the
        /// plugin when it starts the <see cref="WarmUp"/>.
        /// </summary>
        internal static Func<(int Done, int All)?> Compiled = () => null;

        /// <summary>The percent of them that was compiled when the round began (-1: nothing compiles them ahead).</summary>
        private static int compiledAtStart = -1;

        /// <summary>Round start: how far the compiling had come.</summary>
        private static void NoteCompiled() => compiledAtStart = Compiled() is (int done, int all) ? (all > 0 ? (int)(100L * done / all) : 0) : -1;

        /// <summary>The columns of <see cref="Row"/>.</summary>
        private const string Columns = "功能｜毫秒/秒｜次數｜平均微秒｜最長毫秒（第幾秒；哪一段；編譯；回收）｜超過 8 毫秒｜KB/秒｜回收 毫秒/秒";

        /// <summary>Writes the table (a detail line; nothing before the warm-up ended).</summary>
        internal static void SayTable()
        {
            if (warm) { Log.Detail(LogArea.Report, Table); }
        }

        /// <summary>The features: every slot but the parts and the diagnostic runs (what <see cref="Share"/> adds up).</summary>
        private static IEnumerable<Slot> Features => slots.Values.Where(s => !s.Detail && !s.Diagnostic);

        /// <summary>What the features cost since the warm-up.</summary>
        private static Cost Spent()
        {
            Cost sum = default;
            foreach (var slot in Features) { sum.Add(slot.Spent); }
            return sum;
        }

        /// <summary>What the features cost in the round's first seconds.</summary>
        private static Cost SpentAtStart()
        {
            Cost sum = default;
            foreach (var slot in Features) { sum.Add(slot.StartCost); }
            return sum;
        }

        /// <summary>ms a second of the sampled patches (Perf.Sample.cs). Not in the features' sum: they also run inside features.</summary>
        private static double Patches(double seconds) => slots.Values.Where(s => s.Sampled).Sum(s => s.Ticks) * msPerTick / seconds;

        /// <summary>The diagnostic runs, each by its name, ms a second: "自檢 0.00、工作追蹤 0.51、事件紀錄 0.72".</summary>
        private static string DiagnosticWords(double now)
        {
            double seconds = Math.Max(now - since, 1.0);
            double check = slots.Values.Where(s => s.Diagnostic && s != Trace && s != IncidentLog).Sum(s => s.Ticks);
            return $"自檢 {check * msPerTick / seconds:0.00}、工作追蹤 {Trace.Ticks * msPerTick / seconds:0.00}、事件紀錄 {IncidentLog.Ticks * msPerTick / seconds:0.00}";
        }

        /// <summary>The whole table.</summary>
        private static string Table()
        {
            double now = GameClock.Now, seconds = Math.Max(now - since, 1.0);
            var spent = Spent();
            var round = FrameMark.Round;
            var sb = new StringBuilder("[CWP 量測] ");
            sb.Append($"第 {since - roundAt:0} 到 {now - roundAt:0} 秒｜功能 {Share(now) * 10.0:0.00} 毫秒/秒｜{DiagnosticWords(now)}｜抽樣的補丁 {Patches(seconds):0.00}（不在功能內）");
            sb.Append($"｜配置 {spent.Bytes / MegaByte / seconds:0.00} MB/秒、回收停頓 {spent.PauseMs / seconds:0.00} 毫秒/秒｜編譯 {spent.JitMs:0} 毫秒");
            sb.Append(Compiled() is (int done, int all) ? $"｜預先編譯 {done}/{all}（開局時 {compiledAtStart}%）" : "｜預先編譯 沒有開");
            sb.Append($"｜patchclock={(PatchClock.On ? 1 : 0)} record={(Fixes.Record.On ? 1 : 0)}");
            sb.Append($"\n畫格：超過 8 毫秒 {round.Over8}、超過 16.7 毫秒 {round.Over16}、超過 250 毫秒 {round.Lost}{Slowest(round)}");
            AddStart(sb);
            sb.Append('\n').Append(Columns);
            int left = 0;
            long leftTicks = 0;
            foreach (var slot in slots.Values.Where(s => s.Calls > 0).OrderByDescending(s => s.Ticks))
            {
                if (slot.Ticks * msPerTick / seconds >= RowShare || slot.MaxTicks * msPerTick >= RowLongest) { sb.Append('\n').Append(Row(slot, seconds)); continue; }
                left++;
                // The parts are in their features, the diagnostic runs in the head: the rows of the features add up to 功能.
                if (!slot.Detail && !slot.Diagnostic) { leftTicks += slot.Ticks; }
            }
            if (left > 0) { sb.Append($"\n其他 {left} 項｜{leftTicks * msPerTick / seconds:0.000}"); }
            return sb.ToString();
        }

        /// <summary>The round's first seconds, which no other figure has: the frames, the compiling, the dearest features.</summary>
        private static void AddStart(StringBuilder sb)
        {
            var start = FrameMark.Start;
            sb.Append($"\n前 {since - roundAt:0} 秒：超過 8 毫秒 {start.Over8}、超過 16.7 毫秒 {start.Over16}{Slowest(start)}；編譯 {SpentAtStart().JitMs:0} 毫秒");
            var dearest = Features.Where(s => s.StartTicks > 0).OrderByDescending(s => s.StartTicks).Take(StartNamed).Select(s => $"{s.Name} {s.StartTicks * msPerTick:0}").ToList();
            if (dearest.Count > 0) { sb.Append($"；最貴 {string.Join("、", dearest)} 毫秒"); }
        }

        /// <summary>"；最慢 第 312 秒 41.4 毫秒（…）、…" ("": no frame over 8 ms).</summary>
        private static string Slowest(FrameStats stats) => stats.Slowest.Count == 0 ? "" : $"；最慢 {string.Join("、", stats.Slowest)}";

        /// <summary>One slot's figures (<see cref="Columns"/>); a part is marked, its time is in the feature it runs in.</summary>
        private static string Row(Slot slot, double seconds)
        {
            double total = slot.Ticks * msPerTick;
            string part = slot.MaxPart != null ? $"；「{slot.MaxPart.Name}」{slot.MaxPartTicks * msPerTick:0.0}" : "";
            string jit = slot.MaxCost.JitMs >= 0.1 ? $"；編譯 {slot.MaxCost.JitMs:0.0}" : "", pause = slot.MaxCost.PauseMs >= 0.1 ? $"；回收 {slot.MaxCost.PauseMs:0.0}" : "";
            return $"{(slot.Detail ? "　└ " : "")}{slot.Name}｜{total / seconds:0.000}｜{slot.Calls}｜{total * 1000.0 / slot.Calls:0.0}｜" +
                $"{slot.MaxTicks * msPerTick:0.00}（第 {Math.Max(slot.MaxAt - roundAt, 0.0):0} 秒{part}{jit}{pause}）｜{slot.Slow}｜{slot.Spent.Bytes / KiloByte / seconds:0.0}｜{slot.Spent.PauseMs / seconds:0.000}";
        }

        /// <summary>cwp_perf: the same rows, every slot that ran.</summary>
        public static string Report()
        {
            if (!warm) { return "[CWP 效能] 剛開局，還在暖機（20 秒），請稍後再看"; }
            double now = GameClock.Now, seconds = Math.Max(now - since, 1.0);
            var sb = new StringBuilder();
            sb.Append($"[CWP 效能] 量了 {seconds:0} 秒：平均每秒 {Share(now) * 10.0:0.00} 毫秒，也就是伺服器時間的 {Share(now):0.00}%（每一格畫面有 16.7 毫秒）");
            sb.Append("\n  ").Append(Columns);
            foreach (var slot in slots.Values.Where(s => s.Calls > 0).OrderByDescending(s => s.Ticks)) { sb.Append("\n  ").Append(Row(slot, seconds)); }
            return sb.ToString();
        }

        /// <summary>
        /// The ASCII fields of the [CWP RESULT] line made from the table's figures, each with a leading space: frame_16 (frames over
        /// 16.7 ms), frame_lost (over 250 ms), start_16 and start_max (the first seconds' frames over 16.7 ms and the slowest, ms), gc_ms and
        /// mb_s (pauses and MB allocated a second), jit_ms (compiling inside CWP's calls, the whole round, ms), patch_avg (the sampled
        /// patches) and trace_avg (the trace and the incident log), ms a second; warm (the percent of CWP's methods compiled when the round
        /// began, -1: not compiled ahead). A round shorter than the warm-up has no figure a second.
        /// </summary>
        internal static string CostFields()
        {
            var spent = Spent();
            var all = spent;
            if (warm) { all.Add(SpentAtStart()); }
            string frames = string.Format(CultureInfo.InvariantCulture, " frame_16={0} frame_lost={1} start_16={2} start_max={3:0.0}",
                FrameMark.Round.Over16, FrameMark.Round.Lost, FrameMark.Start.Over16, FrameMark.Start.Worst);
            string jit = string.Format(CultureInfo.InvariantCulture, " jit_ms={0:0}", all.JitMs), ahead = string.Format(CultureInfo.InvariantCulture, " warm={0}", compiledAtStart);
            if (!warm) { return frames + jit + ahead; }
            double seconds = Math.Max(GameClock.Now - since, 1.0);
            return frames + string.Format(CultureInfo.InvariantCulture, " gc_ms={0:0.00} mb_s={1:0.00}", spent.PauseMs / seconds, spent.Bytes / MegaByte / seconds) + jit +
                string.Format(CultureInfo.InvariantCulture, " patch_avg={0:0.00} trace_avg={1:0.00}", Patches(seconds), (Trace.Ticks + IncidentLog.Ticks) * msPerTick / seconds) + ahead;
        }
    }
}
