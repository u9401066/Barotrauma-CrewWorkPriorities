using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Refuel"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Refuel
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 156;
            public readonly HashSet<Hull> warned = new HashSet<Hull>();
            public double nextAir;
            public Hull lowest;
            public int lowestPeople;
            public readonly int[] stationSwaps = new int[2];
            public int topUpLeft;
            public readonly Dictionary<Item, double> badSpares = new Dictionary<Item, double>();
            public bool leaving;
            public bool recallSaid;
            public int toppedUp;
            public readonly Dictionary<(ItemPrefab, ItemPrefab), bool> fitCache = new Dictionary<(ItemPrefab, ItemPrefab), bool>();
            public readonly Dictionary<Item, double> powerMarks = new Dictionary<Item, double>();
            public readonly List<Spare> spares = new List<Spare>();
            public double sparesAt = double.NegativeInfinity;
            public readonly Dictionary<ItemPrefab, bool> fitsSome = new Dictionary<ItemPrefab, bool>();
            public readonly HashSet<ItemPrefab> fitsSomeOf = new HashSet<ItemPrefab>();
            public double stationRefillAt = double.NegativeInfinity;
            public bool stationRefills;
            public readonly List<Machine> machines = new List<Machine>();
            public readonly HashSet<Submarine> scanned = new HashSet<Submarine>();
            public readonly HashSet<Item> known = new HashSet<Item>();
            public readonly Dictionary<Submarine, (bool People, bool Failing)> air = new Dictionary<Submarine, (bool, bool)>();
            public double nextUpdate;
            public double nextFind;
            public double stationSince = double.NaN;
            public bool arrivalSaid;
            public int swapped;
            public int failedSwaps;
        }
    }
}
