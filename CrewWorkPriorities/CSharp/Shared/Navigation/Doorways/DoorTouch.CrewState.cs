using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="DoorTouch"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class DoorTouch
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 49;
            public readonly Item[] pressItem = new Item[Ring];
            public readonly Character[] pressUser = new Character[Ring];
            public readonly double[] pressAt = new double[Ring];
            public int pressNext;
            public readonly Dictionary<Door, Mark> marks = new Dictionary<Door, Mark>();
            public readonly Item[] walkItem = new Item[MaxItems];
            public readonly int[] walkDepth = new int[MaxItems];
            public Character gateBot;
            public DoorWriter gateWriter;
            public int gateDepth;
            public int SignalPlayer;
            public int SignalBot;
            public int SignalAuto;
            public int SignalUnknown;
            public int Unexplained;
            public int UnexplainedDoor;
            public int TouchViolations;
        }
    }
}
