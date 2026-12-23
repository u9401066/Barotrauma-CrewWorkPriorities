using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="HazardMap"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class HazardMap
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 79;
            public double factsAt = double.NaN;
            public readonly Dictionary<int, HullFacts> hulls = new Dictionary<int, HullFacts>();
            public readonly Dictionary<int, BotFacts> bots = new Dictionary<int, BotFacts>();
            public readonly Dictionary<int, int> hostiles = new Dictionary<int, int>();
            public int soleMedical;
            public int soleMechanical;
            public int soleElectrical;
            public int soleHelm;
            public int aboard;
            public string ReserveSource = "";
            public int HostileQuery;
        }
    }
}
