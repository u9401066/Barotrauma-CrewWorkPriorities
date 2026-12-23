using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using static CrewWorkPriorities.Risk;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="WreckSalvage"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class WreckSalvage
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 225;
            public readonly List<After> afters = new List<After>();
            public readonly List<(ItemPrefab Prefab, int Left)> stacks = new List<(ItemPrefab, int)>();
            public readonly Dictionary<Item, float> valueOf = new Dictionary<Item, float>();
            public readonly Dictionary<int, double> started = new Dictionary<int, double>();
            public readonly HashSet<int> timedOut = new HashSet<int>();
            public readonly Dictionary<BoardLease, Item> taking = new Dictionary<BoardLease, Item>();
            public readonly Dictionary<BoardLease, int> vesselOf = new Dictionary<BoardLease, int>();
            public readonly List<Item> found = new List<Item>();
            public readonly Dictionary<Item, (double Until, bool Can)> takeable = new Dictionary<Item, (double, bool)>();
            public readonly BoardJobs.JobCache<SalvageOffer> siteOffers = new BoardJobs.JobCache<SalvageOffer>();
            public readonly BoardJobs.JobCache<SalvageOffer> itemOffers = new BoardJobs.JobCache<SalvageOffer>();
            public int TurnedHome;
            public bool fullTankAboard;
            public double tankScanNext;
            public readonly List<Item> tankFound = new List<Item>();
            public readonly Dictionary<(int Bot, int Site), (double Until, string Why)> airRest = new Dictionary<(int, int), (double, string)>();
            public readonly Dictionary<BoardLease, SiteRun> siteRuns = new Dictionary<BoardLease, SiteRun>();
            public readonly List<Item> siteFound = new List<Item>();
            public readonly List<Item> bundle = new List<Item>();
            public int SiteBrought;
            public readonly int[] brought = new int[RoleCount];
            public int interrupted;
            public readonly List<Item> scratch = new List<Item>();
        }
    }
}
