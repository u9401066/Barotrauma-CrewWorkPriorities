using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="TablePrep"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class TablePrep
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 205;
            public readonly Dictionary<Identifier, Slot[]> slotsByPrefab = new Dictionary<Identifier, Slot[]>();
            public readonly HashSet<Identifier> stockedIds = new HashSet<Identifier>();
            public bool urgent;
            public Job job;
            public double next;
            public readonly Dictionary<Item, double> cooldown = new Dictionary<Item, double>();
            public readonly Dictionary<string, double> said = new Dictionary<string, double>();
            public readonly HashSet<Hull> tableRooms = new HashSet<Hull>();
            public double tableRoomsAt = double.NegativeInfinity;
        }
    }
}
