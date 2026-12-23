using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Breach"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Breach
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 20;
            public readonly Dictionary<int, (Gap First, int Count, float Soonest)> known = new Dictionary<int, (Gap, int, float)>();
            public readonly HashSet<int> open = new HashSet<int>();
            public readonly List<int> keys = new List<int>();
            public readonly Dictionary<int, double> leasedAt = new Dictionary<int, double>();
            public readonly HashSet<int> handAtRead = new HashSet<int>();
            public readonly HashSet<int> retiredAtRead = new HashSet<int>();
            public int observing;
            public BoardLease observingLease;
            public HazardSignals observed;
        }
    }
}
