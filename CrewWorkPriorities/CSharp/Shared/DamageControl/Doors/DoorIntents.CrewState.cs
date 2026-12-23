using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="DoorIntents"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class DoorIntents
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 48;
            public readonly Dictionary<BoardLease, Grant> grants = new Dictionary<BoardLease, Grant>();
            public readonly Dictionary<int, double> sideNoted = new Dictionary<int, double>();
            public int Granted;
            public int GrantedClose;
            public int GrantedOpen;
            public int Done;
            public readonly Dictionary<Door, Slot> slots = new Dictionary<Door, Slot>();
            public readonly DoorIntent[] scratch = new DoorIntent[MaxIntents];
            public bool? doorSwitch;
            public int Offered;
            public int OfferedClose;
            public int OfferedOpen;
            public int Conflicts;
            public int LifeWins;
            public int TieCloses;
        }
    }
}
