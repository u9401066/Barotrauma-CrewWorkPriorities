using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="NeurotraumaCare"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class NeurotraumaCare
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 121;
            public readonly HashSet<Character> restored = new HashSet<Character>();
            public readonly Dictionary<Character, (double Until, bool Arrest)> shocks = new Dictionary<Character, (double, bool)>();
            public int limbs;
            public bool announced;
            public readonly Dictionary<Character, (double At, bool Futile)> futile = new Dictionary<Character, (double, bool)>();
            public readonly HashSet<Character> breathFlights = new HashSet<Character>();
            public readonly HashSet<Character> futileCare = new HashSet<Character>();
        }
    }
}
