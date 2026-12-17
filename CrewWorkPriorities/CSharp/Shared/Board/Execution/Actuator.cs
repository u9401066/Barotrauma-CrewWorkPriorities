// contract 2.22.2 C0 (SPEC-2.22.2.md §2.7, ADDENDUM §4.7). Owner after fan-out: K4 (writes the bodies). The signatures are
// frozen; WorkBoard.Apply (K2) calls Start, Wiring (integrator) calls Watch once a second after the board's tick.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The executor's actuator (SPEC-2.22.2 §2.7): starts a granted lease's objective from its kind's <see cref="Actuation"/>,
    /// watches it once a second (done, unreachable, stalled, revoked, the risk abort of §4.7) and ends the lease with a cause.
    /// C0 stubs: nothing is actuated, so every kind keeps its OnGrant path.
    /// </summary>
    internal static class Actuator
    {
        /// <summary>
        /// Starts the lease's actuation when its kind has an Act and Act gives one; true: started (the kind's OnGrant is not
        /// run). C0 stub: never.
        /// </summary>
        public static bool Start(BoardLease lease, AIObjectiveManager manager) => false;

        /// <summary>Once a second: classifies each actuated lease's state and ends the finished, stuck or too dangerous ones. C0 stub: none.</summary>
        public static void Watch(double now) { }

        /// <summary>The objective is one the actuator started (for Executor.CwpOwned). C0 stub: none.</summary>
        public static bool Owns(AIObjective objective) => false;

        /// <summary>The module: the round reset of the actuator and the failure memory.</summary>
        internal static Module Register() => new Module("執行器")
        {
            Reset = () => { Reset(); FailMemory.Reset(); },
        };

        /// <summary>Round start: forgets every run. C0 stub: nothing to forget.</summary>
        public static void Reset() { }
    }
}
