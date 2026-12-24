using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Ownership"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Ownership
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 130;
            public readonly BoardJobs.JobCache<Back> backs = new BoardJobs.JobCache<Back>();
            public readonly List<Back> offered = new List<Back>();
            public Back trip;
            public readonly Dictionary<Item, double> skip = new Dictionary<Item, double>();
            public double nextScan;
            public double nextStamp;
            public int returned;
            public int failedTrips;
            public int Moves;
            public readonly Dictionary<Item, double> refusalLogged = new Dictionary<Item, double>();
            public int refused;
            public readonly Dictionary<Item, double> playerTouched = new Dictionary<Item, double>();
            public readonly Dictionary<Item, Character> playerToucher = new Dictionary<Item, Character>();
            public readonly Dictionary<Character, double> dressed = new Dictionary<Character, double>();
        }
    }
}
