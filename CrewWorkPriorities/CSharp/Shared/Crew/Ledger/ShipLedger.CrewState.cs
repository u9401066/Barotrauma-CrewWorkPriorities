using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="ShipLedger"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class ShipLedger
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 175;
            public readonly List<StockLevel> buildingStocks = new List<StockLevel>();
            public readonly List<Countdown> buildingClocks = new List<Countdown>();
            public readonly List<Need> buildingNeeds = new List<Need>();
            public readonly List<Uncovered> buildingUncovered = new List<Uncovered>();
            public readonly List<StockWant> buildingWants = new List<StockWant>();
            public List<StockLevel> stocks = new List<StockLevel>();
            public List<Countdown> clocks = new List<Countdown>();
            public List<Countdown> known = new List<Countdown>();
            public List<Need> needs = new List<Need>();
            public List<Uncovered> uncovered = new List<Uncovered>();
            public List<StockWant> wants = new List<StockWant>();
            public double At = double.NaN;
            public double building = double.NaN;
        }
    }
}
