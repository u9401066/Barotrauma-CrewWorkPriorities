using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Fire"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Fire
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 64;
            public readonly HashSet<int> burning = new HashSet<int>();
            public readonly Dictionary<int, double> lastFlame = new Dictionary<int, double>();
            public readonly HashSet<int> handAtRead = new HashSet<int>();
            public readonly HashSet<int> retiredAtRead = new HashSet<int>();
            public Hull observing;
            public BoardLease observingLease;
            public HazardSignals observed;
        }
    }
}
