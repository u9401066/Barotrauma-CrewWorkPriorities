// contract 2.22.1 (base commit). Owner after fan-out: P1 home loop. Its switches and numbers on <HomeFixes> in priorities.xml
// (written by the base with its note; the owner keeps its attributes' lines of the note). cwp_board legacy turns every
// switch off for the round (Fixes.LegacyRound).
namespace CrewWorkPriorities
{
    /// <summary>&lt;HomeFixes&gt; (2.22.1 母港自主, SPEC §9): the home loop, the sub watch and the rest. On by default; "false" is 2.22.0.</summary>
    internal static partial class Fixes
    {
        /// <summary>loop (P1): docked at home, idle bots take home jobs from the board by value (the backlog) instead of wandering.</summary>
        public static readonly Switch DockedLoop = Add("HomeFixes", "loop", true, "停靠時照價值做家裡的事");
        /// <summary>watch (P1): one bot stays aboard the sub as the watch while docked (reactor, fires, leaks); the others may work in the station.</summary>
        public static readonly Switch HomeWatch = Add("HomeFixes", "watch", true, "一個人留船值班");
        /// <summary>rest (P1): nothing left on the home backlog: one line, then the free bots rest aboard instead of wandering.</summary>
        public static readonly Switch HomeRest = Add("HomeFixes", "rest", true, "做完說一次就休息");
        /// <summary>settle (P1): seconds docked before the home loop starts (the bots spawn in the station at round start).</summary>
        public static readonly Number HomeSettle = AddNumber("HomeFixes", "settle", 20f, 0f, 300f);
        /// <summary>busyabove (P1): a bot doing something ranked above this is not free for home jobs (vanilla's cleanup and idle never count).</summary>
        public static readonly Number HomeBusyAbove = AddNumber("HomeFixes", "busyabove", 30f, 5f, 55f);
        /// <summary>jobpriority (P1): the priority a home job's objective runs at (under the upkeep round's 28 and the refuel's 30).</summary>
        public static readonly Number HomeJobPriority = AddNumber("HomeFixes", "jobpriority", 24f, 5f, 55f);
        /// <summary>restafter (P1): seconds with an empty backlog before the crew rests.</summary>
        public static readonly Number HomeRestAfter = AddNumber("HomeFixes", "restafter", 30f, 0f, 600f);

        /// <summary>
        /// playercare (hotfix 2.22.6.1, H3): a player patient in our station is not held back by &lt;Home stationhands&gt;'s cap
        /// (the tether, the sub watch and the recall still hold). Off: 2.22.6.
        /// </summary>
        public static readonly Switch HomePlayerCare = Add("HomeFixes", "playercare", true, "哨站玩家傷患不受人手上限");
    }
}
