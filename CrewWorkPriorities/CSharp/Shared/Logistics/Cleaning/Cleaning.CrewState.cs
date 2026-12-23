using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Cleaning"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Cleaning
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 30;
            public readonly Dictionary<Hull, Job> jobs = new Dictionary<Hull, Job>();
            public readonly List<Job> scratch = new List<Job>();
            public Character resident;
            public AIObjectiveCleanRoom residentWork;
            public double residentSince;
            public int helped;
            public readonly List<Item> sprayers = new List<Item>();
            public readonly List<Item> bottles = new List<Item>();
            public readonly List<Item> fuelMachines = new List<Item>();
            public readonly List<Item> found = new List<Item>();
            public readonly List<StockTarget> sprayerRow = new List<StockTarget>();
            public string Lack = "";
            public bool LackIsQueued;
            public readonly Dictionary<Hull, Room> rooms = new Dictionary<Hull, Room>();
            public readonly List<Room> due = new List<Room>();
            public readonly List<Room> left = new List<Room>();
            public readonly HashSet<Hull> ventRooms = new HashSet<Hull>();
            public readonly HashSet<Hull> furnished = new HashSet<Hull>();
            public readonly HashSet<Hull> flooded = new HashSet<Hull>();
            public double nextStep;
            public double nextScan;
            public double nextLayout;
            public int scans;
            public int cleaned;
            public float liquidUsed;
            public float workSeconds;
            public string said = "";
        }
    }
}
