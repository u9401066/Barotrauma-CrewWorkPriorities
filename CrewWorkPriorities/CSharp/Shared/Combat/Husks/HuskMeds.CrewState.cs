using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="HuskMeds"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class HuskMeds
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 89;
            public readonly Dictionary<Character, (AIObjective Objective, Character For)> fetching = new Dictionary<Character, (AIObjective, Character)>();
            public readonly Dictionary<Character, double> fetchRetry = new Dictionary<Character, double>();
            public readonly Dictionary<Character, Job> jobs = new Dictionary<Character, Job>();
            public readonly Dictionary<(Character Dispenser, Character Patient), double> failed = new Dictionary<(Character, Character), double>();
            public readonly Dictionary<Character, double> playerNoted = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> organNoted = new Dictionary<Character, double>();
            public double nextUpdate;
            public bool wasThreat;
            public bool Threat;
        }
    }
}
