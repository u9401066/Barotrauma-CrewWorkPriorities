// contract 2.22.4 C0 (SPEC-2.22.4 §4.3, §11 T1-T3, T7); filled by K1. Nested in Perf because a Perf.*.cs file must declare
// Perf (the structure rule); callers write Perf.FrameMark. A frame is one engine tick: its game time (the server advances
// Timing.TotalTime once per tick before the bots and the think hook, ds_all.cs:31027-31044) together with the frame driver's
// count (paused single player keeps the time but still ticks). A frame's CWP time is the union of its spans (the Heartbeat's
// CWP part, the think hook's driver) and, with <RuntimeFixes patchclock>, the timed patch calls outside them; the 20 s warm-up
// is counted on its own (2.26.0, FrameMark.Start). Sampled patches are left out without the patch clock (APPROX A24).
using System.Diagnostics;

namespace CrewWorkPriorities
{
    /// <summary>The frame mark: CWP's own time per engine frame (2.22.4 §11).</summary>
    internal static partial class Perf
    {
        /// <summary>
        /// CWP's time in one engine frame (2.22.4 §11 T1): opened at the top of <see cref="FrameDriver.Frame"/> and of the
        /// Heartbeat's CWP part, closed at their end; nesting-safe (only the outermost span counts); the board figure is phase 5
        /// + phase 6 of one cycle (or the lazy tick). Also the self-check's second path: the Perf calls that end inside a span
        /// are summed from Perf's ring (what no enclosing call took), to compare with the spans' own clock.
        /// </summary>
        internal static class FrameMark
        {
            /// <summary>A call shorter than this many ms isn't counted among a frame's (<see cref="Called"/>).</summary>
            private const double CountedMs = 0.1;
            /// <summary>Disjoint intervals kept per frame for the union (more: added without merging).</summary>
            private const int UnionCap = 16;

            /// <summary>Open spans (0: none; only the outermost counts).</summary>
            internal static int Depth;
            /// <summary>The outermost open span's start (stopwatch ticks).</summary>
            private static long spanStart;
            /// <summary>The current frame's game time and driver count (a change of either is a new frame).</summary>
            private static double frameTime = double.NaN;
            /// <summary>The frame driver's frames so far (<see cref="EndOfFrame"/>) and the count the current frame began at.</summary>
            private static long serial, frameSerial = -1;
            /// <summary>The current frame's CWP ticks (the union of its intervals).</summary>
            private static long frameTicks;
            /// <summary>The current frame's disjoint intervals, in order (start, end).</summary>
            private static readonly long[] unionStart = new long[UnionCap], unionEnd = new long[UnionCap];
            /// <summary>How many intervals the current frame holds.</summary>
            private static int unionCount;
            /// <summary>What the frame driver ran in the current frame (a phase's name; null: only the Heartbeat).</summary>
            private static string frameLabel;
            /// <summary>Perf time pushed on the ring inside the open span and not taken by an enclosing call (the self-check).</summary>
            internal static long Inside;

            /// <summary>2.26.0: this frame's calls of features (and diagnostic runs) of 0.1 ms or more.</summary>
            private static int calls;
            /// <summary>The longest of them, and its time.</summary>
            private static Slot longest;
            private static long longestTicks;
            /// <summary>2.26.0: the compiling, collecting and bytes of this frame's spans, and the counters when the open one began.</summary>
            private static Cost frameCost, spanCost;

            /// <summary>The round's frames after the warm-up (2.26.0: with its three slowest; before, the first three slow ones).</summary>
            internal static FrameStats Round { get; private set; } = new FrameStats();
            /// <summary>2.26.0: the warm-up's frames (the round's first seconds).</summary>
            internal static FrameStats Start { get; private set; } = new FrameStats();
            /// <summary>The round's spans' ticks and the Perf time inside them, after the warm-up (the self-check's two paths).</summary>
            private static long spanTotal, timedTotal;
            /// <summary>The round's measured spans after the warm-up.</summary>
            private static long spans;
            /// <summary>The board figures after the warm-up: count, sum, largest (ms).</summary>
            private static int boardCount;
            /// <summary>The board figures' sum and largest, ms.</summary>
            private static double boardSum, boardMax;

            /// <summary>Opens a measured span of this frame (nesting-safe: only the outermost counts).</summary>
            public static void Open()
            {
                if (Depth++ > 0) { return; }
                Roll();
                Inside = 0;
                spanCost = Cost.Now();
                spanStart = Stopwatch.GetTimestamp();
            }

            /// <summary>Closes the span <see cref="Open"/> opened; the outermost adds its time to the frame.</summary>
            public static void Close()
            {
                if (Depth <= 0) { Depth = 0; return; }
                if (--Depth > 0) { return; }
                long end = Stopwatch.GetTimestamp();
                Add(spanStart, end);
                frameCost.Add(Cost.Since(spanCost));
                if (!warm) { return; }
                spans++;
                spanTotal += end - spanStart;
                timedTotal += Inside;
            }

            /// <summary>The frame driver's frame ended (inside its span): the next span or call belongs to a new frame.</summary>
            internal static void EndOfFrame() => serial++;

            /// <summary>The frame driver ran this phase in the current frame (named when the frame is slow).</summary>
            internal static void Note(string what) => frameLabel = what;

