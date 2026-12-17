// contract 2.22.1 (base commit). Owner after fan-out: P1 home loop (fills both Check bodies; registered in
// Outcomes.Invariants.cs by the base).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The home loop's invariants: I9 (no idle bot while the home backlog has work) and I10 (a watch aboard while docked).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// I9 在家不閒 (SPEC §10): docked and not resting, a managed bot free by the roster's test for more than 60 s while
        /// the home backlog has work it may do (not the watch, not tethered, the station gate allowing). One line per bot
        /// per stay. Contract stub: looks at nothing.
        /// </summary>
        private sealed class HomeIdleMonitor : InvariantMonitor
        {
            /// <summary>"I9".</summary>
            public override string Id => "I9";

            /// <summary>"在家不閒".</summary>
            public override string Words => "在家不閒";

            /// <summary>Contract stub: 0.</summary>
            public override int Check(double now, List<Violation> into) => 0;
        }

        /// <summary>
        /// I10 留船值班 (SPEC §10): docked past settle with the watch switch on and at least two managed bots, nobody aboard
        /// holds the Keep lease (or the warden's tether) for more than 30 s. Contract stub: looks at nothing.
        /// </summary>
        private sealed class SubWatchMonitor : InvariantMonitor
        {
            /// <summary>"I10".</summary>
            public override string Id => "I10";

            /// <summary>"留船值班".</summary>
            public override string Words => "留船值班";

            /// <summary>Contract stub: 0.</summary>
            public override int Check(double now, List<Violation> into) => 0;
        }
    }
}
