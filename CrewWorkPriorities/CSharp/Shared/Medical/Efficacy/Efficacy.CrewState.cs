using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Efficacy"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Efficacy
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 52;
            public readonly List<Applied> applied = new List<Applied>();
            public bool announced;
            public bool TestOff;
            public readonly List<Dose> doses = new List<Dose>();
            public readonly Dictionary<(Identifier Item, Identifier Affliction), Pair> pairs = new Dictionary<(Identifier, Identifier), Pair>();
            public readonly HashSet<(Identifier Item, Identifier Affliction)> useless = new HashSet<(Identifier, Identifier)>();
            public readonly Dictionary<(Character, Identifier, int), (double At, float Rate)> lastGiven = new Dictionary<(Character, Identifier, int), (double, float)>();
            public double nextUpdate;
            public int worked;
            public int failed;
            public int unknown;
        }
    }
}
