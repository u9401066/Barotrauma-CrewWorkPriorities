using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="SupplySource"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class SupplySource
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 199;
            public readonly Dictionary<Item, (WorkKey By, double At)> claims = new Dictionary<Item, (WorkKey, double)>();
            public readonly Dictionary<Item, double> checkSaid = new Dictionary<Item, double>();
            public readonly Dictionary<Identifier, List<Item>> index = new Dictionary<Identifier, List<Item>>();
            public double indexAt = double.NegativeInfinity;
            public Slots[] picked = new Slots[8];
        }
    }
}
