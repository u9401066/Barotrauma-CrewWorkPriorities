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
    /// Here every storage container of our sub belongs to a zone by where it is: the room's name (medbay, engine room,
    /// command room, airlock, armory, cargo...), else the devices in its room (medical fabricator or medicine cabinet,
    /// fabricator or deconstructor, reactor or engine, nav terminal, diving lockers or docking port or a door to the
    /// sea, weapon holder or ammo shelf), else the nearest such device within <see cref="Settings.Range"/>.
    /// Items belong to a zone by their own category (any mod): medicine → medical, diving gear and oxygen → airlock,
    /// weapons and ammo → armory, tools, welding fuel and materials → workshop (near the fabricator), fuel and
    /// electrical parts → engineering. A managed bot putting something away (vanilla cleanup, tidying, unequipping)
    /// picks by label × zone × "same kind already in there" × fixed (not a loose crate) × distance: a label still wins,
    /// the zone decides among the unlabeled lockers, and inside the zone the one next to its device comes first.
    /// In peace an idle bot also takes one item that sits in another zone's container (not a labelled spot, not one a
    /// player put there this round) to its own zone, one move at a time for the whole crew.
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
                // What a player put into a container stays there.
                p.Patch(typeof(ItemInventory), nameof(ItemInventory.TryPutItem), typeof(Storage), postfix: nameof(PlayerPutPostfix),
                    args: new[] { typeof(Item), typeof(int), typeof(bool), typeof(bool), typeof(Character), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
                p.Patch(typeof(ItemInventory), nameof(ItemInventory.TryPutItem), typeof(Storage), postfix: nameof(PlayerPutPostfix),
                    args: new[] { typeof(Item), typeof(Character), typeof(IEnumerable<InvSlotType>), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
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
            public bool Mobile;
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
            public Character Bot;
            public AIObjectiveMoveItem Objective;
            public Item Item;
            public Box From, To;
            public Zone Want;
            public double Started;
            /// <summary>Taking a spent tank/cell to a shelf or dock, not a zone move.</summary>
            public bool Refill;
            /// <summary>Taking a topped-up one off a full shelf/dock to make room for a spent one.</summary>
            public bool Rotate;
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
        private static double mapUntil = double.NegativeInfinity;
        private static double nextScan;
        private static Move move;
        private static int zoned, moved, failedMoves, refills;

        public static void Reset()
        {
            boxes.Clear();
            anchors.Clear();
            itemZones.Clear();
            skip.Clear();
            placedByPlayer.Clear();
            decisionLogged.Clear();
            mapSub = null;
            mapUntil = double.NegativeInfinity;
            nextScan = 0;
            move = null;
            zoned = moved = failedMoves = refills = 0;
        }
    }
}
