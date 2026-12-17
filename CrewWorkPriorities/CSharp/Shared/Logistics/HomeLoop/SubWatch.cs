// contract 2.22.1 (base commit). Owner after fan-out: P1 home loop (fills the Keep offer, its spec's callbacks and the
// watcher; the public members are frozen).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 留船值班 (SPEC §4): while docked at home one bot holds the Keep lease, a tether aboard the sub (the reactor, fires,
    /// leaks); the station gate then lets everyone else work in the station. A reactor warden tethered aboard counts as the
    /// watch (one tether per bot), so no Keep offer is published then.
    /// </summary>
    internal static class SubWatch
    {
        /// <summary>The bot on watch now (the Keep lease's holder, or the warden standing in for it; null: none).</summary>
        public static Character Watcher => null;

        /// <summary>The bot is the sub watch.</summary>
        public static bool IsWatch(Character bot) => bot != null && bot == Watcher;

        /// <summary>
        /// A watch is held aboard: the station gate (HomeScope.MayStaff) keeps no further bot back for the sub. Contract
        /// stub: false, so &lt;Home subwatch&gt; applies as in 2.22.0.
        /// </summary>
        public static bool Held => false;

        /// <summary>
        /// The Keep kind's spec (registered in BoardKinds.Connect; board-solved, a tether), in force while &lt;HomeFixes watch&gt;
        /// is on. Contract: the callbacks are P1's to fill; with nothing published they never run.
        /// </summary>
        public static KindSpec KeepSpec() => new KindSpec(WorkKind.Keep)
        {
            Solver = KindSolver.Board,
            When = () => Fixes.HomeWatch.On,
        };
    }
}
