using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 分區收納 (zoned storage). Vanilla puts an item into the container with the best label (restricted to it 10,
    /// preferred 5, secondary 2, anything 1, fallback locker 0.5) times how close it is to the bot, so whatever has no
    /// label of its own ends up in the locker nearest to where the bot happened to be, and nobody finds it again.
    /// Here every storage cabinet at home (the crew sub, and our own station while it is joined, each a place of its own)
    /// belongs to a zone by where it is: the room's name (medbay, engine room, command room, airlock, armory, cargo...),
    /// else the devices in its room (medical fabricator or medicine cabinet, fabricator or deconstructor, reactor or engine,
    /// nav terminal, diving lockers or docking port or a door to the sea, weapon holder or ammo shelf), else the nearest
    /// such device within <see cref="Settings.Range"/>; cabinets right next to a fabricator or deconstructor are the
    /// workshop's whatever the room is called. Since 2.20.7 each kind of stock (<see cref="StoreKind"/>: medicine, diving
    /// spares, fuel rods, ammo, tools, materials...) has one main cabinet per place, kept on the cabinet as a tag across
    /// rounds, and <see cref="HomeFor"/> is the one answer to "where does this go" for every put-away path: the main
    /// cabinet, then the overflow nearest to it (not to the bot). In peace idle bots also gather scattered stock back to
    /// its main cabinet, a couple of moves at a time crew-wide (Storage.Gather.cs).
    /// </summary>
    internal static partial class Storage
    {
        internal static Module Register() => new Module("分區收納")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Storage", Settings.Load) },
            Patches = p =>
            {
                // Which container a managed bot puts things into.
                p.Patch(typeof(HumanAIController), nameof(HumanAIController.FindSuitableContainer), typeof(Storage), prefix: nameof(FindContainerPrefix),
                    args: new[] { typeof(Character), typeof(Item), typeof(List<Item>), typeof(int).MakeByRefType(), typeof(Item).MakeByRefType() });
                // What a player put into a container stays there: 2.22.2 M4, seen by Ownership's one put observer (Inventory.PutItem).
            }
        };

        private static readonly string[] ZoneNames = { "未分區", "醫療區", "工作檯", "工程區", "主控室", "出入口", "軍械", "貨艙" };
        internal static string Name(Zone zone) => ZoneNames[(int)zone];

        private const double MapInterval = 60.0;
        private const double ScanInterval = 30.0;
        private const double MoveTimeout = 120.0;
        private const double SkipTime = 1200.0;
        private const double DecisionLogHold = 60.0;
        /// <summary>A move is only worth it when the target scores at least this many times the current container.</summary>
        private const float MoveGain = 2f;

        private sealed class Box
        {
            public Item Item;
            public ItemContainer Container;
            public Zone Zone;
            /// <summary>1 next to the zone's device, down to 0.7 far from it.</summary>
            public float Near = 1f;
            public string Why;
            /// <summary>Not fixed furniture: a crate on a shelf or on the floor (it takes only a kind already in it, last of all).</summary>
            public bool Mobile;
            /// <summary>Which home place the cabinet is in (each has its own plan).</summary>
            public HomePlace Place;
        }

        private sealed class Anchor
        {
            public Zone Zone;
            public Hull Hull;
            public Vector2 Pos;
            /// <summary>3 room name, 2 device, 1 labelled container / door to the sea.</summary>
            public int Rank;
            public string Name;
        }

        private sealed class Move
        {
            /// <summary>The bot carrying it now (null: wanted, not under way; 2.22.7: the board job's run).</summary>
            public Character Bot;
            /// <summary>2.22.7: its board job (built once), when the pass found it, its run timed out, and a sale-pile move.</summary>
            public BoardJob Job;
            /// <summary>2.22.7: when the restock pass found it (a wanted move older than two scans is dropped).</summary>
            public double WantAt;
            /// <summary>2.22.7: the run was ended by its timeout (a failure, not an interruption).</summary>
            public bool TimedOut;
            /// <summary>2.22.7: surplus carried to the sale pile (RemedyKind.SalePile), not a zone move.</summary>
            public bool Sale;
            public AIObjectiveMoveItem Objective;
            public Item Item;
            public Box From, To;
            public Zone Want;
            public double Started;
            /// <summary>Taking a spent tank/cell to a shelf or dock, not a zone move.</summary>
            public bool Refill;
            /// <summary>Taking a topped-up one off a full shelf/dock to make room for a spent one.</summary>
            public bool Rotate;
            /// <summary>Gathering scattered stock toward its main cabinet (consolidation), and how many items.</summary>
            public bool Gather;
            public int Count;
            /// <summary>Where it goes, in words (the main cabinet, the same stack, its zone...).</summary>
            public string Toward;
            /// <summary>FIXPLAN-1218 S7-1: how far the target was from the item when the run started (pixels).</summary>
            public float StartGap;
        }

        private static readonly Dictionary<Item, Box> boxes = new Dictionary<Item, Box>();
        private static readonly List<Anchor> anchors = new List<Anchor>();
        private static readonly Dictionary<ItemPrefab, Zone> itemZones = new Dictionary<ItemPrefab, Zone>();
        private static readonly Dictionary<Item, double> skip = new Dictionary<Item, double>();
        /// <summary>Items a player put into a container this round: left where they are.</summary>
        private static readonly Dictionary<Item, double> placedByPlayer = new Dictionary<Item, double>();
        private static readonly Dictionary<Item, double> decisionLogged = new Dictionary<Item, double>();
        /// <summary>On an item a player put into a storage container: saved with the sub, so it holds across rounds.</summary>
        private static readonly Identifier PlacedTag = "cwpplayerplaced".ToIdentifier();
        private static Submarine mapSub;
        private static bool mapJoined;
        private static double mapUntil = double.NegativeInfinity;
        private static double nextScan;
        /// <summary>
        /// Moves wanted or under way (reshelving, refills, gathering; 2.22.7 the sale pile), at most <see cref="Settings.Moves"/>
        /// under way crew-wide. 2.22.7: each one is a board job's state (Storage.Board.cs), not a trip table: its run is the
        /// actuator's, its end the job's Closed.
        /// </summary>
        private static readonly List<Move> moves = new List<Move>();
        private static int zoned, moved, failedMoves, refills, gathered;

        public static void Reset()
        {
            boxes.Clear();
            anchors.Clear();
            itemZones.Clear();
            skip.Clear();
            placedByPlayer.Clear();
            decisionLogged.Clear();
            mapSub = null;
            mapJoined = false;
            mapUntil = double.NegativeInfinity;
            nextScan = 0;
            gathering = null;
            moves.Clear();
            zoned = moved = failedMoves = refills = gathered = 0;
            itemKinds.Clear();
            plans.Clear();
            reasons.Clear();
            unreachable.Clear();
            handedBack.Clear();
            ResetHarbor();
            ResetRoom();
            ResetCold();
            // 2.22.7 F1 (FIXPLAN-1218 S7-1, S7-4): the shared "nowhere" memory and the main cabinets' full clocks.
            ResetNoPlace();
            ResetMains();
        }
    }
}
