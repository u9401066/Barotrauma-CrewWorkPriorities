// contract 2.22.1 (base commit). Owner after fan-out: P4 station (fills the station's spares, the surplus, the tidying, the
// cleanup filter, the departure hand-off and the docked summary; the public members are frozen).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 哨站管理 (2.22.1, SPEC §7, §8): our own station kept ready while docked: its machines' spares by machine count and
    /// this stay's use (C9), the sub's surplus moved in (D6), its storage homes tidy, vanilla's cleanup kept from spinning
    /// on what CWP refuses, the station jobs ended on the departure recall, and the docked summary line.
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>The module: its step and round reset (switches and numbers in &lt;HomeFixes&gt;).</summary>
        internal static Module Register() => new Module("哨站管理")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
        };

        /// <summary>The spares, surplus and tidy scans run this often (game seconds); the rest of the step once a second.</summary>
        private const double ScanEvery = 5.0;
        private static ref double nextStep => ref Mine.nextStep;
        private static ref double nextScan => ref Mine.nextScan;

        /// <summary>
        /// The docked summary (SPEC §8.4): "[CWP 母港] 停靠 12 分｜值班 Brady｜做完：…｜還缺：…｜要你決定：…｜要求 …". "" while
        /// the sub isn't docked at our station, and with &lt;HomeFixes summary="false"&gt; (2.22.0 has none).
        /// </summary>
        public static string Summary() => Fixes.DockSummary.On ? SummaryLine(full: true) : "";

        /// <summary>
        /// Station work known but not on the board yet (spare items still short, surplus items, loose station items beyond
        /// the offers) for the backlog's "哨站"; the offered ones count as home jobs ("家裡的工作"), not twice.
        /// </summary>
        public static int Open => pendingSpares + pendingSurplus + pendingTidy;

        /// <summary>Round start: forgets the carries, this stay's use and the summary's state; registers the backlog source.</summary>
        private static void Reset()
        {
            nextStep = nextScan = 0;
            ResetCarries();
            ResetSpares();
            ResetSurplus();
            ResetTidy();
            ResetLeaving();
            ResetStay();
            HomeBacklog.Register("哨站", () => Open);
        }

        /// <summary>Once a second: the stay, the carries, the departure; every few seconds the scans that offer jobs while docked.</summary>
        private static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextStep, now, 1.0)) { return; }
            try
            {
                StepStay(now);
                StepCarries(now);
                StepLeaving(now);
                if (!Cadence.Due(ref nextScan, now, ScanEvery)) { return; }
                bool docked = HomeScope.Joined && HomeLoop.Mode == HomeMode.Docked;
                StepSpares(docked, now);
                StepSurplus(docked, now);
                StepTidy(docked, now);
            }
            catch (Exception e) { ModLog.Error("Harbor.Update", e); }
        }
    }
}
