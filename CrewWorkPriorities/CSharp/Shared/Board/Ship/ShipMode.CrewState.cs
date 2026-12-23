using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="ShipMode"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class ShipMode
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 176;
            public ShipSignals last;
            public double quietSince = double.NaN;
            public double tickedAt = double.NegativeInfinity;
            public readonly double[] seconds = new double[6];
            public int disagreeing;
            public readonly bool[] gates = GatesOf(ShipModeState.Cruising, quietShip, new bool[(int)ShipGate.Calm + 1]);
            public ShipModeState Mode = ShipModeState.Cruising;
            public bool Crisis;
            public bool NeedsHands;
            public bool Calm = true;
            public bool Quiet = true;
            public int Disagreements;
            public int Changes;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 177;
            public Tracked<ShipModeState, ShipModeEvent> machine;
        }
    }
}
