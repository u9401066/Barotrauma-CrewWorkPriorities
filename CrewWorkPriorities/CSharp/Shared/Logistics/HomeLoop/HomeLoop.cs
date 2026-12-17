// 2.22.1 P1 home loop: the module, its once-a-second step and the mode (SPEC §3.1). The rest is HomeLoop.Rest.cs, the
// idle-like cleanup and the idle clocks HomeLoop.Idle.cs, cwp_home HomeLoop.Console.cs; the jobs are HomeJobs', the watch
// SubWatch's. The contract's members (Mode, Resting, IdleLike, RestHull, Command) are frozen.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 母港自主 (2.22.1, SPEC §3): docked at our own station, idle time restores stocks. This module keeps the loop's mode
    /// (HomeMode), decides when the crew rests, and answers cwp_home. The jobs themselves are HomeJobs' (published by the
    /// requests, the stock targets and the station's upkeep); the sub watch is SubWatch's.
    /// </summary>
    internal static partial class HomeLoop
    {
        /// <summary>The module: its once-a-second step and its round reset (switches and numbers in &lt;HomeFixes&gt;).</summary>
        internal static Module Register() => new Module("母港自主")
        {
            Tick = Tick,
            Reset = Reset,
        };

        /// <summary>The step runs this often (game seconds).</summary>
        private const double StepEvery = 1.0;
        /// <summary>The busy state holds this long after its last cause (one second of calm doesn't flip the mode back and forth).</summary>
        private const double BusyHold = 5.0;

        /// <summary>When the next step is due.</summary>
        private static double nextStep;
        /// <summary>When the stay began (NaN: not at home).</summary>
        private static double dockedAt = double.NaN;
        /// <summary>When something last made the stay busy (NegativeInfinity: never this stay).</summary>
        private static double busyAt = double.NegativeInfinity;
        /// <summary>What made it busy last (for the mode line).</summary>
        private static string busyWhy = "";

        /// <summary>The loop's mode as of the last step (Away with &lt;HomeFixes loop&gt; off).</summary>
        public static HomeMode Mode { get; private set; } = HomeMode.Away;

        /// <summary>
        /// The stay's own mode as of the last step, whatever &lt;HomeFixes loop&gt; says: the sub watch and the cleanup's idle
        /// rule follow the stay; the jobs and the rest follow <see cref="Mode"/>.
        /// </summary>
        internal static HomeMode Stay { get; private set; } = HomeMode.Away;

        /// <summary>The crew is resting: the backlog has been empty for &lt;HomeFixes restafter&gt; seconds (said once).</summary>
        public static bool Resting { get; private set; }

        /// <summary>The number of this round's stay at home (0: none yet; a new one each time the sub docks at home).</summary>
        internal static int StayNumber { get; private set; }

        /// <summary>Seconds docked at home now (0 when away).</summary>
        internal static double DockedFor(double now) => double.IsNaN(dockedAt) ? 0.0 : Math.Max(0.0, now - dockedAt);

        /// <summary>When the mode last changed (the live check's grace for a mode one step behind the home scope).</summary>
        internal static double ModeAt { get; private set; } = double.NegativeInfinity;

        /// <summary>When the last step ran (NegativeInfinity: none this round).</summary>
        internal static double SteppedAt { get; private set; } = double.NegativeInfinity;

        /// <summary>The per-bot hook: the cleanup and idle samples for this bot, then the crew's step once a second.</summary>
        private static void Tick(AIObjectiveManager manager, Character bot)
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            try { Sample(manager, bot, now); }
            catch (Exception e) { ModLog.Error("HomeLoop.Sample", e); }
            if (now < nextStep) { return; }
            nextStep = now + StepEvery;
            try { Step(now); }
            catch (Exception e) { ModLog.Error("HomeLoop.Step", e); }
        }

        /// <summary>The crew's second: the stay and the mode (a line on each change), the jobs, the watch, the rest, the idle clocks.</summary>
        private static void Step(double now)
        {
            SteppedAt = now;
            bool home = HomeScope.Station != null && HomeScope.IsHome(HomeScope.Station);
            if (home && double.IsNaN(dockedAt))
            {
                dockedAt = now;
                StayNumber++;
                busyAt = double.NegativeInfinity;
                StayBegins();
            }
            else if (!home) { dockedAt = double.NaN; }
            bool leaving = HomeScope.Recall || HomeScope.LeavingSoon;
            bool busy = home && !leaving && Busy(now);
            Stay = HomeModes.Decide(home, leaving, busy, DockedFor(now), Fixes.HomeSettle.Value);
            var mode = Fixes.DockedLoop.On ? Stay : HomeMode.Away;
            if (mode != Mode)
            {
                var old = Mode;
                Mode = mode;
                ModeAt = now;
                ModeChanged(old, mode, now);
            }
            // <HomeFixes loop="false"> (or a legacy round) mid-round: nothing of the loop's stays on the board (2.22.0).
            if (!Fixes.DockedLoop.On && HomeJobs.All.Count > 0) { HomeJobs.WithdrawWhere(_ => true, "家裡的工作關了"); }
            HomeJobs.Step(Mode);
            SubWatch.Step(Stay, now);
            StepRest(now);
            StepIdle(now);
        }

        /// <summary>
        /// The sub or the station needs hands (SPEC §3.1): the home scope's own test (damage control's crisis, boarders, a
        /// fire aboard), trouble where people are in the station, intruders in the station, or a Life task open on the board
        /// (a patient). Held <see cref="BusyHold"/> s after its last cause.
        /// </summary>
        private static bool Busy(double now)
        {
            string why = BusyCause();
            if (why != null)
            {
                busyAt = now;
                busyWhy = why;
            }
            return now - busyAt < BusyHold;
        }

        /// <summary>What makes the stay busy now, in words (null: nothing).</summary>
        private static string BusyCause()
        {
            if (HomeScope.SubNeedsHands()) { return "船上需要人手"; }
            if (DamageControl.StationLevelNow >= 2) { return "哨站有人的地方出狀況"; }
            if (HomeScope.StationIntruders.Count > 0) { return "哨站有入侵者"; }
            foreach (var entry in WorkFeed.Live())
            {
                if (entry.Offer.Class == WorkClass.Life && !entry.Offer.Advisory) { return $"有救命的事：{entry.Offer.Label}"; }
            }
            return null;
        }

        /// <summary>
        /// A mode change: one "[CWP 母港]" line; leaving withdraws the station's jobs (「要出港了」), away the Restock jobs (the
        /// jobs' step does it too; here at once, so nothing is granted in between).
        /// </summary>
        private static void ModeChanged(HomeMode old, HomeMode mode, double now)
        {
            string why = mode switch
            {
                HomeMode.Busy => busyWhy,
                HomeMode.Settling => $"停靠 {HomeScope.StationName(HomeScope.Station)}，{Fixes.HomeSettle.Value:0} 秒後開始做家裡的事",
                HomeMode.Docked => $"待辦：{HomeBacklog.Words()}",
                HomeMode.Leaving => "出航召回，哨站的工作收工",
                _ => "家裡的工作收起來（送給玩家的照送）",
            };
            // Arriving, leaving and going are always printed; a spell of trouble and its end follow <Board log> (they can come often).
            bool spell = old == HomeMode.Busy || mode == HomeMode.Busy;
            Journal.Note(Audit.Mechanism.HomePort, $"{HomeModes.Words(old)} → {HomeModes.Words(mode)}（{why}）", always: !spell);
            if (mode == HomeMode.Leaving) { HomeJobs.WithdrawWhere(j => j.Place == HomePlace.Station, "要出港了"); }
            else if (mode == HomeMode.Away) { HomeJobs.WithdrawWhere(j => j.Offer.Key.Kind == WorkKind.Restock, "離港了"); }
        }

        /// <summary>Round start: away, not resting, no jobs, no watch, no samples; the home jobs registered with the backlog.</summary>
        private static void Reset()
        {
            Mode = Stay = HomeMode.Away;
            Resting = false;
            nextStep = 0;
            dockedAt = double.NaN;
            busyAt = double.NegativeInfinity;
            busyWhy = "";
            StayNumber = 0;
            ModeAt = SteppedAt = double.NegativeInfinity;
            HomeJobs.Reset();
            SubWatch.Reset();
            ResetRest();
            ResetIdle();
            HomeBacklog.Register("家裡的工作", () => HomeJobs.All.Count);
        }
    }
}
