using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="DivingGear"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class DivingGear
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 44;
            public int CarryHolds;
            public int CarryHoldsTimedOut;
            public int CarryHoldFaults;
            public string CarryHoldFault;
            public readonly Dictionary<Character, WornSuit> worn = new Dictionary<Character, WornSuit>();
            public double deadlineSaid = double.NaN;
            public int ownTrips;
            public readonly Dictionary<Character, DiveState> states = new Dictionary<Character, DiveState>();
            public readonly HashSet<Character> rationed = new HashSet<Character>();
            public double nextRation;
            public double lastRationNote = double.NegativeInfinity;
            public string rationNote;
        }
    }
}
