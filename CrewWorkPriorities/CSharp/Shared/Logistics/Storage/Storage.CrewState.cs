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
    /// <summary>What <see cref="Storage"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Storage
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 190;
            public readonly Dictionary<(ItemPrefab, HomePlace), Openers> openers = new Dictionary<(ItemPrefab, HomePlace), Openers>();
            public readonly HashSet<(ItemPrefab, HomePlace)> lockedSaid = new HashSet<(ItemPrefab, HomePlace)>();
            public readonly HashSet<Item> lockedTold = new HashSet<Item>();
            public readonly List<Need> saleNeeds = new List<Need>();
            public readonly Box[] saleBoxes = new Box[3];
            public double SaleWantAt = double.NegativeInfinity;
            public readonly Dictionary<(HomePlace, Zone), int> roomMerge = new Dictionary<(HomePlace, Zone), int>();
            public readonly Dictionary<Item, double> handedBack = new Dictionary<Item, double>();
            public readonly List<Item> coldBoxes = new List<Item>();
            public readonly HashSet<Item> coldSaid = new HashSet<Item>();
            public readonly Dictionary<Item, List<Arrival>> arrivals = new Dictionary<Item, List<Arrival>>();
            public double arrivalsNext = double.NegativeInfinity;
            public int arrivalsTrips;
            public readonly Dictionary<Item, (Item Locker, double Until)> keptSlots = new Dictionary<Item, (Item, double)>();
            public int spokenFor;
            public readonly Dictionary<Item, double> promised = new Dictionary<Item, double>();
            public bool coldJoined;
            public GatherFind gathering;
            public readonly HashSet<Item> saidThisStay = new HashSet<Item>();
            public bool stayJoined;
            public int lastFound;
            public readonly Dictionary<Item, string> reasons = new Dictionary<Item, string>();
            public readonly Dictionary<(Character, Item), double> unreachable = new Dictionary<(Character, Item), double>();
            public readonly Dictionary<ItemPrefab, StoreKind> itemKinds = new Dictionary<ItemPrefab, StoreKind>();
            public readonly Dictionary<(HomePlace, StoreKind), double> mainFullSince = new Dictionary<(HomePlace, StoreKind), double>();
            public readonly Dictionary<(HomePlace, StoreKind), (Item From, double At)> lastRepick = new Dictionary<(HomePlace, StoreKind), (Item, double)>();
            public int mainsRepicked;
            public double mainsStepAt = double.NaN;
            public readonly Dictionary<(ItemPrefab, HomePlace), NoPlaceEntry> noPlaceMemory = new Dictionary<(ItemPrefab, HomePlace), NoPlaceEntry>();
            public readonly Dictionary<Item, NoPlaceCause> lastCause = new Dictionary<Item, NoPlaceCause>();
            public readonly Dictionary<(ItemPrefab, HomePlace, NoPlaceCause), double> causeCounted = new Dictionary<(ItemPrefab, HomePlace, NoPlaceCause), double>();
            public readonly int[] causeCounts = new int[9];
            public readonly List<(ItemPrefab, HomePlace)> noPlaceDrop = new List<(ItemPrefab, HomePlace)>();
            public int remembered;
            public int forgotByPut;
            public int forgotByRoom;
            public int answeredFromMemory;
            public readonly int[] placeBoxes = new int[3];
            public readonly int[] placeBoxesNow = new int[3];
            public readonly Dictionary<(HomePlace, StoreKind), Plan> plans = new Dictionary<(HomePlace, StoreKind), Plan>();
            public readonly Dictionary<Item, (double Until, int Hands)> reachOf = new Dictionary<Item, (double, int)>();
            public readonly Dictionary<(Item, bool), (double Until, bool Most)> openTo = new Dictionary<(Item, bool), (double, bool)>();
            public readonly HashSet<HomePlace> fewSaid = new HashSet<HomePlace>();
            public readonly List<StockLevel> roomRows = new List<StockLevel>();
            public readonly Dictionary<(HomePlace, Zone), (int Free, int Total)> roomCount = new Dictionary<(HomePlace, Zone), (int, int)>();
            public readonly HashSet<(HomePlace, Zone)> fullZones = new HashSet<(HomePlace, Zone)>();
            public readonly HashSet<ItemPrefab> homelessSaid = new HashSet<ItemPrefab>();
            public double roomNext;
            public double digestNext;
            public int linesPrinted;
            public int linesQuiet;
            public int quietSinceDigest;
            public int zonesFilled;
            public int toSalePile;
            public readonly List<(ItemPrefab Prefab, HomePlace Place, double At)> soldSince = new List<(ItemPrefab, HomePlace, double)>();
            public HomePlace salesAt;
            public readonly Dictionary<Item, Box> boxes = new Dictionary<Item, Box>();
            public readonly List<Anchor> anchors = new List<Anchor>();
            public readonly Dictionary<ItemPrefab, Zone> itemZones = new Dictionary<ItemPrefab, Zone>();
            public readonly Dictionary<Item, double> skip = new Dictionary<Item, double>();
            public readonly Dictionary<Item, double> placedByPlayer = new Dictionary<Item, double>();
            public readonly Dictionary<Item, double> decisionLogged = new Dictionary<Item, double>();
            public Submarine mapSub;
            public bool mapJoined;
            public double mapUntil = double.NegativeInfinity;
            public double nextScan;
            public double nextCargoScan;
            public int cargoCursor;
            public readonly List<Move> moves = new List<Move>();
            public int zoned;
            public int moved;
            public int failedMoves;
            public int refills;
            public int gathered;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 191;
            public int gatherCursor;
        }
    }
}
