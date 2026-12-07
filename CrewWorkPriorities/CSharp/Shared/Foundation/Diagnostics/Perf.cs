using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 效能 (how much server time CWP takes). Every feature's per-bot hook and the busiest shared patches are timed
    /// (two clock reads each, a few dozen nanoseconds); cwp_perf shows milliseconds per second and the longest single
    /// call per feature since the round started. One frame is 16.7 ms: a long average makes the server slower, a long
    /// single call shows as a hitch. Too much of either is written to the console once in a while.
    /// </summary>
    internal static class Perf
    {
        internal static Module Register() => new Module("效能") { Reset = Reset };

        internal sealed class Slot
        {
            public readonly string Name;
            public long Ticks, MaxTicks, Calls, Slow;
            /// <summary>A part of another slot: listed by cwp_perf, not added to the totals.</summary>
            public bool Detail;
            public double MaxAt;

            public Slot(string name) { Name = name; }
        }

        /// <summary>A single call longer than this shows as a hitch (half a frame).</summary>
        private const double SlowMs = 8.0;
        /// <summary>Average share of the server's time that gets reported.</summary>
        private const double HighShare = 5.0;
        private const double ReportInterval = 600.0;
        /// <summary>The first seconds of a round (first scans, JIT) aren't typical.</summary>
        private const double WarmUp = 20.0;

        private static readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>();
        private static readonly double msPerTick = 1000.0 / Stopwatch.Frequency;
        private static double since = double.NaN;
        private static double nextReport;
        private static bool warm;

        internal static readonly Slot Priorities = Of("優先度計算（補丁）");
        internal static readonly Slot Trace = Of("工作追蹤紀錄");
        internal static readonly Slot IncidentLog = Of("事件紀錄");

        /// <summary>A part of a feature's time (inside one of the other slots).</summary>
        internal static Slot Part(string name)
        {
            var slot = Of(name);
            slot.Detail = true;
            return slot;
        }

        internal static Slot Of(string name)
        {
            if (!slots.TryGetValue(name, out var slot)) { slots[name] = slot = new Slot(name); }
            return slot;
        }

        public static void Reset()
        {
            since = double.NaN;
            warm = false;
            nextReport = 0;
            Clear();
        }

        private static void Clear()
        {
            foreach (var slot in slots.Values)
            {
                slot.Ticks = slot.MaxTicks = slot.Calls = slot.Slow = 0;
                slot.MaxAt = 0;
            }
        }

        internal static long Begin() => Stopwatch.GetTimestamp();

        internal static void End(Slot slot, long started)
        {
            long took = Stopwatch.GetTimestamp() - started;
            slot.Ticks += took;
            slot.Calls++;
            if (took > slot.MaxTicks)
            {
                slot.MaxTicks = took;
                slot.MaxAt = Timing.TotalTime;
            }
            if (took * msPerTick >= SlowMs) { slot.Slow++; }
        }

        /// <summary>Once per bot and second: starts the clock after the warm-up and reports what's too much.</summary>
        public static void Update()
        {
            double now = Timing.TotalTime;
            if (double.IsNaN(since)) { since = now; }
            if (!warm)
            {
                if (now - since < WarmUp) { return; }
                warm = true;
                since = now;
                nextReport = now + 60.0;
                Clear();
                return;
            }
            if (now < nextReport) { return; }
            nextReport = now + 60.0;
            double share = Share(now);
            long slow = slots.Values.Where(s => !s.Detail).Sum(s => s.Slow);
            if (share < HighShare && slow < 5) { return; }
            nextReport = now + ReportInterval;
            var top = slots.Values.Where(s => !s.Detail).OrderByDescending(s => s.Ticks).First();
            var worst = slots.Values.Where(s => !s.Detail).OrderByDescending(s => s.MaxTicks).First();
            DebugConsole.NewMessage($"[CWP 效能] CWP 用掉伺服器 {share:0.0}% 的時間（最多的是「{top.Name}」）；單次最長 {worst.MaxTicks * msPerTick:0.0} 毫秒（「{worst.Name}」），" +
                $"超過 {SlowMs:0} 毫秒的有 {slow} 次。cwp_perf 看各功能", Color.Orange);
        }

        /// <summary>Percent of real time spent (100 = one whole core).</summary>
        private static double Share(double now) =>
            double.IsNaN(since) || now - since < 1.0 ? 0.0 : slots.Values.Where(s => !s.Detail).Sum(s => s.Ticks) * msPerTick / ((now - since) * 1000.0) * 100.0;

        public static string Summary()
        {
            double now = Timing.TotalTime;
            if (!warm) { return "效能：剛開局，還在暖機"; }
            var worst = slots.Values.OrderByDescending(s => s.MaxTicks).First();
            return $"效能：平均每秒 {Share(now) * 10.0:0.0} 毫秒（伺服器時間的 {Share(now):0.00}%），單次最長 {worst.MaxTicks * msPerTick:0.0} 毫秒（{worst.Name}）；cwp_perf 看各功能";
        }

        /// <summary>cwp_perf</summary>
        public static string Report()
        {
            double now = Timing.TotalTime;
            if (!warm) { return "[CWP 效能] 剛開局，還在暖機（20 秒），請稍後再看"; }
            double seconds = Math.Max(now - since, 1.0);
            var sb = new StringBuilder();
            sb.Append($"[CWP 效能] 量了 {seconds:0} 秒：平均每秒 {Share(now) * 10.0:0.00} 毫秒，也就是伺服器時間的 {Share(now):0.00}%（每一格畫面有 16.7 毫秒）");
            sb.Append("\n  功能｜每秒毫秒｜呼叫次數｜平均一次（微秒）｜單次最長（毫秒）｜超過 8 毫秒的次數");
            foreach (var slot in slots.Values.Where(s => s.Calls > 0).OrderByDescending(s => s.Ticks))
            {
                double total = slot.Ticks * msPerTick;
                sb.Append($"\n  {(slot.Detail ? "　└ " : "")}{slot.Name}｜{total / seconds:0.000}｜{slot.Calls}｜{total * 1000.0 / slot.Calls:0.0}｜{slot.MaxTicks * msPerTick:0.00}（開始後 {Math.Max(slot.MaxAt - since, 0):0} 秒）｜{slot.Slow}");
            }
            return sb.ToString();
        }
    }
}
