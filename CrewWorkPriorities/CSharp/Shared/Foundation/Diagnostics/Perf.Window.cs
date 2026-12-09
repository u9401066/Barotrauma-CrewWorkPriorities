// 2.21.1 (Q1, 1h): the periodic [CWP 效能] line over the time since the last one, and the round report's perf line.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The console line about the last window (since the previous line) and the round's longest call for the round report.</summary>
    internal static partial class Perf
    {
        /// <summary>ASCII ids of the slots the [CWP RESULT] line names most (any other: "slot-" and a hash of the name).</summary>
        private static readonly Dictionary<string, string> asciiIds = new Dictionary<string, string>
        {
            ["工作排程與補貨"] = "schedule",
            ["工作板"] = "board",
            ["自檢"] = "livecheck",
            ["出港前整備"] = "departure-prep",
            ["出航安全檢查"] = "departure-check",
            ["優先度計算（補丁）"] = "priorities",
            ["工作追蹤紀錄"] = "trace",
            ["事件紀錄"] = "incidents",
        };

        /// <summary>
        /// The window's line when it had too much (a share of at least <see cref="HighShare"/> % or 5 calls over 8 ms), else
        /// null: "[CWP 效能] 最近 600 秒：CWP 用掉伺服器 1.2% 的時間（最多的是「…」）；單次最長 47.1 毫秒（「…」，最慢的子項「…」
        /// 40.2 毫秒），超過 8 毫秒的有 20 次。cwp_perf 看各功能".
        /// </summary>
        private static string WindowLine(double now)
        {
            double seconds = now - windowSince;
            if (seconds < 1.0) { return null; }
            var top = slots.Values.Where(s => !s.Detail);
            long ticks = top.Sum(s => s.Ticks - s.WindowTicks0);
            long slow = top.Sum(s => s.Slow - s.WindowSlow0);
            double share = ticks * msPerTick / (seconds * 1000.0) * 100.0;
            if (share < HighShare && slow < 5) { return null; }
            var most = top.OrderByDescending(s => s.Ticks - s.WindowTicks0).First();
            var worst = top.Where(s => !s.Diagnostic).OrderByDescending(s => s.WindowMax).First();
            string part = worst.WindowPart != null ? $"，最慢的子項「{worst.WindowPart.Name}」 {worst.WindowPartTicks * msPerTick:0.0} 毫秒" : "";
            return $"[CWP 效能] 最近 {seconds:0} 秒：CWP 用掉伺服器 {share:0.0}% 的時間（最多的是「{most.Name}」）；單次最長 {worst.WindowMax * msPerTick:0.0} 毫秒（「{worst.Name}」{part}），" +
                $"超過 {SlowMs:0} 毫秒的有 {slow} 次。cwp_perf 看各功能";
        }

        /// <summary>A console line was printed: the next window starts now.</summary>
        private static void StartWindow(double now)
        {
            windowSince = now;
            foreach (var slot in slots.Values)
            {
                slot.WindowTicks0 = slot.Ticks;
                slot.WindowSlow0 = slot.Slow;
                slot.WindowMax = slot.WindowPartTicks = 0;
                slot.WindowPart = null;
            }
        }

        /// <summary>The round's longest single call (after the warm-up): its milliseconds and its slot's ASCII id; 0 and "none" when nothing was timed.</summary>
        internal static void RoundMax(out double ms, out string ascii)
        {
            var worst = slots.Values.Where(s => !s.Detail && !s.Diagnostic && s.Calls > 0).OrderByDescending(s => s.MaxTicks).FirstOrDefault();
            ms = worst == null ? 0.0 : worst.MaxTicks * msPerTick;
            ascii = worst == null ? "none" : Ascii(worst.Name);
        }

        /// <summary>
        /// The round report's perf line: the longest single call, its feature, its slowest part and the game time it happened
        /// at, then the average; "還在暖機" for a round shorter than the warm-up.
        /// </summary>
        internal static string RoundLine()
        {
            if (!warm) { return "效能：回合太短，還在暖機（沒有量）"; }
            double now = Timing.TotalTime;
            var worst = slots.Values.Where(s => !s.Detail && !s.Diagnostic && s.Calls > 0).OrderByDescending(s => s.MaxTicks).FirstOrDefault();
            var sb = new StringBuilder("效能：");
            if (worst == null) { sb.Append("沒有計時的呼叫"); }
            else
            {
                sb.Append($"單次最長 {worst.MaxTicks * msPerTick:0.0} 毫秒（「{worst.Name}」");
                if (worst.MaxPart != null) { sb.Append($"，最慢的子項「{worst.MaxPart.Name}」 {worst.MaxPartTicks * msPerTick:0.0} 毫秒"); }
                sb.Append($"，開局後第 {Math.Max(0.0, worst.MaxAt - roundAt):0} 秒）");
            }
            long slow = slots.Values.Where(s => !s.Detail).Sum(s => s.Slow);
            sb.Append($"｜平均每秒 {Share(now) * 10.0:0.00} 毫秒（{Share(now):0.00}%）｜超過 {SlowMs:0} 毫秒 {slow} 次");
            return sb.ToString();
        }

        /// <summary>An ASCII id for a slot name ([CWP RESULT] must survive any console encoding).</summary>
        internal static string Ascii(string name)
        {
            if (string.IsNullOrEmpty(name)) { return "none"; }
            if (asciiIds.TryGetValue(name, out var id)) { return id; }
            if (name.All(ch => ch < 128 && (char.IsLetterOrDigit(ch) || ch == '-' || ch == '_'))) { return name; }
            uint hash = 2166136261;
            foreach (byte b in System.Text.Encoding.UTF8.GetBytes(name)) { hash = (hash ^ b) * 16777619; }
            return "slot-" + hash.ToString("x8", CultureInfo.InvariantCulture);
        }
    }
}
