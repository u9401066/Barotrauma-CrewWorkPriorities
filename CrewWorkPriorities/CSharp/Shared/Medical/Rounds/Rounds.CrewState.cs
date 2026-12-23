using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Rounds"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Rounds
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 164;
            public BoardJob roundJob;
            public BoardLease roundLease;
            public readonly Dictionary<Character, double> flatAt = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> choreAt = new Dictionary<Character, double>();
            public readonly Dictionary<Character, (double At, int Count)> dueCount = new Dictionary<Character, (double, int)>();
            public Round round;
            public readonly Dictionary<Character, (double At, bool Scanned)> visited = new Dictionary<Character, (double, bool)>();
            public readonly Dictionary<Character, double> retry = new Dictionary<Character, double>();
            public readonly Dictionary<Character, int> misses = new Dictionary<Character, int>();
            public double lastStart = GameClock.Now;
            public double lastStep = GameClock.Now;
            public double nextStep;
            public string busy;
            public int rounds;
            public int visits;
            public int found;
            public bool TestOff;
            public string lastClosing;
        }
    }
}
