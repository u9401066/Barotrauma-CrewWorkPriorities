using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.26.0: a run that fetches one thing and brings it to one place, told by the feature's own objective (the board names no
    /// feature): with the thing in the bot's hands the work lies where it goes, not where it lay (Leases.GoalOf).
    /// </summary>
    internal interface ICarryRun
    {
        /// <summary>The thing it carries.</summary>
        Item Carried { get; }
        /// <summary>The room it brings it to (null: not known now).</summary>
        Hull CarriedTo { get; }
    }
}
