namespace CrewWorkPriorities
{
    /// <summary>Scope plus subject identifies a goal inside a single crew. Zero is a ship-wide operation.</summary>
    internal enum GoalKind
    {
        None, Care, Battle, Sortie, Fire, Leak, Flood, Power, Repair, Door, Restore, Battery,
        Supply, Request, Nest, Salvage, Station, Departure, Watch, Armory, Refit, Stock, Cargo, Survey, Protection, Cleanup, Clinic, Dialogue
    }

    /// <summary>Role is for people. Never match tasks by the label, room name or role text.</summary>
    internal readonly struct GoalLink
    {
        internal readonly GoalKind Kind;
        internal readonly int Target;
        internal readonly string Role;
        internal readonly string StockKey;

        internal GoalLink(GoalKind kind, int target, string role, string stockKey = null)
        {
            Kind = kind;
            Target = target;
            Role = role;
            StockKey = stockKey;
        }
    }

    /// <summary>Positive requirements and conflicting operations are different dependencies.</summary>
    internal enum GoalCondition { None, NeedsHand, WaitForRelease }

    /// <summary>A dependency on one exact key. Only its publisher can decide that work is complete.</summary>
    internal readonly struct GoalRule
    {
        internal readonly WorkKey Other;
        internal readonly GoalCondition Condition;
        internal readonly string Why;

        internal GoalRule(WorkKey other, GoalCondition condition, string why)
        {
            Other = other;
            Condition = condition;
            Why = why;
        }

        internal string Wait()
        {
            if (Condition == GoalCondition.None) { return null; }
            var lease = Leases.Holder(Other);
            bool working = OpenWork.CareHolder(lease) != null && lease.State != LeaseState.Relieving;
            bool open = WorkFeed.TryGet(Other, out var entry) && entry.IsLive;
            return WaitFor(open, working, open && entry.State == FeedState.Blocked);
        }

        internal string WaitFor(bool open, bool working, bool blocked)
        {
            if (Condition == GoalCondition.None) { return null; }
            if (Condition == GoalCondition.NeedsHand) { return open && working && !blocked ? null : Why; }
            return open || working ? Why : null;
        }
    }
}
