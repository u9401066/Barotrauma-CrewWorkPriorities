using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Loadout"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Loadout
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 108;
            public readonly Dictionary<(GearEntry entry, Identifier tool), Identifier[]> fillCache = new Dictionary<(GearEntry entry, Identifier tool), Identifier[]>();
            public readonly Dictionary<GearEntry, bool> medicalCache = new Dictionary<GearEntry, bool>();
            public int cacheVersion = -1;
            public readonly Dictionary<Character, double> nextWalk = new Dictionary<Character, double>();
            public readonly Dictionary<Character, PutAway> putAway = new Dictionary<Character, PutAway>();
            public int walksAboard;
            public readonly List<Item> scanList = new List<Item>();
            public readonly Dictionary<CarryEntry, Stock> stocks = new Dictionary<CarryEntry, Stock>();
            public readonly Dictionary<ItemPrefab, (double At, int Left)> stationSpares = new Dictionary<ItemPrefab, (double, int)>();
            public readonly Dictionary<(GearEntry entry, bool fill, Identifier tool), Supply> supplies = new Dictionary<(GearEntry entry, bool fill, Identifier tool), Supply>();
        }
    }
}
