using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Harbor"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Harbor
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 76;
            public readonly Dictionary<WorkKey, Carry> carries = new Dictionary<WorkKey, Carry>();
            public readonly Dictionary<Item, double> carrySkip = new Dictionary<Item, double>();
            public readonly Dictionary<Character, PutDown> putDowns = new Dictionary<Character, PutDown>();
            public readonly HashSet<Item> sailSaid = new HashSet<Item>();
            public readonly List<BalanceRow> table = new List<BalanceRow>();
            public double nextBalance;
            public readonly Dictionary<string, double> promised = new Dictionary<string, double>();
            public readonly HashSet<Item> crossed = new HashSet<Item>();
            public int pendingBalance;
            public readonly Dictionary<(Character, ItemPrefab, HomePlace), bool> puts = new Dictionary<(Character, ItemPrefab, HomePlace), bool>();
            public HomeLook look = new HomeLook();
            public double nextLook;
            public readonly Dictionary<ItemPrefab, BalanceRow> rowOf = new Dictionary<ItemPrefab, BalanceRow>();
            public readonly List<Item> scan = new List<Item>();
            public readonly Dictionary<string, BalanceRow> rowsByKey = new Dictionary<string, BalanceRow>();
            public readonly Dictionary<Item, HomePlace> onTheWay = new Dictionary<Item, HomePlace>();
            public string flowSaid = "";
            public Stay stay = new Stay();
            public readonly List<string> buyLines = new List<string>();
            public int pendingTidy;
            public double nextStep;
            public double nextScan;
        }
    }
}
