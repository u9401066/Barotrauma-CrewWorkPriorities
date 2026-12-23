using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="DoorGate"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class DoorGate
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 47;
            public readonly Dictionary<Item, (Character Who, double At)> lastPress = new Dictionary<Item, (Character, double)>();
            public readonly Dictionary<int, double> playerSaid = new Dictionary<int, double>();
            public readonly Dictionary<int, double> refuseNoted = new Dictionary<int, double>();
            public readonly Dictionary<int, (DoorWriter Writer, Character Bot, double At)> lastWrite = new Dictionary<int, (DoorWriter, Character, double)>();
            public bool Pressing;
            public int RefusedPlayer;
            public int RefusedWinner;
            public int TwoWriters;
            public string TwoWritersSample;
        }
    }
}
