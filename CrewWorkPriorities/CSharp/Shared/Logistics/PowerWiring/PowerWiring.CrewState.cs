using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="PowerWiring"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class PowerWiring
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 141;
            public readonly Dictionary<Item, WireJob> jobs = new Dictionary<Item, WireJob>();
            public readonly Dictionary<Item, double> fresh = new Dictionary<Item, double>();
            public readonly Dictionary<Item, string> refused = new Dictionary<Item, string>();
            public readonly HashSet<ushort> known = new HashSet<ushort>();
            public Submarine station;
            public double nextLook;
        }
    }
}
