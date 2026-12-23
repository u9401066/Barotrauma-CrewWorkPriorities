using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="HazardIncidents"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class HazardIncidents
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 78;
            public readonly Dictionary<int, Character> weldAims = new Dictionary<int, Character>();
            public readonly Dictionary<int, Character> fireAims = new Dictionary<int, Character>();
            public readonly HashSet<int> playerFires = new HashSet<int>();
            public double readAt = double.NaN;
        }
    }
}
