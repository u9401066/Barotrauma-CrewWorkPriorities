using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Haul"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Haul
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 77;
            public readonly Dictionary<Character, AIObjectiveHaul> salvaging = new Dictionary<Character, AIObjectiveHaul>();
            public readonly Dictionary<Character, AIObjectiveHaul> hauls = new Dictionary<Character, AIObjectiveHaul>();
            public readonly Dictionary<Character, AIObjectiveHaul> Mines = new Dictionary<Character, AIObjectiveHaul>();
        }
    }
}
