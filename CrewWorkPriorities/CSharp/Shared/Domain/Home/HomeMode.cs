// contract 2.22.1 (base commit). Owner after fan-out: P1 home loop. Pure: BCL only, no game type, no clock (the time is a
// parameter).
namespace CrewWorkPriorities
{
    /// <summary>Where the home port's work loop stands (2.22.1 母港自主, SPEC §3).</summary>
    internal enum HomeMode
    {
        /// <summary>Not docked at our own station (or the home scope is off): the loop does nothing.</summary>
        Away = 0,
        /// <summary>Docked, but for less than &lt;HomeFixes settle&gt; seconds (round start, the bots still spawning in the station).</summary>
        Settling,
        /// <summary>Docked and quiet: the backlog is worked by value.</summary>
        Docked,
        /// <summary>Docked, but the sub or the station needs hands (a fire, a leak, a patient, a fight): no new home job is offered.</summary>
        Busy,
        /// <summary>The departure recall is on (a player at the helm): station-side jobs end, everyone goes aboard.</summary>
        Leaving,
    }

    /// <summary>The loop's mode from plain facts, and the rest rule (SPEC §3.1, §3.4).</summary>
    internal static class HomeModes
    {
        /// <summary>
        /// The mode: away unless at home; leaving beats everything while at home; busy beats settling and docked; settling
        /// until <paramref name="settle"/> seconds have passed since docking (or the round started docked).
        /// </summary>
        public static HomeMode Decide(bool atHome, bool leaving, bool busy, double dockedFor, double settle)
        {
            if (!atHome) { return HomeMode.Away; }
            if (leaving) { return HomeMode.Leaving; }
            if (busy) { return HomeMode.Busy; }
            return dockedFor < settle ? HomeMode.Settling : HomeMode.Docked;
        }

        /// <summary>
        /// The crew rests: docked, nothing on the home backlog (no open home offer, no errand feature with work left) for
        /// <paramref name="restAfter"/> seconds. A new job ends the rest at once.
        /// </summary>
        public static bool Rests(HomeMode mode, int backlog, double emptyFor, double restAfter) =>
            mode == HomeMode.Docked && backlog <= 0 && emptyFor >= restAfter;

        /// <summary>The mode's words for the console and the docked summary.</summary>
        public static string Words(HomeMode mode) => mode switch
        {
            HomeMode.Settling => "剛靠港",
            HomeMode.Docked => "停靠中",
            HomeMode.Busy => "有狀況",
            HomeMode.Leaving => "準備出港",
            _ => "不在家",
        };
    }
}
