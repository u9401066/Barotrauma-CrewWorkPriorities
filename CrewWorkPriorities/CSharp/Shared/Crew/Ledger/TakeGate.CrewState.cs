using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="TakeGate"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class TakeGate
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 206;
            public readonly HashSet<Item> open = new HashSet<Item>();
            public double openAt = double.NegativeInfinity;
            public readonly HashSet<(ushort, string)> told = new HashSet<(ushort, string)>();
            public int Refused;
        }
    }
}
