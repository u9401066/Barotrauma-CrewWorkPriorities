using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Outfit"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Outfit
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 124;
            public readonly BagConsent.Offers Bags = new BagConsent.Offers();
            public readonly HashSet<Item> wornOutNoted = new HashSet<Item>();
            public readonly HashSet<(Identifier, string)> unfitLogged = new HashSet<(Identifier, string)>();
            public readonly Dictionary<WearEntry, (float Floor, double Until)> floors = new Dictionary<WearEntry, (float, double)>();
            public readonly Dictionary<Identifier, ArmourTable> tables = new Dictionary<Identifier, ArmourTable>();
            public readonly Dictionary<Identifier, Identifier> types = new Dictionary<Identifier, Identifier>();
            public readonly List<(Item Item, ItemInventory From, ItemInventory To)> LastPockets = new List<(Item, ItemInventory, ItemInventory)>();
            public readonly Dictionary<Item, Character> kept = new Dictionary<Item, Character>();
            public double keptAt = double.NegativeInfinity;
            public bool keeping;
            public readonly HashSet<(Character, Item)> keptNoted = new HashSet<(Character, Item)>();
            public readonly HashSet<string> fightsLogged = new HashSet<string>();
            public readonly Dictionary<Character, (double At, bool Yes, string Why)> fighters = new Dictionary<Character, (double, bool, string)>();
            public readonly Dictionary<Item, double> unfairLogged = new Dictionary<Item, double>();
            public readonly Dictionary<Item, double> leftLogged = new Dictionary<Item, double>();
            public readonly HashSet<(Identifier, Character)> gaveUp = new HashSet<(Identifier, Character)>();
            public readonly Dictionary<Character, State> states = new Dictionary<Character, State>();
            public (Identifier id, Identifier type, float weight)[] threats;
            public readonly Dictionary<Item, (Character By, double Until)> reserved = new Dictionary<Item, (Character, double)>();
        }
    }
}
