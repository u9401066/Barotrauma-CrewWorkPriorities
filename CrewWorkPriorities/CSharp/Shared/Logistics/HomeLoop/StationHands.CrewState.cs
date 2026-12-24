using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="StationHands"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class StationHands
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 185;
            public readonly List<Hand> hands = new List<Hand>();
            public readonly Dictionary<Character, double> resting = new Dictionary<Character, double>();
            public readonly Dictionary<WorkKey, double> waits = new Dictionary<WorkKey, double>();
            public readonly List<Character> spare = new List<Character>();
            public double spareAt = double.NegativeInfinity;
            public double nextStep;
            public int taken;
            public int finished;
            public int saidStay;
        }
    }
}
