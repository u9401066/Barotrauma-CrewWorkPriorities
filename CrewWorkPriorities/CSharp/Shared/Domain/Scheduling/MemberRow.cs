// target: CrewWorkPriorities/CSharp/Shared/Domain/Scheduling/MemberRow.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP1 core-domain. Pure: BCL only, no game type, no clock.
namespace CrewWorkPriorities
{
    /// <summary>Whether a member can work, and at what (from Casualty, Neurotrauma's off-duty rule, being down).</summary>
    internal enum MemberFitness
    {
        /// <summary>Fit for anything.</summary>
        Fit,
        /// <summary>Light duty: Life work and its own care only.</summary>
        LightDuty,
        /// <summary>Off duty: its own care only (a hard rule, personality never overrides it).</summary>
        OffDuty,
        /// <summary>Down or dead.</summary>
        Down,
    }

    /// <summary>Whether a member is free for the board right now.</summary>
    internal enum MemberAvail
    {
        /// <summary>Free for the board.</summary>
        Free,
        /// <summary>Under a player order: never matched, its leases are parked (I2).</summary>
        Ordered,
        /// <summary>In a reflex (fleeing, leaving a fire or a blast, the suit run, a self-rescue): leases parked, not fought over (I3).</summary>
        Reflex,
        /// <summary>Outside the board's area (open water, a wreck, a foreign station).</summary>
        Away,
    }

    /// <summary>
    /// 2.22.5 (C0, ROADMAP §3.9 "BotStates signals from MemberRow", 2.22.4 spec-15): the checks the row's Fitness and Avail
    /// mask, each kept apart (Down hides Unfit, Ordered hides Reflex), so the crew member's machine can read them from the row.
    /// </summary>
    [System.Flags]
    internal enum MemberBits : byte
    {
        /// <summary>None of them (also: not filled, before K3 fills them).</summary>
        None = 0,
        /// <summary>Down or dead (Character.IsIncapacitated / IsUnconscious / IsDead).</summary>
        Down = 1,
        /// <summary>Unfit for work (Roster.Unfit), whether or not it is also down.</summary>
        Unfit = 2,
        /// <summary>Under a player's order (Roster.Ordered).</summary>
        Ordered = 4,
        /// <summary>In a reflex (Roster.InReflex), whether or not it is also ordered.</summary>
        Reflex = 8,
    }

    /// <summary>What a player is observed doing (PlayerWatch); a player is never assigned, only counted.</summary>
    internal enum PlayerDoing
    {
        /// <summary>Nothing the board counts.</summary>
        Nothing,
        /// <summary>At the main sub's helm (steering or the navigation terminal selected).</summary>
        Helm,
        /// <summary>At a turret's controls.</summary>
        Turret,
        /// <summary>At a reactor's controls.</summary>
        Reactor,
        /// <summary>Treating, doing CPR on or dragging a patient.</summary>
        Patient,
        /// <summary>Welding a known breach.</summary>
        Welding,
        /// <summary>Repairing a device (vanilla's current fixer).</summary>
        Repairing,
        /// <summary>At a fabricator or deconstructor.</summary>
        Fabricator,
        /// <summary>Outside the sub.</summary>
        Outside,
    }

    /// <summary>
    /// One crew member as the board sees it, rebuilt once a second: a managed bot, or an observed player (never assigned).
    /// Ids are game entity ids; positions are world pixels.
    /// </summary>
    internal readonly struct MemberRow
    {
        /// <summary>The character's entity id.</summary>
        public readonly int Id;
        /// <summary>A human player (observed only).</summary>
        public readonly bool IsPlayer;
        /// <summary>Entity id of the room it is in (0: outside or none).</summary>
        public readonly int HullId;
        /// <summary>World x, pixels.</summary>
        public readonly float X;
        /// <summary>World y, pixels.</summary>
        public readonly float Y;
        /// <summary>Whether it can work.</summary>
        public readonly MemberFitness Fitness;
        /// <summary>Whether the board may use it.</summary>
        public readonly MemberAvail Avail;
        /// <summary>Medical skill.</summary>
        public readonly float Medical;
        /// <summary>Weapons skill.</summary>
        public readonly float Weapons;
        /// <summary>The better of mechanical and electrical skill (repairs, the reactor).</summary>
        public readonly float Engineering;
        /// <summary>Helm skill.</summary>
        public readonly float Helm;
        /// <summary>Both hands free.</summary>
        public readonly bool Hands;
        /// <summary>Wears a diving suit.</summary>
        public readonly bool Suited;
        /// <summary>Carries a usable weapon.</summary>
        public readonly bool Armed;
        /// <summary>For a player: what it is doing; for a bot: Nothing.</summary>
        public readonly PlayerDoing Doing;
        /// <summary>For a player: entity id of what it is doing it at (helm, turret, reactor, patient, hull); 0 otherwise.</summary>
        public readonly int DoingTarget;
        /// <summary>The personality trait's identifier ("fearful", ...); empty for a player or an unknown trait.</summary>
        public readonly string Trait;
        /// <summary>2.22.5 (C0; K3 fills it in Roster.BotRow): the unmasked Down/Unfit/Ordered/Reflex checks (None for a player).</summary>
        public readonly MemberBits Bits;

        /// <summary>Builds a row.</summary>
        public MemberRow(int id, bool isPlayer, int hullId, float x, float y, MemberFitness fitness, MemberAvail avail, float medical, float weapons,
            float engineering, float helm, bool hands, bool suited, bool armed, PlayerDoing doing = PlayerDoing.Nothing, int doingTarget = 0, string trait = "",
            MemberBits bits = MemberBits.None)
        {
            Bits = bits;
            Id = id;
            IsPlayer = isPlayer;
            HullId = hullId;
            X = x;
            Y = y;
            Fitness = fitness;
            Avail = avail;
            Medical = medical;
            Weapons = weapons;
            Engineering = engineering;
            Helm = helm;
            Hands = hands;
            Suited = suited;
            Armed = armed;
            Doing = doing;
            DoingTarget = doingTarget;
            Trait = trait ?? "";
        }

        /// <summary>A bot the board may give work to now (never a player).</summary>
        public bool Assignable => !IsPlayer && Avail == MemberAvail.Free && Fitness != MemberFitness.Down;
    }
}
