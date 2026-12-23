using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;
using static CrewWorkPriorities.Risk;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Actuator"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Actuator
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 3;
            public readonly Dictionary<string, int[]> counts = new Dictionary<string, int[]>();
            public readonly HashSet<int> riskNoted = new HashSet<int>();
            public int Watched;
            public readonly List<ActRun> runs = new List<ActRun>();
            public readonly Dictionary<AIObjective, ActRun> byObjective = new Dictionary<AIObjective, ActRun>();
            public readonly Dictionary<BoardLease, ActRun> byLease = new Dictionary<BoardLease, ActRun>();
            public readonly Dictionary<WorkKind, int> misses = new Dictionary<WorkKind, int>();
            public readonly List<ActRun> replaced = new List<ActRun>();
        }
    }
}
