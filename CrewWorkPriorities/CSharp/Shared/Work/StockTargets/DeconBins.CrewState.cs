using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="DeconBins"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class DeconBins
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 38;
            public readonly List<Item> bins = new List<Item>();
            public readonly List<Item> waiting = new List<Item>();
            public readonly HashSet<Item> cannot = new HashSet<Item>();
            public double lookedAt = double.NegativeInfinity;
            public readonly HashSet<Item> oreOutside = new HashSet<Item>();
            public double oreNext;
            public bool oreAsked;
            public OreBatch oreRun;
        }
    }
}
