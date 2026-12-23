using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="ClaimBook"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    // R36 kept fireboard|doorboard 2.23
    internal sealed partial class ClaimBook
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 29;
            public readonly Dictionary<WorkKind, (int All, int Solved)> holds = new Dictionary<WorkKind, (int, int)>();
            public Level holdsOf;
        }
    }
}
