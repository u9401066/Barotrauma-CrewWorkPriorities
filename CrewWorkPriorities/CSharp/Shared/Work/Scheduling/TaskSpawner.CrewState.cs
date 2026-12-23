using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="TaskSpawner"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class TaskSpawner
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 207;
            public readonly Dictionary<(Character, Gap), (int Count, double Last)> leakGiveUps = new Dictionary<(Character, Gap), (int, double)>();
            public readonly HashSet<(Character, Gap)> leakCounted = new HashSet<(Character, Gap)>();
            public readonly Dictionary<Character, double> helpNoted = new Dictionary<Character, double>();
            public readonly Dictionary<Character, BotState> states = new Dictionary<Character, BotState>();
            public readonly HashSet<string> shadowWarnings = new HashSet<string>();
        }
    }
}
