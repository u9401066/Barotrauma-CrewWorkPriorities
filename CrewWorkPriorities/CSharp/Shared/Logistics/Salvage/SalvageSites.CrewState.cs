using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="SalvageSites"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class SalvageSites
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 166;
            public int budgetsOut;
            public readonly Dictionary<int, Site> sites = new Dictionary<int, Site>();
            public readonly List<Site> list = new List<Site>();
            public readonly HashSet<Character> played = new HashSet<Character>();
            public readonly Dictionary<Item, double> held = new Dictionary<Item, double>();
            public double movedAt = double.NegativeInfinity;
            public double lastTick = double.NaN;
        }
    }
}
