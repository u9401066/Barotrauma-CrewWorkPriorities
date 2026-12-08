using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>When an entry applies (when="combat undocked"): all of them have to hold (<see cref="WorldState.Holds"/>).</summary>
    [Flags]
    internal enum Cond
    {
        None = 0,
        Combat = 1,
        Peace = 2,
        Docked = 4,
        Undocked = 8,
        Outpost = 16,
        NonOutpost = 32,
        Boarded = 64,
        NotBoarded = 128,
        /// <summary>Docked at our own station (2.20.6, <see cref="WorldState.AtHome"/>); outpost and nonoutpost keep their meaning.</summary>
        Home = 256
    }

    /// <summary>&lt;Task&gt;: one kind of work on a profile's list (an order, its option, the device it's about).</summary>
    internal sealed class TaskEntry
    {
        public Identifier Order;
        public Identifier Option;
        public Identifier TargetTag;
        public float? Priority;
        public Cond When;
        public bool IsFallback;

        public string Key => (Option.IsEmpty ? Order.Value : $"{Order}:{Option}") + (TargetTag.IsEmpty ? "" : $"@{TargetTag}");

        public bool Matches(AIObjective objective)
        {
            if (objective == null || objective.Identifier != Order) { return false; }
            if (!Option.IsEmpty && objective.Option != Option) { return false; }
            if (TargetTag.IsEmpty) { return true; }
            return objective is AIObjectiveOperateItem op && op.Component?.Item != null && op.Component.Item.HasTag(TargetTag);
        }

        public bool Overlaps(Identifier order, Identifier option) =>
            Order == order && (Option.IsEmpty || option.IsEmpty || Option == option);

        public override string ToString()
        {
            string s = Option.IsEmpty ? Order.Value : $"{Order}({Option})";
            if (!TargetTag.IsEmpty) { s += $"@{TargetTag}"; }
            if (When != Cond.None) { s += $"[{When}]"; }
            return s;
        }
    }
}