            /// <summary>
            /// 2.26.0: a feature's call (its own time, as its slot counts it) ended inside a span. Many calls and a small longest one are a
            /// pile-up, one call is one long call: the two need different cures.
            /// </summary>
            internal static void Called(Slot slot, long took)
            {
                if (Depth == 0 || took * msPerTick < CountedMs) { return; }
                calls++;
                if (took > longestTicks) { longest = slot; longestTicks = took; }
            }

            /// <summary>
            /// A timed CWP call outside every span (the patch clock: the priority patch, the sampled patches) adds its interval
            /// to the frame (nested ones are merged, not counted twice).
            /// </summary>
            internal static void Outside(long start, long end)
            {
                if (Depth > 0 || end <= start) { return; }
                Roll();
                Add(start, end);
            }

            /// <summary>One cycle's board figure (phase 5 + phase 6, or the lazy chain's tick), ms; counted after the warm-up.</summary>
            internal static void Board(double ms)
            {
                if (!warm) { return; }
                boardCount++;
                boardSum += ms;
                if (ms > boardMax) { boardMax = ms; }
            }

            /// <summary>The current frame's CWP time so far, ms (the open span's time included): the spread jobs stop at the frame cap.</summary>
            internal static double ElapsedMs => (frameTicks + (Depth > 0 ? Stopwatch.GetTimestamp() - spanStart : 0L)) * msPerTick;

            /// <summary>The round's slowest CWP frame after the warm-up, ms (RESULT frame_max).</summary>
            public static double WorstMs => Round.Worst;

            /// <summary>The round's CWP frames over 8 ms after the warm-up (RESULT frame_slow).</summary>
            public static int Slow => Round.Over8;

            /// <summary>The round's mean of phase 5 + phase 6 of the same second, ms (RESULT board_avg).</summary>
            public static double BoardAvgMs => boardCount == 0 ? 0.0 : boardSum / boardCount;

            /// <summary>The round's largest phase 5 + phase 6 of the same second, ms (RESULT board_max).</summary>
            public static double BoardMaxMs => boardMax;

            /// <summary>The self-check's figures after the warm-up: spans measured, their time and the Perf time inside them, ms.</summary>
            internal static (long Spans, double SpanMs, double TimedMs) Check => (spans, spanTotal * msPerTick, timedTotal * msPerTick);

            /// <summary>Close the final gameplay frame before the shutdown checks can add out-of-span patch time.</summary>
            internal static void Finish()
            {
                EndOfFrame();
                Roll();
            }

            /// <summary>A new frame when the game time or the driver's count changed: the last one is judged.</summary>
            private static void Roll()
            {
                double now = GameClock.Now;
                if (now == frameTime && serial == frameSerial) { return; }
                if (frameTicks > 0)
                {
                    var stats = warm ? Round : Start;
                    double ms = frameTicks * msPerTick;
                    if (stats.Count(ms)) { stats.Name(ms, Words(ms)); }
                }
                frameTime = now;
                frameSerial = serial;
                NewFrame();
            }

            /// <summary>The frame's figures from zero.</summary>
            private static void NewFrame()
            {
                frameTicks = 0;
                unionCount = 0;
                frameLabel = null;
                calls = 0;
                longest = null;
                longestTicks = 0;
                frameCost = default;
            }

            /// <summary>A slow frame and why (2.26.0): "第 312 秒 41.4 毫秒（主迴圈：23 件，最長「畫皮」9.8；編譯 20.1；垃圾回收 3.0；配置 2.4 MB）".</summary>
            private static string Words(double ms)
            {
                string what = calls == 0 ? "" : $"：{calls} 件，最長「{longest.Name}」{longestTicks * msPerTick:0.0}";
                string jit = frameCost.JitMs >= 1.0 ? $"；編譯 {frameCost.JitMs:0.0}" : "", pause = frameCost.PauseMs >= 1.0 ? $"；垃圾回收 {frameCost.PauseMs:0.0}" : "";
                string bytes = frameCost.Bytes >= MegaByte ? $"；配置 {frameCost.Bytes / MegaByte:0.0} MB" : "";
                return $"第 {System.Math.Max(0.0, frameTime - roundAt):0} 秒 {ms:0.0} 毫秒（{frameLabel ?? "主迴圈"}{what}{jit}{pause}{bytes}）";
            }

            /// <summary>Adds an interval to the frame's union: intervals that ended inside it (nested calls) are merged into it.</summary>
            private static void Add(long start, long end)
            {
                while (unionCount > 0 && unionEnd[unionCount - 1] >= start)
                {
                    unionCount--;
                    frameTicks -= unionEnd[unionCount] - unionStart[unionCount];
                    if (unionStart[unionCount] < start) { start = unionStart[unionCount]; }
                    if (unionEnd[unionCount] > end) { end = unionEnd[unionCount]; }
                }
                frameTicks += end - start;
                if (unionCount < UnionCap)
                {
                    unionStart[unionCount] = start;
                    unionEnd[unionCount] = end;
                    unionCount++;
                }
            }

            /// <summary>Round start (Perf's reset): every figure from zero.</summary>
            internal static void Reset()
            {
                Depth = 0;
                Inside = 0;
                frameTime = double.NaN;
                frameSerial = -1;
                NewFrame();
                Round = new FrameStats();
                Start = new FrameStats();
                spanTotal = timedTotal = spans = 0;
                boardCount = 0;
                boardSum = boardMax = 0.0;
            }
        }
    }
}
