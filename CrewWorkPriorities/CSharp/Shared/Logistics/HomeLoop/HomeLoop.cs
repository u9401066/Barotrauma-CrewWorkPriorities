// contract 2.22.1 (base commit). Owner after fan-out: P1 home loop (fills the mode, the rest and the console; the members
// below are frozen, more may be added). No behaviour yet: the mode stays Away and nothing reads IdleLike as true.
using Barotrauma;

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
            Reset = Reset,
        };

        /// <summary>The loop's mode as of the last step (Away until P1 fills the step).</summary>
        public static HomeMode Mode { get; private set; } = HomeMode.Away;

        /// <summary>The crew is resting: the backlog has been empty for &lt;HomeFixes restafter&gt; seconds (said once).</summary>
        public static bool Resting { get; private set; }

        /// <summary>
        /// While docked, an objective that only looks busy (vanilla's cleanup spinning on refused items) counts as idle for
        /// the roster's free test (wired into Roster.IdleLike in App/RosterClaims.cs). Contract stub: false.
        /// </summary>
        public static bool IdleLike(AIObjective objective) => false;

        /// <summary>
        /// The rest room for a free bot's idle while resting (TaskSpawner.ApplyIdle pins idle there; null: no rest, the
        /// profile's idle). Contract stub: null.
        /// </summary>
        public static Hull RestHull(Character bot) => null;

        /// <summary>cwp_home: the home port's state (mode, watch, backlog, requests, stock gaps, station); "bring …" for the host. Contract stub.</summary>
        public static string Command(string args) => "[CWP 母港] 2.22.1 母港自主還在建置中（目前沒有內容）";

        /// <summary>Round start: away, not resting.</summary>
        private static void Reset()
        {
            Mode = HomeMode.Away;
            Resting = false;
        }
    }
}
