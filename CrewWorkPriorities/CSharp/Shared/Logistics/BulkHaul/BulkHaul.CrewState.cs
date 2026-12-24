using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="BulkHaul"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class BulkHaul
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 22;
            public readonly Dictionary<(Pile, HomePlace), double> rest = new Dictionary<(Pile, HomePlace), double>();
            public readonly List<MachineRun> runs = new List<MachineRun>();
            public readonly List<Haul> hauls = new List<Haul>();
            public readonly HashSet<Item> claims = new HashSet<Item>();
            public Hull dockRoom;
            public double dockRoomUntil;
            public double nextStep;
            public double nextFind;
            public int finished;
            public int pieces;
            public double worked;
            public double estimated;
        }
    }
}
