using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Unstuck"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Unstuck
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 216;
            public readonly Dictionary<Character, Spot> spots = new Dictionary<Character, Spot>();
            public readonly List<HotSpot> hotspots = new List<HotSpot>();
            public readonly Dictionary<Character, Silence> silences = new Dictionary<Character, Silence>();
            public readonly Dictionary<Character, double> noPathLogged = new Dictionary<Character, double>();
            public readonly Dictionary<Character, State> states = new Dictionary<Character, State>();
        }
    }
}
