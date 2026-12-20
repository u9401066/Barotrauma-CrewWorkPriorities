// contract 2.22.10 C0 (SPEC-2.22.10 §3.7, §4.1, D-10.10). Owner after fan-out: K1 (the board-side reasons; the packages set
// theirs on their dead letters). Append only: the numbers are the index of Board/Journal/WhyWords.cs' tables. Pure: an enum.
// C0 addition to the spec's list: Hurt (the departure's "受傷" reason, §3.3 A-10.4), appended last so the spec's values keep
// their order.
namespace CrewWorkPriorities
{
    /// <summary>
    /// Why nobody does a piece of work, or why a crew member is not where the work wants him (2.22.10 §3.7): a dead letter's
    /// reason and the departure's "not back" reason as a typed id, so the spoken word comes from the line table in the
    /// speech language (WhyWords) and only the journal keeps the free Traditional Chinese detail.
    /// </summary>
    internal enum WhyId : byte
    {
        /// <summary>No reason given (a dead letter spoken with it fails self-check 文字 (a)).</summary>
        None = 0,
        /// <summary>Everyone who could go is on other work.</summary>
        Busy,
        /// <summary>Nobody can go at all (no able crew member).</summary>
        Nobody,
        /// <summary>No path: the place cannot be reached.</summary>
        Unreachable,
        /// <summary>Not skilled enough.</summary>
        NoSkill,
        /// <summary>No tool for it.</summary>
        NoTool,
        /// <summary>No diving gear.</summary>
        NoGear,
        /// <summary>Not enough air.</summary>
        NoAir,
        /// <summary>Too dangerous (above the kind's risk cap).</summary>
        Danger,
        /// <summary>In a line of fire (a turret's lane).</summary>
        Lane,
        /// <summary>The stay-inside window (enemy turrets in range).</summary>
        StayInside,
        /// <summary>Under a player's order.</summary>
        Ordered,
        /// <summary>Down (unconscious or incapacitated).</summary>
        Downed,
        /// <summary>A rule keeps the crew away (a medical.xml rule, a ban).</summary>
        Rule,
        /// <summary>Waiting for cover.</summary>
        Cover,
        /// <summary>Saving someone (a Life lease).</summary>
        Saving,
        /// <summary>No fuel for it (welding fuel).</summary>
        NoFuel,
        /// <summary>What it needs is already given to other work (every extinguisher at another fire).</summary>
        Given,
        /// <summary>A reason none of these names.</summary>
        Other,
        /// <summary>C0 addition (§3.3): hurt and needing care (the departure's 受傷).</summary>
        Hurt,
        /// <summary>2.22.10 review (departure-5): still on the way (the departure's walk aboard is running).</summary>
        OnTheWay,
        /// <summary>2.22.10 recheck 4 (r4a-2): someone could go, but going now saves no more than going later (no gain now).</summary>
        NotNow,
        /// <summary>2.22.10 recheck 4 (r4a-2): someone could go, but the stock it would use up is the largest cost.</summary>
        Costly,
    }
}
