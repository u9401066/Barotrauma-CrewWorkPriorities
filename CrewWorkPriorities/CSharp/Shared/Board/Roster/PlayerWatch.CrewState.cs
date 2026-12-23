using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="PlayerWatch"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class PlayerWatch
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 137;
            public readonly Dictionary<Character, Hold> holds = new Dictionary<Character, Hold>();
            public readonly List<Character> ended = new List<Character>();
            public readonly Dictionary<Item, Item> turrets = new Dictionary<Item, Item>();
            public readonly Dictionary<Item, Item> operated = new Dictionary<Item, Item>();
            public readonly Dictionary<string, double> notes = new Dictionary<string, double>();
            public double refreshedAt = double.NegativeInfinity;
            public bool TreatmentHooked;
            public readonly Dictionary<Character, (Character Patient, double At)> treated = new Dictionary<Character, (Character, double)>();
            public readonly Dictionary<Character, double> selfTreated = new Dictionary<Character, double>();
        }
    }
}
