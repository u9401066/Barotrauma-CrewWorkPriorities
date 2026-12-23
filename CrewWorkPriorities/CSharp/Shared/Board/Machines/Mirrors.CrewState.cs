using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Mirrors"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Mirrors
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 118;
            public readonly Dictionary<int, AIObjective> escortOf = new Dictionary<int, AIObjective>();
            public readonly Dictionary<int, AIObjective> wardenOf = new Dictionary<int, AIObjective>();
            public readonly HashSet<int> illegalSaid = new HashSet<int>();
            public double nextSweep;
            public int Illegal;
            public int LateMost;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 119;
            public Tracked<EscortStep, EscortStepEvent> escort;
            public Tracked<WardenStep, WardenStepEvent> warden;
        }
    }
}
