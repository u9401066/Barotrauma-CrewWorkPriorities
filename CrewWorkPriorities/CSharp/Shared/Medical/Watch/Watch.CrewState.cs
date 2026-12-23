using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Watch"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Watch
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 218;
            public Dictionary<Identifier, int> counted = new Dictionary<Identifier, int>();
            public readonly HashSet<Identifier> asked = new HashSet<Identifier>();
            public double countedAt = double.NegativeInfinity;
            public readonly HashSet<(Character, Identifier)> keptFor = new HashSet<(Character, Identifier)>();
            public int keptTimes;
            public readonly HashSet<Character> wasWatching = new HashSet<Character>();
            public readonly Dictionary<Character, double> begunSaid = new Dictionary<Character, double>();
            public readonly Dictionary<Character, (float Sum, double At)> told = new Dictionary<Character, (float, double)>();
            public bool TestOff;
            public readonly Dictionary<Affliction, Track> tracks = new Dictionary<Affliction, Track>();
            public readonly Dictionary<Character, int> watching = new Dictionary<Character, int>();
            public readonly Dictionary<Character, double> ended = new Dictionary<Character, double>();
            public readonly List<(Character Patient, Affliction Affliction, Track Track)> turned = new List<(Character, Affliction, Track)>();
            public double nextUpdate;
            public int healed;
            public int turns;
        }
    }
}
