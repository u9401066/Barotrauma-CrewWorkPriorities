using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="PowerFeed"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class PowerFeed
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 140;
            public readonly Dictionary<Item, Charge> charges = new Dictionary<Item, Charge>();
            public int chargeLive;
            public int chargeGrants;
            public int chargeDone;
            public double roundOf = double.NaN;
            public readonly HashSet<Item> gunBlockers = new HashSet<Item>();
            public readonly Dictionary<Item, Fix> fixes = new Dictionary<Item, Fix>();
            public int repairWants;
            public int repairGrants;
            public int repairsFixed;
            public readonly int[] answers = new int[(int)Answer.Other + 1];
            public int pumpLines;
            public readonly List<StarvedFact> checkFacts = new List<StarvedFact>();
        }
    }
}
