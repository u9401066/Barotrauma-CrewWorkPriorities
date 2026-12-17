// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.4). Owner after fan-out: K2 (fills the terms from the game's hazards;
// App/RiskSources.cs connects the feature inputs). Frozen: RiskOf (K4's Actuator.Watch, the risk abort of §4.7) and Route.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The hazards a rescuer meets (2.22.2 §4.4): per hull on a route and at the site, the risk terms (pressure, drowning, low
    /// air, fire, radiation, hostiles, firing lanes). The game side of <see cref="Risk"/>. C0 stubs: no risk (as the base).
    /// </summary>
    internal static class HazardMap
    {
        /// <summary>The risk terms for <paramref name="bot"/> walking to <paramref name="toHull"/> and working there <paramref name="workSeconds"/>. C0 stub: none.</summary>
        public static RiskParts Route(Character bot, int toHull, float workSeconds) => default;

        /// <summary>The risk now of the rest of a lease's route and its site (the abort of §4.7). C0 stub: none.</summary>
        public static RiskParts RiskOf(Character bot, BoardLease lease) => default;
    }
}
