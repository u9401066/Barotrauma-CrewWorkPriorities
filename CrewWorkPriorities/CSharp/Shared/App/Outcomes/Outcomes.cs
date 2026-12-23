// contract 2.21.1 (base commit), filled by Q1: the three calls are connected by the base (the round start and end hooks in
// CrewWorkPrioritiesPlugin, the 1 Hz tick after WorkBoard.Compute in Wiring); the monitors are in this folder
// (Outcomes.Round.cs, Outcomes.Crew.cs, Outcomes.Clocks.cs, Outcomes.Losses.cs, Outcomes.Orders.cs).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 結果監看 (2.21.1, P1): the round's opening line (version, sub, bots and players, every switch) and its closing report
    /// ("[CWP 回合]" lines and the ASCII "[CWP RESULT] v=… lc_fail=… lost=… exc=… perf_max=…"), the clock-without-a-holder
    /// monitor (1e) and the outcome audit (1f: losses, casualties, orders not followed, duplicated work). Read-only: it
    /// never changes what a bot does; every line names the mechanism that acted (<see cref="Audit.Mechanism"/>).
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>The monitors run at most this often (seconds; a forced WorldState refresh doesn't run them twice).</summary>
        private const double TickGap = 0.9;
        /// <summary>The mechanism name of the monitors' own "看了幾件" counts.</summary>
        private const string Monitor = "結果監看";

        /// <summary>Game seconds of the next tick (2.22.10, R20: <see cref="Cadence.Due"/>; 0 at round start, no offset at 0.9 s).</summary>
        private static ref double nextTick => ref Mine.nextTick;
        /// <summary>
        /// The monitors run at every tick (cheap, and a down or a clock must be sampled each second). 2.22.4 recheck (r2a-5):
        /// close combat too: its windows (A5f 1.5 s, A5h 2-4 s, the unanswered hit 2 s, the shot memory 5 s) assume a look
        /// every second.
        /// </summary>
        private static readonly Action<double> readCrew = ReadCrew, watchClocks = WatchClocks, watchLosses = WatchLosses, watchCloseCombat = WatchCloseCombat;
        /// <summary>
        /// 2.22.4 review (runtime-3, spec-6; §3.6 phase 7 "one monitor per cycle round-robin"): with the frame driver, the
        /// monitors taken in turn, one per tick, so each runs every 4 s (APPROX A27); their own clocks are game seconds, so a
        /// slower look only delays a line. The lazy chain (slicer off, cwp_board legacy) runs them all every second (2.22.3).
        /// </summary>
        private static readonly (string What, Action<double> Run)[] rotated =
        {
            ("命令", WatchOrders), ("重複", WatchDuplicates), ("戰備換裝", WatchGear),
            // 2.22.0: the invariant monitors (I1, I2, I5…; Outcomes.Invariants.cs).
            ("不變式", WatchInvariants),
        };
        /// <summary>The next rotated monitor.</summary>
        private static ref int turn => ref Mine.turn;
        /// <summary>The monitors' perf part (they run inside WorldState's refresh, itself inside a feature's time).</summary>
        private static Perf.Slot perf;

        /// <summary>
        /// The module: its round reset. Also connects what the audit (Foundation) can't know by itself: how to describe a crew
        /// member (leases, orders, objective) for a loss line, and the round report's lines of the roster's verdicts and the
        /// minds' cost (3e; registered here at install rather than from a static setup that may run late or never).
        /// </summary>
        internal static Module Register()
        {
            Audit.Describe = Describe;
            // 2.22.2 (K1): mod safety's messages to the managing clients in the speech language (Texts/Lines/Ops.*.xml).
            ModList.Text = Lines.Get;
            Audit.Report(Audit.Mechanism.Mind, Minds.RoundCost);
            // 2.22.0: the invariant monitors' counts (Outcomes.Invariants.cs).
            Audit.Report(Monitor, InvariantReport);
            // 2.22.2 (C0): one round-report provider per package (each returns "" until its package writes it).
            Audit.Report("紀錄與相容", OpsReport);
            Audit.Report("工作板經濟", EconomyReport);
            Audit.Report("事故", VesselReport);
            Audit.Report("執行器", ActuatorReport);
            // 2.22.4 (C0): one round-report provider per package (each returns "" until its package writes it).
            Audit.Report("效能", FrameReport);
            Audit.Report("船況", ShipModeReport);
            Audit.Report("名冊", BotStateReport);
            Audit.Report("狀態機", MachineReport);
            Audit.Report("事故", HazardReport);
            // 2.22.5 (C0): one round-report provider per package (each returns "" until its package writes it).
            Audit.Report("開放水域", WaterReport);
            Audit.Report("收尾", RecoveryReport);
            Audit.Report("查看", SurveyReport);
            // 2.22.6 (C0): the medical and outside rescue lines (each "" until its package's merge writes it).
            Audit.Report("醫療", CareReport);
            Audit.Report("出艙救援", OutsideReport);
            // 2.22.8 (integrator): the fire, door, reactor, power and dose lines (Outcomes.DamageWork.cs).
            RegisterDamageWork();
            // 2.22.9 (integrator): the surgery, keepaboard, suit-hold and helm no-grant lines (Outcomes.OffVanilla.cs).
            RegisterOffVanilla();
            // 2.22.10 (integrator): the departure recall's line (Outcomes.Consolidation.cs).
            RegisterConsolidation();
            // 2.23.0 (K2): the station's defence (Outcomes.StationDefence.cs).
            Audit.Report("守站", StationDefence.RoundLine);
            // 2.23.1: the sites' joined waypoints.
            Audit.Report("路網", RouteMend.RoundLine);
            return new Module("結果監看")
            {
                Reset = Reset,
            };
        }

        /// <summary>
        /// Once a second, after the work board's tick, in the lazy chain (Wiring: WorldState.Refreshed; the slicer off, a
        /// cwp_board legacy round, or no frame for 2 s): every monitor, as in 2.22.3 (2.22.4 recheck r2a-4), each in its own
        /// try (an audit never breaks a tick). No allocation of its own.
        /// </summary>
        public static void Tick() => Run(rotate: false, all: true);

        /// <summary>
        /// Phase 7 of the frame driver (2.22.4 §3.6): the crew's state, the clock watch (1e, with the breach and fire I1), the
        /// losses and casualties and close combat every time, then one of the others in turn (orders, duplicated work, gear,
        /// the invariants).
        /// </summary>
        public static void Slice() => Run(rotate: true, all: false);

        /// <summary>
        /// 2.22.4 review (runtime-3): what phase 7 still runs on a cycle it is deferred in (Phases.SetLight): the crew, the
        /// clock watch, the losses and close combat, so a down and revive within 5 s is still counted and I1 is not late.
        /// </summary>
        internal static void Core() => Run(rotate: false, all: false);

        /// <summary>
        /// The monitors of one tick: the every-second ones, then (<paramref name="rotate"/>) the next in turn, or
        /// (<paramref name="all"/>) every other one.
        /// </summary>
        private static void Run(bool rotate, bool all)
        {
            if (!Audit.On || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextTick, now, TickGap)) { return; }
            if (!startSaid) { SayStart(force: false); }
            long started = Perf.Begin();
            try
            {
                Guard("名單", readCrew, now);
                Guard("時鐘", watchClocks, now);
                Guard("傷亡", watchLosses, now);
                Guard("近身協同", watchCloseCombat, now);
                if (all)
                {
                    for (int i = 0; i < rotated.Length; i++) { Guard(rotated[i].What, rotated[i].Run, now); }
                    return;
                }
                if (!rotate) { return; }
                var next = rotated[turn];
                turn = (turn + 1) % rotated.Length;
                Guard(next.What, next.Run, now);
            }
            finally { Perf.End(perf ??= Perf.Part("結果監看"), started); }
        }

        /// <summary>Runs one monitor; an exception is ModLog's ("結果監看：…"), the others still run.</summary>
        private static void Guard(string what, Action<double> run, double now)
        {
            try { run(now); }
            catch (Exception e) { ModLog.Error($"結果監看：{what}", e); }
        }

        /// <summary>Runs one round-start step; an exception is ModLog's ("結果監看：…"), the others still run.</summary>
        private static void Guard(string what, Action run)
        {
            try { run(); }
            catch (Exception e) { ModLog.Error($"結果監看：{what}", e); }
        }

        /// <summary>Round start: forgets the monitors' memory.</summary>
        private static void Reset()
        {
            nextTick = 0;
            turn = 0;
            DevTest.ForgetLive();
            ResetCrew();
            ResetClocks();
            ResetLosses();
            ResetOrders();
            ResetCloseCombat();
            ResetInvariants();
        }
    }
}
