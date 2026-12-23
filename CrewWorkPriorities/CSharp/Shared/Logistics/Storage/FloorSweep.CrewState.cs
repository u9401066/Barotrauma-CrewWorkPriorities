using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="FloorSweep"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class FloorSweep
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 71;
            public readonly BoardJobs.JobCache<Sweep> sweeps = new BoardJobs.JobCache<Sweep>();
            public readonly Dictionary<Item, Character> carriedNow = new Dictionary<Item, Character>();
            public double carriedAt = double.NegativeInfinity;
            public readonly Dictionary<Item, (int Count, double Last)> spins = new Dictionary<Item, (int, double)>();
            public readonly Dictionary<Item, double> spinOut = new Dictionary<Item, double>();
            public readonly List<Item> stationDue = new List<Item>();
            public bool spinJoined;
            public readonly Dictionary<Item, (bool Refuse, double Until)> crateHome = new Dictionary<Item, (bool, double)>();
            public readonly Dictionary<Item, (Character For, double Until)> setAside = new Dictionary<Item, (Character, double)>();
            public double nextKeepGuard;
            public readonly List<ClearJob> clears = new List<ClearJob>();
            public readonly Dictionary<Item, double> looseSince = new Dictionary<Item, double>();
            public readonly Dictionary<Item, (double Until, int Failures)> skip = new Dictionary<Item, (double, int)>();
            public readonly List<Item> due = new List<Item>();
            public readonly HashSet<Item> noRoom = new HashSet<Item>();
            public readonly Dictionary<(ItemPrefab, HomePlace), double> noPlace = new Dictionary<(ItemPrefab, HomePlace), double>();
            public double nextScan;
            public double nextReport;
            public int swept;
            public int failed;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 72;
            public readonly ConditionalWeakTable<AIObjectiveCleanupItem, Attempt> attempts = new ConditionalWeakTable<AIObjectiveCleanupItem, Attempt>();
            public readonly Dictionary<ItemPrefab, (int Failures, double Until)> prefabFails = new Dictionary<ItemPrefab, (int, double)>();
        }
    }
}
