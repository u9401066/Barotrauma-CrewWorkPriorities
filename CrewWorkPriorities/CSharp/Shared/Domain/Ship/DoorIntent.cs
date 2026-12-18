// contract 2.22.8 C0 (SPEC-2.22.8 §3.2, §4.1). Owner after fan-out: K2 (DoorJob). The shape is frozen: fields may be added at
// the end, none renamed. Pure: BCL and this mod's Domain types only, no game type, no clock (the time is a field).
namespace CrewWorkPriorities
{
    /// <summary>What a door publisher wants a door to be (2.22.8 §3.2).</summary>
    internal enum DoorWant : byte
    {
        /// <summary>No intent (an empty one).</summary>
        None = 0,
        /// <summary>Open it.</summary>
        Open,
        /// <summary>Close it.</summary>
        Close,
    }

    /// <summary>Why a publisher wants a door moved (2.22.8 §3.2): the publishers of the DoorJob table, one value each.</summary>
    internal enum DoorWhy : byte
    {
        /// <summary>DoorControl: the watertight door between a flooding and a dry room.</summary>
        Flood = 0,
        /// <summary>DoorControl.Fire: closing around a fire.</summary>
        Fire,
        /// <summary>PressureDoors: a cleared flooding compartment's boundary.</summary>
        Pressure,
        /// <summary>Recovery.Doors: reopening after the incident.</summary>
        Restore,
        /// <summary>Doorways.Patrol: a door left open (also one the crew opened and left).</summary>
        Patrol,
        /// <summary>BuddyAid: opening for a person stuck behind it.</summary>
        Rescue,
        /// <summary>BattleDoors: a remote close or open in a fight.</summary>
        Battle,
    }

    /// <summary>
    /// One publisher's intent on one door this second (2.22.8 §3.2): what it wants, the layer and expected lives of the
    /// reason, which publisher (<see cref="Why"/>), a publisher-defined source id (the room, the gap or the incident key) and
    /// the game seconds it was published. The arbiter (DoorIntents, K2) keeps them per door and picks one with
    /// <see cref="DoorRules.Pick"/>.
    /// </summary>
    internal readonly struct DoorIntent
    {
        /// <summary>Open or close.</summary>
        public readonly DoorWant Want;
        /// <summary>The layer of the reason (Life outranks Ship outranks Rest).</summary>
        public readonly Layer Layer;
        /// <summary>Expected lives at stake (the tie-break within a layer).</summary>
        public readonly float Lives;
        /// <summary>The publisher.</summary>
        public readonly DoorWhy Why;
        /// <summary>The publisher's own source id (a room, a gap, an incident key); 0 when none.</summary>
        public readonly int Source;
        /// <summary>Game seconds it was published.</summary>
        public readonly double At;

        /// <summary>Builds an intent.</summary>
        public DoorIntent(DoorWant want, Layer layer, float lives, DoorWhy why, int source, double at)
        {
            Want = want;
            Layer = layer;
            Lives = lives;
            Why = why;
            Source = source;
            At = at;
        }

        /// <summary>No intent (Want None).</summary>
        public bool IsEmpty => Want == DoorWant.None;
    }
}
