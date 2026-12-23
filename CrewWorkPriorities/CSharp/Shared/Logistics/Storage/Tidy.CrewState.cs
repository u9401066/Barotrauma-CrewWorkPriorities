using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Tidy"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Tidy
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 209;
            public readonly Dictionary<Character, Item> fireHeld = new Dictionary<Character, Item>();
            public readonly HashSet<Item> tidiedExtinguishers = new HashSet<Item>();
            public readonly HashSet<Character> fireCallOffSaid = new HashSet<Character>();
            public readonly Dictionary<Character, State> states = new Dictionary<Character, State>();
            public readonly Dictionary<Item, Character> given = new Dictionary<Item, Character>();
            public readonly Dictionary<(ItemPrefab, HomePlace), double> noPlace = new Dictionary<(ItemPrefab, HomePlace), double>();
            public readonly Dictionary<Item, double> toEmpties = new Dictionary<Item, double>();
        }
    }
}
