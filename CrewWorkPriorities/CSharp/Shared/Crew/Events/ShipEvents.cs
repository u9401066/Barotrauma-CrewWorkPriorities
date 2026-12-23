// contract 2.22.2 C0 (SPEC-2.22.2.md §2.8, ADDENDUM §7.2). Frozen after C0 (kinds are appended at the end, never renumbered).
// Publishers live in the packages' own files (K2: HullDamaged, FireStarted, HullFlooded, FireOut, DockingChanged,
// LeaseEnded, OfferChanged; K3: CharacterDied, ItemPut, OrderChanged, DoorChanged, LanesChanged, RouteAvoided, StayWindow,
// IncidentChanged through IncidentBook; K1: StockChanged; GapChanged: K2's Senses). Consumers keep their own cursor.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What happened aboard (SPEC-2.22.2 §2.8 and ADDENDUM §7.2).</summary>
    internal enum ShipEventKind : byte
    {
        /// <summary>A hull took damage (a new breach or a hit).</summary>
        HullDamaged = 0,
        /// <summary>A fire started.</summary>
        FireStarted,
        /// <summary>Someone died.</summary>
        CharacterDied,
        /// <summary>An item was put into an inventory.</summary>
        ItemPut,
        /// <summary>A player's order to a bot changed.</summary>
        OrderChanged,
        /// <summary>A lease ended.</summary>
        LeaseEnded,
        /// <summary>An offer appeared, changed its stake or clock band, or went.</summary>
        OfferChanged,
        /// <summary>
        /// A stock's count changed (the snapshot). Reserved since 2.22.10 (review spec-14): consumed (DirtyArea.Items) but no
        /// publisher raises it yet; the ledger's recount is the planned one (2.23, the stock-targets single source).
        /// </summary>
        StockChanged,
        /// <summary>A door opened or closed.</summary>
        DoorChanged,
        /// <summary>A gap's opening crossed 0.9, or a new breach.</summary>
        GapChanged,
        /// <summary>A hull's water crossed 50 % or 95 %.</summary>
        HullFlooded,
        /// <summary>A fire went out.</summary>
        FireOut,
        /// <summary>A docking changed (the topology).</summary>
        DockingChanged,
        /// <summary>Our turrets' firing lanes changed.</summary>
        LanesChanged,
        /// <summary>An outside edge was added to or dropped from the avoided memory.</summary>
        RouteAvoided,
        /// <summary>The stay-inside window opened or closed.</summary>
        StayWindow,
        /// <summary>An incident changed state.</summary>
        IncidentChanged,
    }

    /// <summary>One event: its kind, the entity and hull it is about (0: none), a value, and the game time.</summary>
    internal readonly struct ShipEvent
    {
        /// <summary>The kind.</summary>
        public readonly ShipEventKind Kind;
        /// <summary>The entity it is about (0: none).</summary>
        public readonly int Entity;
        /// <summary>The hull it is in (0: none).</summary>
        public readonly int Hull;
        /// <summary>A value (the water fraction, the fire size; 0: none).</summary>
        public readonly float Value;
        /// <summary>Game seconds.</summary>
        public readonly double At;

        /// <summary>An event.</summary>
        public ShipEvent(ShipEventKind kind, int entity, int hull, float value, double at)
        {
            Kind = kind;
            Entity = entity;
            Hull = hull;
            Value = value;
            At = at;
        }
    }

    /// <summary>
    /// The ship's event bus (SPEC-2.22.2 §2.8): a ring of the last 1024 events, main thread only, no allocation after start.
    /// Publish also marks the kind's dirty area (<see cref="Dirty"/>). A consumer reads with its own cursor.
    /// </summary>
    internal static partial class ShipEvents
    {
        /// <summary>How many events the ring keeps.</summary>
        public const int Capacity = 1024;
        /// <summary>The ring.</summary>
        private static ShipEvent[] ring => Mine.ring;
        /// <summary>How many events were published since the round started (the next event's sequence number).</summary>
        private static ref long published => ref Mine.published;

        /// <summary>Events published this round.</summary>
        public static long Published => published;

        /// <summary>Publishes an event now and marks its dirty area.</summary>
        public static void Publish(ShipEventKind kind, int entity = 0, int hull = 0, float value = 0f)
        {
            ring[published % Capacity] = new ShipEvent(kind, entity, hull, value, GameClock.Now);
            published++;
            Dirty.Mark(AreaOf(kind));
        }

        /// <summary>
        /// Adds the events since <paramref name="cursor"/> to <paramref name="into"/> and moves the cursor to the end; returns
        /// how many were lost because the ring overflowed since the cursor.
        /// </summary>
        public static int Read(ref long cursor, List<ShipEvent> into)
        {
            if (cursor > published) { cursor = published; }
            long from = cursor, lost = 0;
            if (published - from > Capacity) { lost = published - from - Capacity; from = published - Capacity; }
            for (long i = from; i < published; i++) { into?.Add(ring[i % Capacity]); }
            cursor = published;
            return (int)lost;
        }

        /// <summary>The dirty area an event kind marks.</summary>
        public static DirtyArea AreaOf(ShipEventKind kind) => kind switch
        {
            ShipEventKind.HullDamaged or ShipEventKind.DoorChanged or ShipEventKind.GapChanged or ShipEventKind.HullFlooded => DirtyArea.Damage,
            ShipEventKind.FireStarted or ShipEventKind.FireOut => DirtyArea.Fire,
            ShipEventKind.CharacterDied => DirtyArea.Crew | DirtyArea.Medical,
            ShipEventKind.ItemPut or ShipEventKind.StockChanged => DirtyArea.Items,
            ShipEventKind.OrderChanged => DirtyArea.Orders,
            ShipEventKind.DockingChanged => DirtyArea.Crew | DirtyArea.Board,
            _ => DirtyArea.Board,
        };

        /// <summary>The module: its round reset only (published by the packages' own files).</summary>
        internal static Module Register() => new Module("船上事件")
        {
            Reset = Reset,
        };

        /// <summary>Round start: forgets every event (cursors from before read nothing).</summary>
        internal static void Reset()
        {
            published = 0;
            Dirty.Reset();
        }
    }
}
