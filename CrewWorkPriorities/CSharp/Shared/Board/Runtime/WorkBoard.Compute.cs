using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The 1 Hz decision step (IMPL 3.1 rev 2): roster, chart, feed and lease sweeps, minds, the clearing of board-solved
    /// kinds, the small crew's sequencer and backlog, the invariants and the round's live check; decisions only, every
    /// callback queued for <see cref="Apply"/>. 2.22.2 (§7.2): the roster part every second, the solve part (clearing,
    /// backlog, invariants) only when <see cref="SolveDue"/> says so. 2.22.4 (K1, §3.6): two halves, the roster (phase 5)
    /// and the solve (phase 6), one after the other on the lazy path.
    /// </summary>
    internal static partial class WorkBoard
    {
        /// <summary>Seconds between two ticks at least (a forced WorldState refresh doesn't tick the board twice).</summary>
        public const double TickGap = 0.9;
        /// <summary>With &lt;Board livecheck="spread"&gt; or "start" the live check runs once this many seconds into the round.</summary>
        public const double LiveCheckAt = 60.0;
        /// <summary>The spread check's job, its ms per frame, and the seconds it may take (59 groups; the dearest takes about 60 ms, in one frame).</summary>
        private const string LiveCheckJob = "自檢";
        private const float LiveCheckMs = 1f;
        private const double LiveCheckFresh = 600.0;
        /// <summary>A tick over this many milliseconds counts against the budget (two in a row skip the sequencer once).</summary>
        public const double TickBudgetMs = 2.0;
        /// <summary>Perf slot of the whole tick.</summary>
        internal const string PerfTick = "工作板";

        /// <summary>When the next tick may run (2.22.10, V1b: Cadence.DueNow, the board is life-critical: no first-run offset).</summary>
        private static ref double nextTick => ref Mine.nextTick;
        /// <summary>A tick is running (the re-entry guard).</summary>
        private static ref bool computing => ref Mine.computing;
        /// <summary>The round's live check during play was queued.</summary>
        private static ref bool liveChecked => ref Mine.liveChecked;
        /// <summary>The round's mode line was said.</summary>
        private static ref bool modeSaid => ref Mine.modeSaid;
        /// <summary>Ticks over budget in a row.</summary>
        private static ref int overBudget => ref Mine.overBudget;
        /// <summary>The sequencer was skipped for the budget (said once a round).</summary>
        private static ref bool budgetSaid => ref Mine.budgetSaid;
        /// <summary>Calls of Compute while it ran (re-entry from a refresh inside the tick).</summary>
        internal static int Reentries { get => Mine.Reentries; private set => Mine.Reentries = value; }
        /// <summary>Ticks during which a bot's objective list changed (the tick must never mutate one).</summary>
        internal static int Mutations { get => Mine.Mutations; private set => Mine.Mutations = value; }
        /// <summary>Ticks this round.</summary>
        internal static int Ticks { get => Mine.Ticks; private set => Mine.Ticks = value; }
        /// <summary>
        /// Ticks over <see cref="TickBudgetMs"/> this round once it has settled (<see cref="SettleSeconds"/>; 2.23.1, before: Perf's
        /// 20 s warm-up, in which 32 of 41 ticks were over it on 12-22 while the whole station's work came onto the board).
        /// </summary>
        internal static int SlowTicks { get => Mine.SlowTicks; private set => Mine.SlowTicks = value; }
        /// <summary>2.23.1: the board's cost is measured from this many seconds into the round (all the work is published, the routes are cached).</summary>
        internal const double SettleSeconds = 120.0;
        /// <summary>2.23.1: the settled ticks that only watched and those that solved, with their stopwatch ticks.</summary>
        private static ref int quietTicks => ref Mine.quietTicks;
        private static ref int solveTicks => ref Mine.solveTicks;
        private static ref long quietTime => ref Mine.quietTime;
        private static ref long solveTime => ref Mine.solveTime;
        /// <summary>This tick's second half solved (else nothing was due).</summary>
        private static ref bool solved => ref Mine.solved;
        /// <summary>2.23.1: the settled ticks without and with a solve, and the average ms of each (0: none).</summary>
        internal static (int Quiet, double QuietMs, int Solves, double SolveMs) SettledCost
        {
            get
            {
                double ms = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                return (quietTicks, quietTicks == 0 ? 0 : quietTime * ms / quietTicks, solveTicks, solveTicks == 0 ? 0 : solveTime * ms / solveTicks);
            }
        }
        /// <summary>The last tick's milliseconds.</summary>
        internal static double LastTickMs { get => Mine.LastTickMs; private set => Mine.LastTickMs = value; }
        /// <summary>2.22.4: this second's roster half ran and its solve half is still to come (phase 6, or right after on the lazy path).</summary>
        private static ref bool solvePending => ref Mine.solvePending;
        /// <summary>2.22.4: the game time of the roster half the pending solve belongs to.</summary>
        private static ref double solveAt => ref Mine.solveAt;
        /// <summary>2.22.4: the current tick's stopwatch ticks so far (roster + solve).</summary>
        private static ref long tickTicks => ref Mine.tickTicks;

        /// <summary>The last clearing's bids (board-solved kinds, and the advisory bids of the sequencer).</summary>
        private static List<BidRow> lastBids => Mine.lastBids;
        /// <summary>The last clearing's grants by key (runner-up for cwp_board why).</summary>
        internal static Dictionary<WorkKey, PlanGrant> LastGrants => Mine.LastGrants;
        /// <summary>The last agenda of the small crew (advisory: who / next).</summary>
        internal static List<AgendaRow> LastAgenda => Mine.LastAgenda;
        /// <summary>The last backlog forecast.</summary>
        internal static List<BacklogRow> LastBacklog => Mine.LastBacklog;
        /// <summary>Objective counts per bot at the tick's start (the mutation check).</summary>
        private static Dictionary<Character, int> objectiveCounts => Mine.objectiveCounts;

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
        /// The roster half of the 1 Hz decision step (2.22.4 K1, phase 5 工作板：名冊; connected last in WorldState.Refreshed
        /// for the lazy path): rate-limited by its own clock (a forced refresh from a console doesn't tick it twice), guarded
        /// against re-entry, no objective or list changed here, no spec callback called. The chart, the live check, the mode
        /// line, then the rows, the sweeps, the minds and the events; the solve half (<see cref="ComputeSolve"/>, phase 6) runs
        /// only after a roster half that got that far.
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
            double now = GameClock.Now;
            if (!Cadence.DueNow(ref nextTick, now, TickGap)) { return; }
            // A tick whose solve half never came (the frame driver stopped between phases) is closed as it stands.
            if (solvePending) { FinishTick(); }
            computing = true;
            tickTicks = 0;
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
                RosterTick(now);
                CountObjectives(before: false);
                solvePending = true;
                solveAt = now;
            }
            catch (Exception e) { Strike(e); }
            finally
            {
                computing = false;
                Perf.End(tickPerf ??= Perf.Of(PerfTick), started);
                tickTicks += Perf.Now() - started;
                if (!solvePending) { FinishTick(); }
            }
        }

        /// <summary>
        /// The solve half of the 1 Hz decision step (2.22.4 K1, phase 6 工作板：求解; right after the roster half on the lazy
        /// path): the solve when one is due (the clearing, the sequencer and backlog, the invariants), then the clean tick.
        /// Runs only after this second's roster half; its time is the same tick's (the board's Perf slot counts one call a tick,
        /// <see cref="LastTickMs"/> is roster + solve).
        /// </summary>
        public static void ComputeSolve()
        {
            if (!solvePending || computing) { return; }
            if (!Config.IsAuthority || !Config.Enabled || !Active)
            {
                // The board stopped between the halves: the roster half was clean, so is the tick.
                computeFailures = 0;
                FinishTick();
                return;
            }
            computing = true;
            long started = Perf.Begin();
            try
            {
                CountObjectives(before: true);
                SolveTick(solveAt);
                CountObjectives(before: false);
                // A clean tick is both halves without an exception (as before the split: three bad ticks in a row strike).
                computeFailures = 0;
            }
            catch (Exception e) { Strike(e); }
            finally
            {
                computing = false;
                Perf.End(tickPerf ??= Perf.Of(PerfTick), started, call: false);
                tickTicks += Perf.Now() - started;
                FinishTick();
            }
        }

        /// <summary>
        /// A half of the tick threw: counted; three in a row hand the whole board to vanilla for the round (2.22.9 D1: not
        /// computed, every lease ended <see cref="EndCause.Isolated"/>).
        /// </summary>
        private static void Strike(Exception e)
        {
            computeFailures++;
            ModLog.Error("工作板", e);
            if (computeFailures >= 3 && !boardStruck)
            {
                boardStruck = true;
                string why = $"{computeFailures} 次，{e.GetType().Name} {e.Message}";
                NoteIsolated(WorkKind.None, why);
                Journal.Problem(Lines.Get("board.isolated", $"整個工作板連續出錯，本回合交給原版：{why}。", ("kind", "整個工作板"), ("why", why)));
                Leases.ReleaseWhere(null, LeaseEnd.Reset, "工作板連續出錯，交給原版", EndCause.Isolated);
            }
        }

        /// <summary>
        /// The tick is over (both halves, or the roster half alone): its milliseconds, the budget count, and on the lazy path
        /// the frame meter's board figure (with the frame driver the figure is phase 5 + phase 6, said by the driver).
        /// </summary>
        private static void FinishTick()
        {
            solvePending = false;
            LastTickMs = tickTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            bool settled = Active && GameClock.Now - WorldState.RoundStart >= SettleSeconds;
            if (settled && solved) { solveTicks++; solveTime += tickTicks; }
            else if (settled) { quietTicks++; quietTime += tickTicks; }
            solved = false;
            tickTicks = 0;
            if (LastTickMs > TickBudgetMs)
            {
                if (settled) { SlowTicks++; }
                overBudget++;
            }
            else { overBudget = 0; }
            if (!FrameDriver.Alive) { Perf.FrameMark.Board(LastTickMs); }
        }

        /// <summary>Steps 1-5 of a tick (the board is active): the rows, the sweeps, the minds, this second's events.</summary>
        private static void RosterTick(double now)
        {
            Ticks++;
            wideDue = true;
            Timed(ref rosterPerf, "工作板：名冊", RefreshRoster);
            // The feed's and the leases' sweeps run the features' presence probes: their own part, so a slow probe is named.
            Timed(ref sweepPerf, "工作板：待辦與租約巡查", () => Sweep(now));
            Timed(ref mindsPerf, "工作板：心智", () => Minds.Tick(now));
            // 2.22.2 (§7.2): the events of this second; the solve half runs only when something it reads moved.
            Timed(ref eventsPerf, "工作板：事件", () => Watch(now));
        }

        /// <summary>Steps 6-8 of a tick: the solve when due (clearing, sequencer and backlog), the invariants, the clean tick.</summary>
        private static void SolveTick(double now)
        {
            if (!SolveDue(now))
            {
                CleanTick();
                return;
            }
            solved = true;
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

        /// <summary>
        /// Step 9: the round's live check during play, once, about a minute in, when &lt;Board livecheck&gt; asks for one (2.26.0: by
        /// default it runs at the round's end only, Outcomes.RoundEnded: in one go it stopped the game for 0.26 to 1.4 s). "spread": a
        /// group at a step beside the other spread jobs; "start", or no frame driver: queued, all at once at a safe point.
        /// </summary>
        private static void ScheduleLiveCheck(double now)
        {
            if (liveChecked || Settings.LiveCheck == "end" || Submarine.MainSub == null || now - WorldState.RoundStart < LiveCheckAt) { return; }
            liveChecked = true;
            if (Settings.LiveCheck == "spread" && Spread.Active) { Spread.Add(LiveCheckJob, () => BoardConsole.CheckSteps(BoardConsole.SayCheck), LiveCheckMs, LiveCheckFresh); }
            else { Defer(null, () => BoardConsole.SayCheck(BoardConsole.CheckAutomatically())); }
        }

        /// <summary>
        /// Counts the managed bots' objectives at a half's start and compares at its end: a change is a mutation from inside the
        /// tick (2.22.4: per half, since the bots' own updates run between phase 5 and phase 6).
        /// </summary>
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
            nextTick = 0.0;
            computing = false;
            solvePending = false;
            solveAt = 0;
            tickTicks = 0;
            liveChecked = false;
            modeSaid = false;
            overBudget = 0;
            budgetSaid = false;
            Reentries = Mutations = Ticks = SlowTicks = quietTicks = solveTicks = 0;
            quietTime = solveTime = 0;
            solved = false;
            LastTickMs = 0;
            lastBids.Clear();
            LastGrants.Clear();
            LastAgenda.Clear();
            LastBacklog.Clear();
            objectiveCounts.Clear();
            ResetBacklog();
            ResetClearing();
            // 2.22.2 (K2): the events, the dead letters and the recorder start again (2.22.9 K1: the shadow appraisal is gone).
            ResetEvents();
            ResetDeadLetters();
            // 2.22.10 (§3.7): the spoken reasons without an id are counted per round.
            WhyWords.Reset();
            ResetRecord();
            ResetBudget();
        }
    }
}
