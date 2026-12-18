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

        /// <summary>Game seconds of the last tick.</summary>
        private static double lastTick = double.NegativeInfinity;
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
            Audit.Report(Audit.Mechanism.Roster, Roster.VerdictReport);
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
            Audit.Report("損管舊路徑", OldPathMeter.RoundLine);
            return new Module("結果監看")
            {
                Reset = Reset,
            };
        }

        /// <summary>
        /// Once a second, after the work board's tick (Wiring: WorldState.Refreshed): the crew's state, the clock watch (1e),
        /// the losses and casualties, the orders and the duplicated work (1f), each in its own try (an audit never breaks a tick).
        /// </summary>
        public static void Tick()
        {
            if (!Audit.On || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = Timing.TotalTime;
            if (now - lastTick < TickGap) { return; }
            lastTick = now;
            if (!startSaid) { SayStart(force: false); }
            long started = Perf.Begin();
            try
            {
                Guard("名單", () => ReadCrew(now));
                Guard("時鐘", () => WatchClocks(now));
                Guard("傷亡", () => WatchLosses(now));
                Guard("命令", () => WatchOrders(now));
                Guard("重複", () => WatchDuplicates(now));
                Guard("近身協同", () => WatchCloseCombat(now));
                Guard("戰備換裝", () => WatchGear(now));
                // 2.22.0: the invariant monitors (I1, I2, I5; Outcomes.Invariants.cs).
                Guard("不變式", () => WatchInvariants(now));
            }
            finally { Perf.End(perf ??= Perf.Part("結果監看"), started); }
        }

        /// <summary>Runs one monitor; an exception is ModLog's ("結果監看：…"), the others still run.</summary>
        private static void Guard(string what, Action run)
        {
            try { run(); }
            catch (Exception e) { ModLog.Error($"結果監看：{what}", e); }
        }

        /// <summary>Round start: forgets the monitors' memory.</summary>
        private static void Reset()
        {
            lastTick = double.NegativeInfinity;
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
