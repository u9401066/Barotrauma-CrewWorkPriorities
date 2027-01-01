using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Fabrication"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Fabrication
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 61;
            public readonly Dictionary<Fabricator, BatchInputs> inputs = new Dictionary<Fabricator, BatchInputs>();
            public readonly BoardJobs.JobCache<Clearing> clearings = new BoardJobs.JobCache<Clearing>();
            public readonly List<Clearing> dueClears = new List<Clearing>();
            public Clearing clearing;
            public readonly Dictionary<Item, double> playerMade = new Dictionary<Item, double>();
            public readonly Dictionary<Item, Character> madeFor = new Dictionary<Item, Character>();
            public readonly Dictionary<Fabricator, Action<Item, Character>> listening = new Dictionary<Fabricator, Action<Item, Character>>();
            public readonly Dictionary<Deconstructor, (Character Player, HashSet<Item> Before, double Last)> playerRuns = new Dictionary<Deconstructor, (Character, HashSet<Item>, double)>();
            public readonly Dictionary<Fabricator, OrderRun> orders = new Dictionary<Fabricator, OrderRun>();
            public double nextListen;
            public readonly Dictionary<Fabricator, double> wanted = new Dictionary<Fabricator, double>();
            public readonly Dictionary<Item, double> seenInOutput = new Dictionary<Item, double>();
            public readonly Dictionary<Fabricator, (HashSet<Item> Before, HashSet<Identifier> Makes)> crewBatches = new Dictionary<Fabricator, (HashSet<Item>, HashSet<Identifier>)>();
            public double nextUpdate;
            public double nextStamp;
            public int cleared;
        }
    }
}
