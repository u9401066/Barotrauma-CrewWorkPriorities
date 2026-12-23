using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="PressureDoors"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class PressureDoors
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 143;
            public bool noForecastSaid;
            public readonly List<Compartment> compartments = new List<Compartment>();
            public readonly Dictionary<Hull, Compartment> roomOf = new Dictionary<Hull, Compartment>();
            public readonly Dictionary<Door, Boundary> boundaries = new Dictionary<Door, Boundary>();
            public readonly Dictionary<(int, int), Boundary> byPair = new Dictionary<(int, int), Boundary>();
            public readonly Dictionary<Hull, HashSet<Hull>> dryParts = new Dictionary<Hull, HashSet<Hull>>();
            public readonly Dictionary<Door, (BoardLease Lease, HashSet<Hull> Rooms)> leasedDoors = new Dictionary<Door, (BoardLease, HashSet<Hull>)>();
            public readonly HashSet<Door> aborted = new HashSet<Door>();
            public readonly Dictionary<Door, (bool Open, Character Last)> seen = new Dictionary<Door, (bool, Character)>();
            public readonly Dictionary<Door, (Character Who, double At)> touched = new Dictionary<Door, (Character, double)>();
            public readonly Dictionary<Door, Character> held = new Dictionary<Door, Character>();
            public readonly Dictionary<Door, Character> d3 = new Dictionary<Door, Character>();
            public readonly Dictionary<Door, double> heldSince = new Dictionary<Door, double>();
            public readonly HashSet<Door> closeable = new HashSet<Door>();
            public readonly Dictionary<Door, Character> occupied = new Dictionary<Door, Character>();
            public readonly HashSet<Door> deferred = new HashSet<Door>();
            public readonly HashSet<Door> released = new HashSet<Door>();
            public readonly Dictionary<Door, double> doorwaySince = new Dictionary<Door, double>();
            public readonly Dictionary<Door, double> untakenSince = new Dictionary<Door, double>();
            public readonly HashSet<int> heldDoors = new HashSet<int>();
            public readonly Dictionary<(string, int, int), double> notes = new Dictionary<(string, int, int), double>();
            public int closedCount;
            public int shoutCount;
        }
    }
}
