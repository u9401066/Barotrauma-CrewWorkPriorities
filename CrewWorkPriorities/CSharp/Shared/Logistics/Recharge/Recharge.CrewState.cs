using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Recharge"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Recharge
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 152;
            public readonly Dictionary<Item, Offered> offered = new Dictionary<Item, Offered>();
            public readonly Offered spareScanners = new Offered { Scanners = true, Label = "備用掃描器換電池" };
            public readonly List<Item> storedFound = new List<Item>();
            public double nextOwnLook;
            public readonly List<Item> freshScratch = new List<Item>();
            public Job job;
            public double nextScan;
            public readonly Dictionary<Item, double> skip = new Dictionary<Item, double>();
            public int swapped;
            public int failed;
            public readonly Dictionary<ItemPrefab, int> cellIndex = new Dictionary<ItemPrefab, int>();
        }
    }
}
