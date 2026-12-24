using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="StationPower"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class StationPower
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 186;
            public readonly List<Part> parts = new List<Part>();
            public readonly Dictionary<GridInfo, Part> partOf = new Dictionary<GridInfo, Part>();
            public readonly List<Link> links = new List<Link>();
            public readonly List<Item> brokenBoxes = new List<Item>();
            public List<PowerSystem> last = new List<PowerSystem>();
            public double readAt = double.NegativeInfinity;
            public PowerVerdict seen;
            public double seenSince;
            public PowerVerdict? said;
            public bool aloud;
            public bool warned;
            public int stay;
            public readonly Dictionary<Character, double> toldAt = new Dictionary<Character, double>();
        }
    }
}
