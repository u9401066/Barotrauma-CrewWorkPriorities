using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="DoseLog"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class DoseLog
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 51;
            public readonly int[] wrong = new int[CheckNames.Length];
            public readonly List<string> lastWrong = new List<string>();
            public readonly Dictionary<(int, Character, Identifier), double> printed = new Dictionary<(int, Character, Identifier), double>();
            public int Wrong;
            public double nextWatch;
            public readonly Dictionary<(Character, Identifier), double> since = new Dictionary<(Character, Identifier), double>();
            public readonly HashSet<(Character, Identifier)> said = new HashSet<(Character, Identifier)>();
            public readonly Dictionary<Character, (double Since, bool Said)> arrests = new Dictionary<Character, (double, bool)>();
            public readonly HashSet<Character> hadNeedle = new HashSet<Character>();
            public int Warnings;
            public readonly Entry[] ring = new Entry[Kept];
            public int next;
            public int count;
            public readonly Dictionary<Character, double> lastAt = new Dictionary<Character, double>();
            public int Logged;
            public int OwnUse;
        }
    }
}
