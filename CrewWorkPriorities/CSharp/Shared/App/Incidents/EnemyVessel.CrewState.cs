using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="EnemyVessel"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class EnemyVessel
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 54;
            public readonly Dictionary<int, Vessel> vessels = new Dictionary<int, Vessel>();
            public readonly HashSet<int> done = new HashSet<int>();
            public readonly List<double> toContained = new List<double>();
            public readonly List<double> toCleared = new List<double>();
            public long tick;
            public int Runs;
            public Vessel observing;
        }
    }
}
