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
    /// single call shows as a hitch. Too much of either is written to the console once in a while, measured since the
    /// last such line (2.21.1, 1h), naming the slowest part inside the longest call; the round report prints the round's
    /// longest call with its part and game time.
    /// </summary>
    internal static partial class Perf
    {
        /// <summary>The module: its round reset.</summary>
        internal static Module Register() => new Module("效能")
        {
            Reset = Reset,
            // 2.22.2 (K1, §9.1): the console's <Logging detail="…"> setting lives with the perf module (no module of its own).
            Sections = new[] { LogConsole.Section },
        };

        /// <summary>One timed feature (or a part of one).</summary>
        internal sealed class Slot
        {
            /// <summary>Its name (cwp_perf, the console lines).</summary>
            public readonly string Name;
            /// <summary>Totals since the warm-up: time, the longest call, calls, calls over <see cref="SlowMs"/>.</summary>
            public long Ticks, MaxTicks, Calls, Slow;
            /// <summary>A part of another slot: listed by cwp_perf, not added to the totals.</summary>
            public bool Detail;
            /// <summary>
            /// A diagnostic run (the live check), not a feature: listed by cwp_perf, but never a hitch, never the longest call,
            /// and its time is taken out of the call it runs inside (it would otherwise be every round's perf_max).
            /// </summary>
            public bool Diagnostic;
            /// <summary>
            /// 2.22.2 (K1, SPEC §3.1 M1): a slot of its own that is not charged to the call it runs inside (the per-second world
            /// chain inside whichever feature asked WorldState.Refresh first): it counts in the totals as a feature, and its time
            /// is taken out of the enclosing call like a diagnostic run's.
            /// </summary>
            public bool Own;
            /// <summary>2.22.2 (K1, SPEC §3.1 M2): a sampled slot (1 call in 16 measured, see Perf.Sample.cs) and its call counter.</summary>
            public bool Sampled;
            /// <summary>Calls seen by a sampled slot (measured or not).</summary>
            public long Seen;
            /// <summary>An own slot's calls over the world chain's 2 ms budget (reported in the round line).</summary>
            public long OverBudget;
            /// <summary>
            /// 2.22.4 (K1, §3.6): a phase's own slot (Phases.Slot): reported in the frame line, not among the world chain's slots
            /// of the 2.22.2 line (its maximum there would be its remainder after the features it ran).
            /// </summary>
            public bool Phase;
            /// <summary>Game seconds of the longest call.</summary>
            public double MaxAt;
            /// <summary>The slowest part inside the longest call (null: none timed), and its time.</summary>
            public Slot MaxPart;
            /// <summary>The time of <see cref="MaxPart"/> in that call.</summary>
            public long MaxPartTicks;
            /// <summary>The totals at the last console line (the window's start).</summary>
            public long WindowTicks0, WindowSlow0;
            /// <summary>The longest call since the last console line, and its slowest part.</summary>
            public long WindowMax, WindowPartTicks;
            /// <summary>The slowest part inside <see cref="WindowMax"/>.</summary>
            public Slot WindowPart;

            /// <summary>Builds an empty slot.</summary>
            public Slot(string name) { Name = name; }
        }

        /// <summary>A single call longer than this shows as a hitch (half a frame).</summary>
        private const double SlowMs = 8.0;
        /// <summary>Average share of the server's time that gets reported.</summary>
        private const double HighShare = 5.0;
        /// <summary>Seconds after a console line before the next one.</summary>
        private const double ReportInterval = 600.0;
        /// <summary>The first seconds of a round (first scans, JIT) aren't typical.</summary>
        private const double WarmUp = 20.0;
        /// <summary>Parts that ended and wait for their enclosing call's end (bounded).</summary>
        private const int PendingCap = 64;

        /// <summary>Every slot by name.</summary>
        private static readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>();
        /// <summary>Milliseconds per stopwatch tick.</summary>
        private static readonly double msPerTick = 1000.0 / Stopwatch.Frequency;
        /// <summary>
        /// Calls that ended and wait for the call enclosing them (a ring, oldest overwritten): the slot, its time and its end
        /// timestamp. Pushed in the order they end, so the ones inside a call are the newest run with ends after its start.
        /// </summary>
        private static readonly Slot[] ringSlot = new Slot[PendingCap];
        /// <summary>The ring's call times.</summary>
        private static readonly long[] ringTook = new long[PendingCap], ringEnd = new long[PendingCap];
        /// <summary>The ring's next write position and how many entries it holds.</summary>
        private static int ringHead, ringCount;
        /// <summary>Game seconds the measuring started (after the warm-up); NaN before the first update.</summary>
        private static double since = double.NaN;
        /// <summary>Game seconds the current window started (the last console line, or the warm-up's end).</summary>
        private static double windowSince;
        /// <summary>Game seconds of the round's start (the reset).</summary>
        private static double roundAt;
        /// <summary>Game seconds of the next check for a console line.</summary>
        private static double nextReport;
        /// <summary>The warm-up is over.</summary>
        private static bool warm;

        /// <summary>
        /// The round's warm-up (<see cref="WarmUp"/> seconds: the first scans, the chart's first build, JIT) is over and the
        /// slots count from zero again; a figure kept outside the slots (the board's slow ticks) counts from here too.
        /// </summary>
        internal static bool Warm => warm;

        /// <summary>
        /// The ring's marker for time a call took out and its enclosing calls leave out too (never listed): a diagnostic run's,
        /// and since 2.22.2 an own slot's (the world chain).
        /// </summary>
        private static readonly Slot diagnosticMark = new Slot("（診斷）") { Diagnostic = true };

        /// <summary>The priority patch's time.</summary>
        internal static readonly Slot Priorities = Of("優先度計算（補丁）");
        /// <summary>The trace's time (2.22.6.1, R1 selfcheck-16: a diagnostic slot, cwp_trace's tool, never perf_max).</summary>
        internal static readonly Slot Trace = Diagnostic("工作追蹤紀錄");
        /// <summary>The incident log's time (runs only with cwp_trace; 2.22.6.1, R1 selfcheck-16: diagnostic, never perf_max).</summary>
        internal static readonly Slot IncidentLog = Diagnostic("事件紀錄");

        /// <summary>A part of a feature's time (inside one of the other slots).</summary>
        internal static Slot Part(string name)
        {
            var slot = Of(name);
            slot.Detail = true;
            return slot;
        }

        /// <summary>A diagnostic run's slot (the live check): timed on its own and kept out of the features' figures.</summary>
        internal static Slot Diagnostic(string name)
        {
            var slot = Of(name);
            slot.Diagnostic = true;
            return slot;
        }

        /// <summary>An own slot (2.22.2, SPEC §3.1 M1): a feature of its own, not charged to the call it runs inside.</summary>
        internal static Slot Own(string name)
        {
            var slot = Of(name);
            slot.Own = true;
            return slot;
        }

        /// <summary>The slot of this name (made on first use).</summary>
        internal static Slot Of(string name)
        {
            if (!slots.TryGetValue(name, out var slot)) { slots[name] = slot = new Slot(name); }
            return slot;
        }

        /// <summary>Round start: everything again from zero, after a new warm-up.</summary>
        public static void Reset()
        {
            since = double.NaN;
            warm = false;
            nextReport = 0;
            roundAt = Timing.TotalTime;
            Clear();
            // 2.22.2 (K1, §9.1): the console's round counters start with the round too.
            LogConsole.ResetRound();
            // 2.22.4 (K1, §3.6, §11): the frame meter and the frame driver start with the round (armed for this round's sub).
            FrameMark.Reset();
            FrameDriver.Reset();
        }

        /// <summary>Zeroes every slot and the window.</summary>
        private static void Clear()
        {
            foreach (var slot in slots.Values)
            {
                slot.Ticks = slot.MaxTicks = slot.Calls = slot.Slow = slot.Seen = slot.OverBudget = 0;
                slot.MaxAt = 0;
                slot.MaxPart = slot.WindowPart = null;
                slot.MaxPartTicks = slot.WindowTicks0 = slot.WindowSlow0 = slot.WindowMax = slot.WindowPartTicks = 0;
            }
            Array.Clear(ringSlot, 0, PendingCap);
            ringHead = ringCount = 0;
        }

        /// <summary>A call starts: the timestamp to give to <see cref="End"/>.</summary>
        internal static long Begin() => Stopwatch.GetTimestamp();

        /// <summary>
        /// A call of <paramref name="slot"/> that started at <paramref name="started"/> ends. A part waits for its enclosing
        /// call; a top-level call takes the parts (and nested top-level calls) that ended inside it and remembers the slowest
        /// with its longest calls, then waits itself as a part of whatever call encloses it. A diagnostic run's time (the live
        /// check) is taken out of every call enclosing it, parts included (the live check run from inside "工作板：套用").
        /// 2.22.4: <paramref name="call"/> false adds the time without counting a call (the board's tick in two halves, phase
        /// 5 and phase 6, stays one call); with the patch clock a call outside the frame mark's spans is added to the frame.
        /// </summary>
        internal static void End(Slot slot, long started, bool call = true)
        {
            long end = Stopwatch.GetTimestamp();
            long took = end - started;
            if (PatchClock.On && FrameMark.Depth == 0) { FrameMark.Outside(started, end); }
            if (slot.Detail)
            {
                // A diagnostic run that ended inside this part isn't its time either: taken out here, and its mark passed on up.
                long inner = TakeDiagnostic(started);
                took = Math.Max(0L, took - inner);
                slot.Ticks += took;
                if (call) { slot.Calls++; }
                if (took * msPerTick >= SlowMs) { slot.Slow++; }
                if (took > slot.MaxTicks) { slot.MaxTicks = took; slot.MaxAt = Timing.TotalTime; }
                Push(slot, took, end);
                if (inner > 0) { Push(diagnosticMark, inner, end); }
                return;
            }
            Slot part = null;
            long partTicks = 0, diagnostic = 0, nested = 0;
            while (ringCount > 0)
            {
                int i = (ringHead - 1 + PendingCap) % PendingCap;
                if (ringEnd[i] < started) { break; }
                // A diagnostic run inside this call isn't this feature's time (the live check run from the board's tick).
                if (ringSlot[i] != null && ringSlot[i].Diagnostic) { diagnostic += ringTook[i]; }
                else if (ringTook[i] > partTicks) { part = ringSlot[i]; partTicks = ringTook[i]; }
                // An own slot doesn't count the features timed inside it (the board's tick in the world chain): they count themselves.
                if (slot.Own && ringSlot[i] != null && !ringSlot[i].Diagnostic && !ringSlot[i].Detail) { nested += ringTook[i]; }
                // 2.22.4: taken by this call: no longer time at the frame mark's level (this call's own entry will carry it).
                if (FrameMark.Depth > 0) { FrameMark.Inside -= ringTook[i]; }
                ringSlot[i] = null;
                ringHead = i;
                ringCount--;
            }
            took = Math.Max(0L, took - diagnostic);
            long whole = took;
            took = Math.Max(0L, took - nested);
            partTicks = Math.Min(partTicks, whole);
            slot.Ticks += took;
            if (call) { slot.Calls++; }
            if (!slot.Diagnostic && took * msPerTick >= SlowMs) { slot.Slow++; }
            if (slot.Own && took * msPerTick > WorldBudgetMs) { slot.OverBudget++; }
            // The diagnostic time goes on up: the calls enclosing this one leave it out too.
            if (diagnostic > 0) { Push(diagnosticMark, diagnostic, end); }
            if (took > slot.MaxTicks)
            {
                slot.MaxTicks = took;
                slot.MaxAt = Timing.TotalTime;
                slot.MaxPart = part;
                slot.MaxPartTicks = partTicks;
            }
            if (took > slot.WindowMax)
            {
                slot.WindowMax = took;
                slot.WindowPart = part;
                slot.WindowPartTicks = partTicks;
            }
            // An own slot (the world chain) is not its caller's time: taken out of the enclosing call like a diagnostic run.
            if (slot.Own) { Push(diagnosticMark, whole, end); return; }
            // A feature's call inside another's (the board's tick inside a feature's refresh) is that one's sub-part.
            Push(slot, took, end);
        }

        /// <summary>
        /// The diagnostic time that ended since <paramref name="started"/> (a part's own look at the ring): those entries are
        /// emptied (no slot, no time) and their sum returned; the other entries stay for the enclosing call.
        /// </summary>
        private static long TakeDiagnostic(long started)
        {
            long sum = 0;
            for (int n = 0, i = (ringHead - 1 + PendingCap) % PendingCap; n < ringCount; n++, i = (i - 1 + PendingCap) % PendingCap)
            {
                if (ringEnd[i] < started) { break; }
                if (ringSlot[i] == null || !ringSlot[i].Diagnostic) { continue; }
                sum += ringTook[i];
                if (FrameMark.Depth > 0) { FrameMark.Inside -= ringTook[i]; }
                ringSlot[i] = null;
                ringTook[i] = 0;
            }
            return sum;
        }

        /// <summary>Puts an ended call on the ring for its enclosing call (overwrites the oldest when full).</summary>
        private static void Push(Slot slot, long took, long end)
        {
            // 2.22.4 (K1, §10.3): time at the frame mark's level until an enclosing call takes it (the self-check's second path).
            if (FrameMark.Depth > 0) { FrameMark.Inside += took; }
            ringSlot[ringHead] = slot;
            ringTook[ringHead] = took;
            ringEnd[ringHead] = end;
            ringHead = (ringHead + 1) % PendingCap;
            if (ringCount < PendingCap) { ringCount++; }
        }

        /// <summary>Once per bot and second: starts the clock after the warm-up and reports what's too much since the last line.</summary>
        public static void Update()
        {
            double now = Timing.TotalTime;
            if (double.IsNaN(since)) { since = now; }
            if (!warm)
            {
                if (now - since < WarmUp) { return; }
                warm = true;
                since = windowSince = now;
                nextReport = now + 60.0;
                Clear();
                return;
            }
            if (now < nextReport) { return; }
            nextReport = now + 60.0;
            string line = WindowLine(now);
            if (line == null) { return; }
            nextReport = now + ReportInterval;
            Log.Line(line, Color.Orange);
            StartWindow(now);
        }

        /// <summary>
        /// Percent of real time spent since <see cref="since"/> (100 = one whole core) by the features; 2.22.2 (SPEC §3.1 M3):
        /// the diagnostic runs (the live check) are left out and reported on their own (<see cref="DiagnosticShare"/>).
        /// </summary>
        private static double Share(double now) =>
            double.IsNaN(since) || now - since < 1.0 ? 0.0 : slots.Values.Where(s => !s.Detail && !s.Diagnostic).Sum(s => s.Ticks) * msPerTick / ((now - since) * 1000.0) * 100.0;

        /// <summary>The diagnostic runs' share of real time since <see cref="since"/> (the live check; not in <see cref="Share"/>).</summary>
        private static double DiagnosticShare(double now) =>
            double.IsNaN(since) || now - since < 1.0 ? 0.0 : slots.Values.Where(s => s.Diagnostic).Sum(s => s.Ticks) * msPerTick / ((now - since) * 1000.0) * 100.0;

        /// <summary>cwp_status's line.</summary>
        public static string Summary()
        {
            double now = Timing.TotalTime;
            if (!warm) { return "效能：剛開局，還在暖機"; }
            var worst = slots.Values.Where(s => !s.Diagnostic).OrderByDescending(s => s.MaxTicks).First();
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
                string part = slot.MaxPart != null ? $"，其中「{slot.MaxPart.Name}」{slot.MaxPartTicks * msPerTick:0.00}" : "";
                sb.Append($"\n  {(slot.Detail ? "　└ " : "")}{slot.Name}｜{total / seconds:0.000}｜{slot.Calls}｜{total * 1000.0 / slot.Calls:0.0}｜{slot.MaxTicks * msPerTick:0.00}（開始後 {Math.Max(slot.MaxAt - since, 0):0} 秒{part}）｜{slot.Slow}");
            }
            return sb.ToString();
        }
    }
}
