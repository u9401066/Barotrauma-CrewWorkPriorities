using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Incidents"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Incidents
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 95;
            public double nextUpdate;
            public readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
            public readonly HashSet<ushort> deaths = new HashSet<ushort>();
            public readonly Dictionary<ushort, string> deviceStates = new Dictionary<ushort, string>();
            public readonly HashSet<ushort> fueledReactors = new HashSet<ushort>();
            public string hullSummary;
            public string gapSummary;
            public string repairKey;
            public string crisisKey;
            public double hullLoggedAt = double.NegativeInfinity;
            public double repairLoggedAt = double.NegativeInfinity;
            public double crisisLoggedAt = double.NegativeInfinity;
        }
    }
}
