using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="BloodBank"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class BloodBank
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 11;
            public Wanted want;
            public Job job;
            public readonly List<double> draws = new List<double>();
            public readonly HashSet<Character> passengerDrawn = new HashSet<Character>();
            public readonly Dictionary<Character, double> asked = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> untestable = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> unreachable = new Dictionary<Character, double>();
            public double nextUpdate;
            public double nextStart;
            public string disabled;
            public string lastWhy;
            public int drawnCount;
            public int emergencyCount;
            public int passengerCount;
            public int failedCount;
            public int playerDraws;
            public readonly Dictionary<(Character, Character), (double At, bool Can)> canTreat = new Dictionary<(Character, Character), (double, bool)>();
            public readonly Dictionary<Character, Donation> drawn = new Dictionary<Character, Donation>();
        }
    }
}
