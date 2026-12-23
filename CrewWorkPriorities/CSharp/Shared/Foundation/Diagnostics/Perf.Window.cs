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
        /// 40.2 毫秒，編譯佔 20.1 毫秒），超過 8 毫秒的有 20 次。cwp_perf 看各功能". <paramref name="high"/>: the share is what was too much.
        /// </summary>
        private static string WindowLine(double now, out bool high)
        {
            high = false;
            double seconds = now - windowSince;
            if (seconds < 1.0) { return null; }
            var top = slots.Values.Where(s => !s.Detail);
            long ticks = top.Sum(s => s.Ticks - s.WindowTicks0);
            long slow = top.Sum(s => s.Slow - s.WindowSlow0);
            double share = ticks * msPerTick / (seconds * 1000.0) * 100.0;
            high = share >= HighShare;
            if (!high && slow < 5) { return null; }
            var most = top.OrderByDescending(s => s.Ticks - s.WindowTicks0).First();
            var worst = top.Where(s => !s.Diagnostic).OrderByDescending(s => s.WindowMax).First();
            string part = worst.WindowPart != null ? $"，最慢的子項「{worst.WindowPart.Name}」 {worst.WindowPartTicks * msPerTick:0.0} 毫秒" : "";
            // 2.26.0: and its cause, when a millisecond or more of it was no work of the feature's.
            if (worst.WindowCost.JitMs >= 1.0) { part += $"，編譯佔 {worst.WindowCost.JitMs:0.0} 毫秒"; }
            if (worst.WindowCost.PauseMs >= 1.0) { part += $"，垃圾回收佔 {worst.WindowCost.PauseMs:0.0} 毫秒"; }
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
                slot.WindowCost = default;
            }
        }

        /// <summary>The slot with the round's longest single call after the warm-up, parts and diagnostic runs aside (null: nothing was timed).</summary>
        private static Slot Longest() => Features.Where(s => s.Calls > 0).OrderByDescending(s => s.MaxTicks).FirstOrDefault();

        /// <summary>
        /// The round's longest single call (after the warm-up): its milliseconds and its slot's ASCII id; 0 and "none" when nothing was
        /// timed. 2.26.0: a phase of the second by its number ("相位 3 火警與派工": phase-3; until then a hash nobody could read).
        /// </summary>
        internal static void RoundMax(out double ms, out string ascii)
        {
            var worst = Longest();
            ms = worst == null ? 0.0 : worst.MaxTicks * msPerTick;
            ascii = worst == null ? "none" : worst.Phase && worst.Name.Split(' ') is { Length: > 1 } words ? "phase-" + words[1] : Ascii(worst.Name);
        }

        /// <summary>Budget of one call of the world chain's slots (ms): SPEC §3.2's phase budget, reported, never enforced.</summary>
        private const double WorldBudgetMs = 2.0;

        /// <summary>The target share of server time (SPEC §3.6): under 1.5 %.</summary>
        private const double TargetShare = 1.5;

        /// <summary>
        /// The round report's perf line (2.22.2, SPEC §3.1 split; 2.26.0: the trace and the incident log by name, they hid in 自檢):
        /// "效能：正式 平均每秒 X 毫秒（Y%）、自檢 Z、工作追蹤 T、事件紀錄 I 毫秒｜單次最長 A 毫秒（「slot」，最慢的子項…，開局後第 t 秒）｜超過 8 毫秒 N 次｜每秒世界：情勢 最慢 B 毫秒、連鎖 最慢 C 毫秒（預算 2）、超預算 D 次｜
        /// 目標 &lt;1.5%：達成/未達"; "還在暖機" for a round shorter than the warm-up. The slicer's phases and lazy count are 2.22.4.
        /// </summary>
        internal static string RoundLine()
        {
            if (!warm) { return "效能：回合太短，還在暖機（沒有量）"; }
            double now = GameClock.Now;
            var worst = Longest();
            double share = Share(now);
            var sb = new StringBuilder($"效能：正式 平均每秒 {share * 10.0:0.00} 毫秒（{share:0.00}%）、{DiagnosticWords(now)} 毫秒｜");
            if (worst == null) { sb.Append("沒有計時的呼叫"); }
            else
            {
                sb.Append($"單次最長 {worst.MaxTicks * msPerTick:0.0} 毫秒（「{worst.Name}」");
                if (worst.MaxPart != null) { sb.Append($"，最慢的子項「{worst.MaxPart.Name}」 {worst.MaxPartTicks * msPerTick:0.0} 毫秒"); }
                sb.Append($"，開局後第 {Math.Max(0.0, worst.MaxAt - roundAt):0} 秒）");
            }
            sb.Append($"｜超過 {SlowMs:0} 毫秒 {SlowCalls()} 次");
            // 2.22.4: the phases' own slots are the frame line's (Outcomes.Perf.cs), not the 2.22.2 world chain's.
            var world = slots.Values.Where(s => s.Own && !s.Phase).ToList();
            if (world.Count > 0)
            {
                long over = world.Sum(s => s.OverBudget);
                sb.Append($"｜每秒世界：{string.Join("、", world.Select(s => $"{WorldWord(s.Name)} 最慢 {s.MaxTicks * msPerTick:0.0} 毫秒"))}（預算 {WorldBudgetMs:0}）、超預算 {over} 次");
            }
            sb.Append($"｜目標 <{TargetShare:0.0}%：{(share < TargetShare ? "達成" : "未達")}");
            return sb.ToString();
        }

        /// <summary>
        /// 2.22.4 (K1, §11 T4/T5): the longest single call of the slot named <paramref name="name"/> this round after the
        /// warm-up, ms (0: none, or still warming up). A spread job's slice is one call of its owner's slot.
        /// </summary>
        internal static double MaxMs(string name) => warm && slots.TryGetValue(name, out var slot) ? slot.MaxTicks * msPerTick : 0.0;

        /// <summary>
        /// 2.22.10 (§10.2, the 庫存 line's 重算 part): the average call of the slot named <paramref name="name"/> this round after
        /// the warm-up, ms (0: none, or still warming up).
        /// </summary>
        internal static double AvgMs(string name) =>
            warm && slots.TryGetValue(name, out var slot) && slot.Calls > 0 ? slot.Ticks * msPerTick / slot.Calls : 0.0;

        /// <summary>"每秒世界：情勢" → "情勢".</summary>
        private static string WorldWord(string name)
        {
            int colon = name.IndexOf('：');
            return colon < 0 ? name : name.Substring(colon + 1);
        }

        /// <summary>The features' calls over 8 ms this round (diagnostic runs and parts left out).</summary>
        private static long SlowCalls() => slots.Values.Where(s => !s.Detail && !s.Diagnostic).Sum(s => s.Slow);

        /// <summary>
        /// The ASCII fields the round's [CWP RESULT] line appends (2.22.2, SPEC §3.1): " perf_avg=1.23 perf_slow=3
        /// world_max=1.8 log_peak=240" (ms per second, calls over 8 ms, the world chain's slowest call in ms, the most printed
        /// console lines in one minute). Empty before the warm-up ended (except log_peak). 2.22.4: the world chain's field is
        /// world_max (2.22.2-2.22.3 wrote phase_max); phase_max is now the slicer's slowest phase (Outcomes.FrameResultFields).
        /// 2.26.0: first perf_max_jit and perf_max_gc, what of the line's perf_max was compiling and collecting (ms).
        /// </summary>
        internal static string ResultFields()
        {
            string log = string.Format(CultureInfo.InvariantCulture, " log_peak={0}", LogConsole.PeakPerMinute);
            if (!warm) { return log; }
            double now = GameClock.Now;
            double world = slots.Values.Where(s => s.Own && !s.Phase).Select(s => s.MaxTicks * msPerTick).DefaultIfEmpty(0.0).Max();
            var why = Longest()?.MaxCost ?? default;
            return string.Format(CultureInfo.InvariantCulture, " perf_max_jit={0:0.0} perf_max_gc={1:0.0} perf_avg={2:0.00} perf_slow={3} world_max={4:0.0}{5}",
                why.JitMs, why.PauseMs, Share(now) * 10.0, SlowCalls(), world, log);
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
