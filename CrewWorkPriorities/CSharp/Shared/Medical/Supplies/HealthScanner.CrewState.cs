using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="HealthScanner"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class HealthScanner
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 81;
            public double nextUpkeep;
            public double nextSpareList;
            public double lastNoCell = double.NegativeInfinity;
            public readonly List<Item> needy = new List<Item>();
            public readonly HashSet<Item> inMedbay = new HashSet<Item>();
            public readonly Dictionary<Item, double> playerAsked = new Dictionary<Item, double>();
            public int sparesTotal;
            public int sparesCharged;
            public int installed;
            public readonly Dictionary<Character, double> nextScan = new Dictionary<Character, double>();
            public readonly Dictionary<Item, double> flat = new Dictionary<Item, double>();
            public readonly Dictionary<ItemPrefab, bool> prefabScanner = new Dictionary<ItemPrefab, bool>();
            public readonly Dictionary<Character, (Item Item, double At, AIObjective Objective)> tried = new Dictionary<Character, (Item, double, AIObjective)>();
            public readonly Dictionary<Character, double> nextKit = new Dictionary<Character, double>();
            public int fetched;
            public int helmets;
            public bool? ForceHelmet;
        }
    }
}
