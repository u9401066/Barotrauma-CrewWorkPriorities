using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="StockTargets"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class StockTargets
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 189;
            public readonly List<Row> rows = new List<Row>();
            public readonly Dictionary<string, (GapState State, double Since)> states = new Dictionary<string, (GapState, double)>();
            public readonly List<(string Name, int Count)> spentRods = new List<(string, int)>();
            public readonly List<Item> countScratch = new List<Item>();
            public readonly List<Item> rodScratch = new List<Item>();
            public StockTarget scanTarget;
            public readonly Dictionary<Identifier, int> lifeReserve = new Dictionary<Identifier, int>();
            public Pass craftPass;
            public readonly Dictionary<WorkKey, StockJob> jobs = new Dictionary<WorkKey, StockJob>();
            public readonly Dictionary<Entity, double> skip = new Dictionary<Entity, double>();
            public readonly List<CraftOrder> orders = new List<CraftOrder>();
            public readonly List<RowSlots> slots = new List<RowSlots>();
            public List<StockTarget> slotsFor;
            public readonly List<Row> stationScratch = new List<Row>();
            public readonly Dictionary<Identifier, int> seaMade = new Dictionary<Identifier, int>();
            public readonly Production production = new Production();
            public double nextStep;
            public double nextCount;
            public double nextPlan;
            public double refusedAt = double.NegativeInfinity;
        }
    }
}
