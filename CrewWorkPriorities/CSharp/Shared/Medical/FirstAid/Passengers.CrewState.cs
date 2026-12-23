using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Passengers"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Passengers
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 133;
            public readonly Dictionary<Character, Chart> charts = new Dictionary<Character, Chart>();
            public readonly HashSet<(Character, Identifier)> keptFor = new HashSet<(Character, Identifier)>();
            public bool examining;
            public int examined;
            public readonly HashSet<Character> missionNoted = new HashSet<Character>();
            public readonly Dictionary<Character, float> dwellerNoted = new Dictionary<Character, float>();
            public readonly Dictionary<Character, float> lastNoted = new Dictionary<Character, float>();
            public readonly HashSet<(Character Medic, Character Passenger)> treating = new HashSet<(Character, Character)>();
            public readonly Dictionary<Character, double> hurtSince = new Dictionary<Character, double>();
            public readonly HashSet<(Character Medic, Character Patient)> learned = new HashSet<(Character, Character)>();
            public readonly Dictionary<Character, double> wellSince = new Dictionary<Character, double>();
            public double nextCheck;
            public int treated;
            public int learnedCount;
            public double learnedSeconds;
        }
    }
}
