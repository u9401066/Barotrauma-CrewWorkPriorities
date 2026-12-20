// contract 2.22.4 C0 (SPEC-2.22.4 §3.6, §4.3); filled by K1. Called from the plugin's existing LuaCs "think" hook inside
// Perf.FrameMark (no Harmony patch). Ref R37: LuaCs 1.0.125 publishes "think" (IEventUpdate) from its postfix on
// CoroutineManager.Update (HarmonyEventPatchesService.CoroutineManager_Update_Post). Ref R38: the dedicated server's loop
// advances Timing.TotalTime by 1/60, updates the screen (the bots' AI, so the Heartbeat), then CoroutineManager.Update
// (DedicatedServer GameMain.Run, decompiled ds_all.cs:31027-31044): one think per server tick, after that tick's bots.
// Ref R38 too: GameServer.StartGame is a coroutine (ds_all.cs:204356) that starts the round (GameSession.StartRound,
// :204433) and yields before LuaCs's roundStart fires at its end (:204684), so the driver only runs once this round's
// module reset armed it with this round's main sub (frames in between would tick the last round's state).
// Idea only (no code copied): R. Nystrom, Game Programming Patterns, "Game Loop" (Ref R39). The once-a-second cycle keeps
// vanilla's own cadence: HumanAIController re-sorts a bot's objectives every SortTimer = 1 s, staggered (Ref R47).
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Diagnostics;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The frame driver (2.22.4 §3.6): once per engine frame (the think hook, authority only), runs at most one of the eight
    /// <see cref="Phases"/> of the second (phase k at k/8 s, a missed one on the next frame, still one per frame, in order),
    /// then the <see cref="Spread"/> jobs while the frame's CWP time is under &lt;RuntimeFixes framecap&gt;. While it runs
    /// (<see cref="Alive"/>) and &lt;RuntimeFixes slicer&gt; is on, WorldState.Refresh returns at once; when no frame drove the
    /// chain for 2 s, the lazy chain runs again and is counted (<see cref="LazyRuns"/>, a problem line per fallback).
    /// </summary>
    internal static class FrameDriver
    {
        /// <summary>Without a driven frame for this long (game seconds) the driver counts as dead and the lazy chain runs.</summary>
        private const double AliveFor = 2.0;

        /// <summary>The main sub of the round the module reset armed the driver for (null: not armed).</summary>
        private static Submarine armedSub;
        /// <summary>Game seconds of the last frame that drove the chain (NaN: none this round).</summary>
        private static double lastDriven = double.NaN;
        /// <summary>Game seconds the module reset armed the driver (the grace before the first driven frame).</summary>
        private static double armedAt = double.NaN;
        /// <summary>The whole second the current cycle belongs to (long.MinValue: none yet).</summary>
        private static long cycleSecond = long.MinValue;
        /// <summary>The next phase of the current cycle (8: the cycle is done).</summary>
        private static int nextPhase = Phases.Count;
        /// <summary>Cycles started this round (the deferral's count).</summary>
        private static long cycles;
        /// <summary>The roster phase's ms in the current cycle (the board's figure is phase 5 + phase 6).</summary>
        private static double rosterMs = double.NaN;
        /// <summary>The lazy chain ran since the last driven frame (one problem line per fallback).</summary>
        private static bool fellBack;
        /// <summary>Milliseconds per stopwatch tick.</summary>
        private static readonly double msPerTick = 1000.0 / Stopwatch.Frequency;

        /// <summary>One engine frame (the think hook, authority only): one phase when one is due, then the spread jobs.</summary>
        public static void Frame()
        {
            try
            {
                if (!Driving()) { return; }
                double now = Timing.TotalTime;
                if (!Alive) { DrivenSince = now; }
                lastDriven = now;
                fellBack = false;
                RunPhase(now);
                Spread.Step(now);
            }
            finally { Perf.FrameMark.EndOfFrame(); }
        }

        /// <summary>A frame ran within the last 2 s (while true and &lt;RuntimeFixes slicer&gt; is on, WorldState.Refresh returns at once).</summary>
        public static bool Alive
        {
            get
            {
                double now = Timing.TotalTime;
                return !double.IsNaN(lastDriven) && now >= lastDriven && now - lastDriven < AliveFor;
            }
        }

        /// <summary>Game seconds the driver started running without a gap of 2 s (NaN: not this round; the self-check's window).</summary>
        internal static double DrivenSince { get; private set; } = double.NaN;

        /// <summary>This round's runs of the old lazy chain (the driver not alive, or the slicer off).</summary>
        public static int LazyRuns { get; private set; }

        /// <summary>This round's fallbacks to the lazy chain (each one a problem line).</summary>
        internal static int Fallbacks { get; private set; }

        /// <summary>
        /// The driver should be running the chain (2.22.9: slicer retired, always): the authority, CWP enabled and patched, a round running on
        /// the main sub this round's reset armed it for. Otherwise the 2.22.3 lazy chain decides (CWP switched off mid-round
        /// lets it run as before, so the board's "CWP 停用" release still happens).
        /// </summary>
        internal static bool Driving()
        {
            if (!Config.IsAuthority || !Config.Enabled || Modules.Gated) { return false; }
            var sub = Submarine.MainSub;
            return sub != null && sub == armedSub && GameMain.GameSession?.IsRunning == true;
        }

        /// <summary>
        /// The lazy chain ran (WorldState.Refresh, the driver not alive): counted while CWP runs on this round's main sub (the
        /// round line's 退回舊路, A17), one problem line per fallback ("畫格驅動沒在跑，退回舊的每秒一次（第 N 次）").
        /// </summary>
        internal static void NoteLazy()
        {
            var sub = Submarine.MainSub;
            if (sub == null || sub != armedSub || !Config.Enabled || Modules.Gated) { return; }
            // A lazy run before the round's first driven frame within the first 2 s after the reset is
            // the start (the reset and the first think can be a frame apart), not a fallback.
            double now = Timing.TotalTime;
            if (double.IsNaN(lastDriven) && now >= armedAt && now - armedAt < AliveFor) { return; }
            LazyRuns++;
            if (fellBack) { return; }
            fellBack = true;
            Fallbacks++;
            Log.Problem(LogArea.Report, $"[CWP 效能] 畫格驅動沒在跑，退回舊的每秒一次（第 {Fallbacks} 次）", Color.Orange);
        }

        /// <summary>
        /// Runs the due phase, if any: within the current second phase k once k/8 s has passed; the previous cycle's remaining
        /// phases first (one per frame) when a second went by; a new cycle when the last one is done and a new second began.
        /// </summary>
        private static void RunPhase(double now)
        {
            long second = (long)System.Math.Floor(now);
            int slot = (int)((now - second) * Phases.Count);
            if (slot >= Phases.Count) { slot = Phases.Count - 1; }
            if (nextPhase >= Phases.Count)
            {
                if (second <= cycleSecond) { return; }
                cycleSecond = second;
                nextPhase = 0;
                cycles++;
                rosterMs = double.NaN;
            }
            // Within the cycle's own second a phase waits for its eighth; a cycle left over from an earlier second catches up.
            if (second == cycleSecond && nextPhase > slot) { return; }
            var phase = (Phase)nextPhase;
            nextPhase++;
            if (Phases.Skips(phase, cycles))
            {
                RunLight(phase);
                RunAfter(phase);
                return;
            }
            var run = Phases.Run(phase);
            if (run == null) { RunAfter(phase); return; }
            long begin = Perf.Begin();
            try { run(); }
            catch (System.Exception e) { ModLog.Error($"相位「{Phases.Name(phase)}」", e); }
            finally { Perf.End(Phases.Slot(phase), begin); }
            double ms = (Perf.Begin() - begin) * msPerTick;
            bool warm = Perf.Warm;
            Phases.Ran(phase, ms, now, warm);
            Perf.FrameMark.Note(Phases.Name(phase));
            if (phase == Phase.Roster) { rosterMs = ms; }
            else if (phase == Phase.Solve && !double.IsNaN(rosterMs)) { Perf.FrameMark.Board(rosterMs + ms); }
            RunAfter(phase);
        }

        /// <summary>2.22.10 audit (perf-1): the phase's diagnostic run (the trace's incident log), after its time was taken.</summary>
        private static void RunAfter(Phase phase)
        {
            var after = Phases.After(phase);
            if (after == null) { return; }
            try { after(); }
            catch (System.Exception e) { ModLog.Error($"相位「{Phases.Name(phase)}」之後的診斷", e); }
        }

        /// <summary>2.22.4 review (runtime-3): a deferred phase's light part on a skipped cycle, timed in its slot (not its budget).</summary>
        private static void RunLight(Phase phase)
        {
            var light = Phases.Light(phase);
            if (light == null) { return; }
            long begin = Perf.Begin();
            try { light(); }
            catch (System.Exception e) { ModLog.Error($"相位「{Phases.Name(phase)}」（延後時）", e); }
            finally { Perf.End(Phases.Slot(phase), begin); }
            Perf.FrameMark.Note(Phases.Name(phase));
        }

        /// <summary>
        /// Round start (from Perf's module reset): armed for this round's main sub, the cycle and the counts from zero, the
        /// spread jobs and the phases' figures forgotten, the timer offsets reseeded and the patch clock latched for the round.
        /// </summary>
        internal static void Reset()
        {
            armedSub = Submarine.MainSub;
            armedAt = Timing.TotalTime;
            lastDriven = double.NaN;
            DrivenSince = double.NaN;
            cycleSecond = long.MinValue;
            nextPhase = Phases.Count;
            cycles = 0;
            rosterMs = double.NaN;
            fellBack = false;
            LazyRuns = Fallbacks = 0;
            Phases.Reset();
            Spread.Reset();
            Cadence.NewRound(GameMain.GameSession?.Level?.Seed);
            PatchClock.Latch();
        }
    }
}
