using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="StockLedger"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class StockLedger
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 188;
            public double nextCount;
            public double nextSlow;
            public readonly List<StockTargets.Row> scratchRows = new List<StockTargets.Row>();
            public double fuelMemoAt = double.NaN;
            public bool fuelMemo;
            public readonly Dictionary<int, CraftJob> crafts = new Dictionary<int, CraftJob>();
            public readonly HashSet<int> heardCrafts = new HashSet<int>();
            public readonly Dictionary<string, (bool Ledger, bool Wants, double At)> reads = new Dictionary<string, (bool, bool, double)>(StringComparer.Ordinal);
            public double unCalmAt = double.NegativeInfinity;
            public readonly Dictionary<int, MoveJob> moves = new Dictionary<int, MoveJob>();
            public readonly HashSet<int> heardMoves = new HashSet<int>();
            public HashSet<Item> claimed;
            public readonly Dictionary<Row, int> spent = new Dictionary<Row, int>();
            public double HaveAt = double.NaN;
            public double seaSeconds;
            public double watchedAt = double.NaN;
            public ShipModeState lastMode;
            public bool modeSeen;
            public readonly int[] episodes = new int[8];
            public readonly int[] restored = new int[32];
            public readonly Dictionary<string, int> salvaged = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> materials = new Dictionary<string, int>(StringComparer.Ordinal);
            public double RoundFrom = double.NaN;
            public readonly Dictionary<StockId, Row> byId = new Dictionary<StockId, Row>();
            public readonly List<Row> order = new List<Row>();
            public readonly List<StockTargets.Row> counted = new List<StockTargets.Row>();
            public readonly Dictionary<int, (Item Turret, int Have, int Want, double At)> turrets = new Dictionary<int, (Item, int, int, double)>();
            public double CountedAt = double.NaN;
            public int Crew;
            public bool placesSaid;
        }
    }
}
