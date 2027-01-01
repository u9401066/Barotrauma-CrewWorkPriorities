using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Last outcome of a task. No retained bot or item references.</summary>
    internal readonly struct GoalEnd
    {
        internal readonly GoalLink Goal;
        internal readonly string Status;
        internal readonly double At;
        internal readonly bool Done;
        internal readonly int Slot;
        internal GoalEnd(GoalLink goal, string status, bool done, double at, int slot)
        {
            Goal = goal;
            Status = status;
            At = at;
            Done = done;
            Slot = slot;
        }
    }

    /// <summary>Dependencies are checked on the board tick, never in an individual bot's update.</summary>
    internal static partial class WorkFeed
    {
        internal static Func<WorkKey, GoalLink> Classify;
        internal static Func<WorkKey, GoalRule> Requirement;
        internal static IReadOnlyDictionary<WorkKey, GoalEnd> Ended => Mine.ended;
        internal const double HistorySeconds = 30.0;

        private static void FinishGoalTask(FeedEntry entry, string status, bool done = false)
        {
            var goal = entry.Goal;
            // An advisory (for example a fire alarm) never created a task slot of its own.
            if (goal.Kind == GoalKind.None || entry.Offer.Advisory) { return; }
            var recent = Mine.ended;
            // A reopened key can occupy more than one slot. Only evict its most recent generation.
            int slot = Mine.cursor;
            var previous = Mine.history[slot];
            if (recent.TryGetValue(previous, out var old) && old.Slot == slot) { recent.Remove(previous); }
            Mine.history[slot] = entry.Offer.Key;
            Mine.cursor = (slot + 1) % Cap;
            recent[entry.Offer.Key] = new GoalEnd(goal, status, done, GameClock.Now, slot);
        }

        /// <summary>Refresh before dirty detection. Partners may have been assigned or interrupted since publication.</summary>
        internal static void RefreshGoals()
        {
            for (int i = 0; i < order.Count; i++)
            {
                var e = order[i];
                if (!e.IsLive) { continue; }
                var key = e.Offer.Key;
                e.Goal = Classify?.Invoke(key) ?? default;
                if (e.Rule.Condition == GoalCondition.None) { continue; }
                string wait = e.Rule.Wait();
                if (wait == e.Dependency) { continue; }
                e.Dependency = wait;
                e.Version = ++Mine.version;
                Journal.Note(Journal.Board, $"{e.Offer.Label}：{wait ?? "前置條件已滿足"}");
                if (wait != null && WorkBoard.IsOn(key.Kind) && Leases.Holder(key) is BoardLease held)
                {
                    Leases.Release(held, LeaseEnd.Preempted, wait);
                }
            }
        }
    }
}
