// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills both Check bodies; registered in
// Outcomes.Invariants.cs by the base).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The players' requests' invariants: I11 (every request answered) and I12 (no bot takes a player's thing).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// I11 有求必應 (SPEC §10): every parsed request got a reply within 3 s, and within 120 s a bot holds its Deliver
        /// lease, it was delivered, or the reply said why not. Contract stub: looks at nothing.
        /// </summary>
        private sealed class RequestAnsweredMonitor : InvariantMonitor
        {
            /// <summary>"I11".</summary>
            public override string Id => "I11";

            /// <summary>"有求必應".</summary>
            public override string Words => "有求必應";

            /// <summary>Contract stub: 0.</summary>
            public override int Check(double now, List<Violation> into) => 0;
        }

        /// <summary>
        /// I12 不拿玩家的東西 (SPEC §10): a bot picked up an item TakeGate would refuse now (a player's, one a player has open,
        /// moved or made within playerhold, a resident's), from the pick-up record. Contract stub: looks at nothing.
        /// </summary>
        private sealed class PlayerThingsMonitor : InvariantMonitor
        {
            /// <summary>"I12".</summary>
            public override string Id => "I12";

            /// <summary>"不拿玩家的東西".</summary>
            public override string Words => "不拿玩家的東西";

            /// <summary>Contract stub: 0.</summary>
            public override int Check(double now, List<Violation> into) => 0;
        }
    }
}
