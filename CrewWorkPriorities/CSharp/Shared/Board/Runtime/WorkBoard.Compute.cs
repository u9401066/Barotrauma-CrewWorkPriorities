using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The 1 Hz decision step (IMPL 3.1 rev 2): roster, chart, feed and lease sweeps, minds, the clearing of board-solved
    /// kinds, the small crew's sequencer and backlog, the invariants and the round's live check; decisions only, every
    /// callback queued for <see cref="Apply"/>. 2.22.2 (§7.2): the roster part every second, the solve part (clearing,
    /// backlog, invariants) only when <see cref="SolveDue"/> says so.
    /// </summary>
    internal static partial class WorkBoard
    {
        /// <summary>Seconds between two ticks at least (a forced WorldState refresh doesn't tick the board twice).</summary>
        public const double TickGap = 0.9;
        /// <summary>The live check runs once this many seconds into the round.</summary>
        public const double LiveCheckAt = 60.0;
        /// <summary>A tick over this many milliseconds counts against the budget (two in a row skip the sequencer once).</summary>
        public const double TickBudgetMs = 2.0;
        /// <summary>Perf slot of the whole tick.</summary>
        internal const string PerfTick = "工作板";

        /// <summary>When the last tick ran.</summary>
        private static double lastTick = double.NegativeInfinity;
        /// <summary>A tick is running (the re-entry guard).</summary>
        private static bool computing;
        /// <summary>The round's live check was queued.</summary>
        private static bool liveChecked;
        /// <summary>The round's mode line was said.</summary>
        private static bool modeSaid;
        /// <summary>Ticks over budget in a row.</summary>
        private static int overBudget;
        /// <summary>The sequencer was skipped for the budget (said once a round).</summary>
        private static bool budgetSaid;
        /// <summary>Calls of Compute while it ran (re-entry from a refresh inside the tick).</summary>
        internal static int Reentries { get; private set; }
        /// <summary>Ticks during which a bot's objective list changed (the tick must never mutate one).</summary>
        internal static int Mutations { get; private set; }
        /// <summary>Ticks this round.</summary>
        internal static int Ticks { get; private set; }
        /// <summary>
        /// Ticks over <see cref="TickBudgetMs"/> this round once Perf's warm-up is over (the same span as the tick's Perf slot:
        /// the round's first tick builds the chart and runs the board's code for the first time, 61 ms in the 2.21.3 run).
        /// </summary>
        internal static int SlowTicks { get; private set; }
        /// <summary>The last tick's milliseconds.</summary>
        internal static double LastTickMs { get; private set; }

        /// <summary>The last clearing's bids (board-solved kinds, and the advisory bids of the sequencer).</summary>
        private static readonly List<BidRow> lastBids = new List<BidRow>();
        /// <summary>The last clearing's grants by key (runner-up for cwp_board why).</summary>
        internal static readonly Dictionary<WorkKey, PlanGrant> LastGrants = new Dictionary<WorkKey, PlanGrant>();
        /// <summary>The last agenda of the small crew (advisory: who / next).</summary>
        internal static readonly List<AgendaRow> LastAgenda = new List<AgendaRow>();
        /// <summary>The last backlog forecast.</summary>
        internal static readonly List<BacklogRow> LastBacklog = new List<BacklogRow>();
        /// <summary>Objective counts per bot at the tick's start (the mutation check).</summary>
        private static readonly Dictionary<Character, int> objectiveCounts = new Dictionary<Character, int>();

        /// <summary>The last clearing's bids.</summary>
        internal static IReadOnlyList<BidRow> LastBids => lastBids;

        /// <summary>Perf sub-slots.</summary>
        private static Perf.Slot tickPerf, rosterPerf, chartPerf, mindsPerf, solvePerf, sweepPerf, invariantsPerf, eventsPerf;

        /// <summary>
        /// The 1 Hz decision step for the lazy path (2.22.4 §4.3): <see cref="ComputeRoster"/> then <see cref="ComputeSolve"/>.
        /// </summary>
        public static void Compute()
        {
            ComputeRoster();
            ComputeSolve();
        }

        /// <summary>
        /// 2.22.4 C0 contract: the solve half of the tick (phase 6: solve-due, clearing and backlog, invariants, clean tick).
        /// C0: nothing, the whole tick still runs in <see cref="ComputeRoster"/>; K1 moves the solve part here.
        /// </summary>
        public static void ComputeSolve()
        {
        }

        /// <summary>
        /// The 1 Hz decision step, connected last in WorldState.Refreshed (after Dispatch.Refresh): rate-limited by its own
        /// clock (a forced refresh from a console doesn't tick it twice), guarded against re-entry, no objective or list
        /// changed here, no spec callback called. 2.22.4 C0: the whole tick (K1 splits it into roster and solve, phase 5 and 6).
        /// </summary>
        public static void ComputeRoster()
        {
            if (!Config.IsAuthority) { return; }
            if (!Config.Enabled)
            {
                // CWP switched off mid-round: no lease or task outlives it (the callbacks still run at Heartbeat's Apply).
                if (!computing && Leases.Count > 0) { Leases.ReleaseWhere(null, LeaseEnd.Reset, "CWP 停用"); }
                if (!computing && WorkFeed.Count > 0) { WorkFeed.Reset(); }
                return;
            }
            if (computing) { Reentries++; return; }
            double now = Timing.TotalTime;
            if (now - lastTick < TickGap) { return; }
            lastTick = now;
            computing = true;
            long started = Perf.Begin();
            try
            {
                // The chart serves 2.21's features whatever the board's mode (the CPR runner's trips, the warden's walk).
                Timed(ref chartPerf, "工作板：海圖", HullChart.Refresh);
                ScheduleLiveCheck(now);
                if (!modeSaid && Submarine.MainSub != null)
                {
                    modeSaid = true;
                    Journal.Note(Journal.Board, "模式：" + ModeLine(), always: true);
                }
                if (!Active)
                {
                    // Switched off by a settings reload (cwp_board off and the strikes release at once): nothing stays held.
                    if (Leases.Count > 0) { Leases.ReleaseWhere(null, LeaseEnd.Reset, "工作板沒開"); }
                    if (WorkFeed.Count > 0) { WorkFeed.Reset(); }
                    return;
                }
                CountObjectives(before: true);
                Tick(now);
                CountObjectives(before: false);
                computeFailures = 0;
            }
            catch (Exception e)
            {
                computeFailures++;
                ModLog.Error("工作板", e);
                if (computeFailures >= 3 && !boardStruck)
                {
                    boardStruck = true;
                    Journal.Problem($"連續 {computeFailures} 次出錯，本回合改為影子模式（照 2.20.7）：{e.GetType().Name} {e.Message}");
                    Leases.ReleaseWhere(null, LeaseEnd.Reset, "工作板連續出錯，改回 2.20.7");
                }
            }
            finally
            {
                computing = false;
                Perf.End(tickPerf ??= Perf.Of(PerfTick), started);
                LastTickMs = (Perf.Begin() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (LastTickMs > TickBudgetMs)
                {
                    if (Perf.Warm) { SlowTicks++; }
                    overBudget++;
                }
                else { overBudget = 0; }
            }
        }

        /// <summary>Steps 1-8 of a tick (the board is active).</summary>
        private static void Tick(double now)
        {
            Ticks++;
            wideDue = true;
            Timed(ref rosterPerf, "工作板：名冊", RefreshRoster);
            // The feed's and the leases' sweeps run the features' presence probes: their own part, so a slow probe is named.
            Timed(ref sweepPerf, "工作板：待辦與租約巡查", () => Sweep(now));
            Timed(ref mindsPerf, "工作板：心智", () => Minds.Tick(now));
            // 2.22.2 (§7.2): the events of this second, then the solve only when something it reads moved.
            Timed(ref eventsPerf, "工作板：事件", () => Watch(now));
            if (!SolveDue(now))
            {
                CleanTick();
                return;
            }
            long solve = Perf.Begin();
            try
            {
                Clear(now);
                if (overBudget >= 2)
                {
                    if (!budgetSaid) { budgetSaid = true; Journal.Note(Journal.Board, $"工作板一次超過 {TickBudgetMs:0} 毫秒兩次，這一秒先不排順序（只說一次）"); }
                    overBudget = 0;
                }
                else { Backlog(now); }
            }
            finally { Perf.End(solvePerf ??= Perf.Part("工作板：求解"), solve); }
            Timed(ref invariantsPerf, "工作板：不變量", Invariants);
            CleanTick();
        }

        /// <summary>Steps 2-4: the feed's expiry, the leases of kinds no longer on, the leases' presence, the executor's leftovers.</summary>
        private static void Sweep(double now)
        {
            WorkFeed.Sweep(now);
            // A kind switched off or to shadow by a settings reload keeps no lease (the console's switch releases at once).
            Leases.ReleaseWhere(l => !IsOn(l.Kind), LeaseEnd.Reset, "這種工作現在不歸工作板");
            Leases.Sweep(now);
            Executor.Prune();
        }

        /// <summary>Step 1: the rows (Roster.Refresh re-reads the players first: rows read what they do).</summary>
        private static void RefreshRoster() => Roster.Refresh();

        /// <summary>Step 8: the production self-check, one red line per distinct text per round.</summary>
        private static void Invariants()
        {
            foreach (var p in BoardInvariants.Check(Snapshot())) { Journal.Problem($"不變量：{p}"); }
        }

        /// <summary>Step 9: the round's live check once, about a minute in (queued: it runs at a safe point and prints its line).</summary>
        private static void ScheduleLiveCheck(double now)
        {
            if (liveChecked || Submarine.MainSub == null || now - WorldState.RoundStart < LiveCheckAt) { return; }
            liveChecked = true;
            Defer(null, () =>
            {
                string line = BoardConsole.CheckAutomatically();
                Journal.Line(line, bad: line != null && !line.Contains("失敗 0"));
            });
        }

        /// <summary>Counts the managed bots' objectives at the tick's start and compares at its end: a change is a mutation from inside the tick.</summary>
        private static void CountObjectives(bool before)
        {
            if (before) { objectiveCounts.Clear(); }
            bool changed = false;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || (c.AIController as HumanAIController)?.ObjectiveManager is not AIObjectiveManager m) { continue; }
                int n = m.Objectives.Count + m.CurrentOrders.Count;
                if (before) { objectiveCounts[c] = n; }
                else if (objectiveCounts.TryGetValue(c, out int was) && was != n) { changed = true; }
            }
            if (!before && changed)
            {
                Mutations++;
                Journal.Problem("工作板的決策步驟改到了 bot 的工作清單（應該只在套用時改）");
            }
        }

        /// <summary>Runs a step under its Perf sub-slot.</summary>
        private static void Timed(ref Perf.Slot slot, string name, Action step)
        {
            long t = Perf.Begin();
            try { step(); }
            finally { Perf.End(slot ??= (name == PerfTick ? Perf.Of(name) : Perf.Part(name)), t); }
        }

        /// <summary>Forgets the tick's state (round start).</summary>
        private static void ResetTick()
        {
            lastTick = double.NegativeInfinity;
            computing = false;
            liveChecked = false;
            modeSaid = false;
            overBudget = 0;
            budgetSaid = false;
            Reentries = Mutations = Ticks = SlowTicks = 0;
            LastTickMs = 0;
            lastBids.Clear();
            LastGrants.Clear();
            LastAgenda.Clear();
            LastBacklog.Clear();
            objectiveCounts.Clear();
            ResetBacklog();
            ResetClearing();
            // 2.22.2 (K2): the events, the dead letters, the recorder and the shadow appraisal start again.
            ResetEvents();
            ResetDeadLetters();
            ResetRecord();
            ResetShadow();
        }
    }
}
