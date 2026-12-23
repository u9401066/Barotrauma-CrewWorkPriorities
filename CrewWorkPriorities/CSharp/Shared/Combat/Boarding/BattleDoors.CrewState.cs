using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="BattleDoors"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class BattleDoors
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 10;
            public readonly Dictionary<Door, bool> shut = new Dictionary<Door, bool>();
            public readonly HashSet<Door> pending = new HashSet<Door>();
            public readonly HashSet<Door> kept = new HashSet<Door>();
            public bool active;
            public double fightSince = double.NaN;
            public double quietSince = double.NaN;
            public double nextUpdate;
            public int closedTotal;
            public int reopenedTotal;
        }
    }
}
