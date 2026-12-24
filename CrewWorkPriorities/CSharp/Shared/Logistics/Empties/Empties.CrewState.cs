using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Empties"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Empties
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 53;
            public bool lookAgain;
            public readonly HashSet<Item> surplus = new HashSet<Item>();
            public double nextBack;
            public readonly Dictionary<Item, double> dueSince = new Dictionary<Item, double>();
            public readonly Dictionary<Item, string> backWhy = new Dictionary<Item, string>();
            public readonly Dictionary<HomePlace, Item> chosenBins = new Dictionary<HomePlace, Item>();
            public readonly Dictionary<HomePlace, double> binCheckedAt = new Dictionary<HomePlace, double>();
            public bool binSettingMissSaid;
            public readonly HashSet<Item> smallSaid = new HashSet<Item>();
            public ItemPrefab smallSample;
            public readonly BoardJobs.JobCache<EmptyJob> emptyJobs = new BoardJobs.JobCache<EmptyJob>();
            public readonly List<EmptyJob> wants = new List<EmptyJob>();
            public readonly List<Need> ledgerNeeds = new List<Need>();
            public double nextLedger;
            public readonly Dictionary<ItemPrefab, (FabricationRecipe Recipe, FabricationRecipe.RequiredItem Spent)?> recycleOf = new Dictionary<ItemPrefab, (FabricationRecipe, FabricationRecipe.RequiredItem)?>();
            public Dictionary<ItemPrefab, List<(FabricationRecipe, FabricationRecipe.RequiredItem)>> recycleIndex;
            public int lastWaiting;
            public int lastRods;
            public int lastLeft;
            public readonly Dictionary<(HomePlace, bool), double> refillerSeen = new Dictionary<(HomePlace, bool), double>();
            public List<(Item Item, Source From)> surveyed;
            public double surveyedAt = double.NegativeInfinity;
            public readonly List<Running> running = new List<Running>();
            public readonly Dictionary<Item, double> made = new Dictionary<Item, double>();
            public Item madeOffered;
            public double madeHold;
            public readonly Dictionary<ItemPrefab, (double Until, string Why)> noBatch = new Dictionary<ItemPrefab, (double, string)>();
            public Pass pass;
            public int passes;
            public ScrapFacts scrapFacts;
            public readonly List<string> factErrors = new List<string>();
            public readonly Dictionary<ItemPrefab, (bool Ok, string Why)> safeOf = new Dictionary<ItemPrefab, (bool, string)>();
            public readonly List<EmptyJob> tripJobs = new List<EmptyJob>();
            public Trip routineTrip;
            public readonly Dictionary<Item, string> scrapRefused = new Dictionary<Item, string>();
            public readonly Dictionary<Item, (double Until, string Why)> scrapHeld = new Dictionary<Item, (double, string)>();
            public double nextUpdate;
            public double nextRun = GameClock.Now + FirstRun;
            public double nextStep;
            public bool wasDocked;
            public readonly Dictionary<Item, double> skip = new Dictionary<Item, double>();
            public readonly Dictionary<Item, double> noted = new Dictionary<Item, double>();
            public int stowed;
            public int refilled;
            public int crossed;
            public int broughtBack;
            public int recycledItems;
            public int scrapped;
            public int binned;
            public int failures;
        }
    }
}
