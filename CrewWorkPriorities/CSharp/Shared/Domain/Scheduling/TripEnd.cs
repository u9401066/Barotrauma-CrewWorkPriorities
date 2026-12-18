// 2.22.7 C0 (SPEC-2.22.7 §3.8, §4.1): the executor trip table's ending (moved from Work/Scheduling/Managed.Endings.cs, where
// it was ManagedEnd; values and order unchanged) and its map to EndCause. Pure: BCL only. K2 makes BoardJobs' ends read the
// map; until then nothing calls EndCauses.Of.
namespace CrewWorkPriorities
{
    /// <summary>How a CWP trip ended (the executor's trip table, Executor.Trips.EndOf).</summary>
    internal enum TripEnd
    {
        /// <summary>Still on the bot's list.</summary>
        Running,
        /// <summary>Vanilla marked it done.</summary>
        Completed,
        /// <summary>It gave up itself (no way there, nothing to take, the target gone or full...).</summary>
        Abandoned,
        /// <summary>A new objective of the same type took its place (vanilla keeps one per type).</summary>
        Replaced,
        /// <summary>Dropped by the trip table's Prune: its condition (peace...) no longer holds.</summary>
        Pruned,
        /// <summary>Dropped for something more important (Prune with a floor, or removed while a higher priority ran).</summary>
        Preempted,
        /// <summary>Taken off the list by some feature, nothing more urgent running.</summary>
        Removed,
        /// <summary>Its owner took it off after too long.</summary>
        TimedOut
    }

    /// <summary>2.22.7 (C0, §3.8): a trip's ending as a lease's end cause.</summary>
    internal static partial class EndCauses
    {
        /// <summary>
        /// The end cause of a trip's ending (SPEC-2.22.7 §3.8): Completed → Done, Abandoned → Failed, Replaced → Outranked, Pruned →
        /// Revoked, Preempted → Outranked, Removed → Revoked, TimedOut → Stalled; Running → Unknown (not ended).
        /// </summary>
        public static EndCause Of(TripEnd end) => end switch
        {
            TripEnd.Completed => EndCause.Done,
            TripEnd.Abandoned => EndCause.Failed,
            TripEnd.Replaced => EndCause.Outranked,
            TripEnd.Pruned => EndCause.Revoked,
            TripEnd.Preempted => EndCause.Outranked,
            TripEnd.Removed => EndCause.Revoked,
            TripEnd.TimedOut => EndCause.Stalled,
            _ => EndCause.Unknown,
        };
    }
}
