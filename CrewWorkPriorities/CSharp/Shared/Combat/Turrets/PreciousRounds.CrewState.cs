using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="PreciousRounds"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class PreciousRounds
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 226;
            public readonly Dictionary<ItemPrefab, Stock> stocks = new Dictionary<ItemPrefab, Stock>();
            public readonly Dictionary<Item, Gunnery.Gun> covered = new Dictionary<Item, Gunnery.Gun>();
            public int GoodReports, BadReports;
            public double worthAt = double.NegativeInfinity;
            public bool wasWorth;
            public bool told;
            public int Wasted;
            public string WastedLast = "";
        }
    }
}
