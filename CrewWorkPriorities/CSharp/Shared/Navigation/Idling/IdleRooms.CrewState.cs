using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="IdleRooms"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class IdleRooms
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 91;
            public readonly Dictionary<Hull, float> rooms = new Dictionary<Hull, float>();
            public readonly Dictionary<Character, Stand> stands = new Dictionary<Character, Stand>();
            public double roomsAt = double.NegativeInfinity;
            public double nextReport;
            public int drawn;
            public int moved;
            public int most;
        }
    }
}
