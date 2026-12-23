// 2.25.0 W3: what the board knows about an idle bot: its longer walk to a chore (IdleWalk), and why an open task isn't its work.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The board and the idle: the walk they may make, and why they don't do an open task.</summary>
    internal static partial class WorkBoard
    {
        /// <summary>How near an idle bot came to doing an open task (the lowest names the reason of its idle time).</summary>
        internal enum Undone
        {
            /// <summary>It could have: a worthwhile bid, no grant.</summary>
            NotGiven = 0,
            /// <summary>It could, but it wasn't worth it (the walk, the risk).</summary>
            NotWorth,
            /// <summary>The job itself says no to this bot (can't open it, no room, no way).</summary>
            Unable,
            /// <summary>The bot isn't free for it (not aboard, tethered, resting).</summary>
            NotFree,
            /// <summary>The publisher holds it back.</summary>
            Held,
        }

        /// <summary>
        /// Set by App/Wiring: why a kind's cost is infinite for a bot, in words (null: no way there). The kinds with a Cost and
        /// no Appraise (home jobs) give no reason of their own.
        /// </summary>
        internal static Func<Character, WorkOffer, string> CostWhy = (bot, offer) => null;

        /// <summary>
        /// The bot does nothing now and holds no lease; or it holds this very task: its cell stays what it was granted for, or the
        /// next idle bot, farther off, would outbid it a second later.
        /// </summary>
        private static bool IdlesFor(Character bot, WorkKey key)
        {
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null) { return false; }
            if (Leases.Of(bot) is BoardLease lease) { return lease.Key.Equals(key); }
            return manager.CurrentObjective is not AIObjective now || Roster.IdleLike(now);
        }

        /// <summary>The cell of a chore or upkeep for a bot that is idle (<see cref="IdleWalk"/>); any other cell as it is.</summary>
        private static CellTerms IdleCell(Character bot, in WorkOffer offer, in CellTerms cell, float seconds) =>
            !Fixes.IdleWalk.On || offer.Class < WorkClass.Upkeep || cell.Block != null || !IdlesFor(bot, offer.Key) ? cell : IdleWalk.Of(cell, seconds, Weights.Default);

        /// <summary>
        /// Why the bot isn't doing this open task, as of the last solve (null: not a task of the board's, somebody's, or meant for
        /// another: pinned to him, or a caregiver's while this bot is none, 2.26.0). The words are the board's own;
        /// <paramref name="how"/> says how near it came.
        /// </summary>
        internal static string WhyUndone(Character bot, FeedEntry entry, out Undone how)
        {
            how = Undone.Held;
            var offer = entry.Offer;
            var key = offer.Key;
            if (offer.Advisory || (offer.PinnedTo != 0 && offer.PinnedTo != bot.ID) || !IsOn(key.Kind) || Leases.Holder(key)?.Bot != null) { return null; }
            // On 12-23 a fifth of the crew's idle time read "the ward round: not a medic".
            if ((offer.Needs & WorkNeeds.Caregiver) != 0 && !WorldState.IsCaregiver(bot)) { return null; }
            var spec = Executor.Spec(key.Kind);
            if (spec.Solver != KindSolver.Board) { return null; }
            if (entry.State == FeedState.Blocked) { return string.IsNullOrEmpty(entry.Why) ? "工作被擋住" : entry.Why; }
            if (cells.TryGetValue((bot.ID, key), out var cell))
            {
                if (cell.Block == null && !float.IsNegativeInfinity(cell.Total))
                {
                    how = cell.Total > 0f ? Undone.NotGiven : Undone.NotWorth;
                    return cell.Total > 0f ? "能做，但沒派到" : cell.Risk > 0f && cell.Total + cell.Time <= 0f ? "太危險，不值得" : "太遠，不划算";
                }
                how = Undone.Unable;
                return (cell.Block == Value.NoWay ? CostWhy(bot, offer) : null) ?? cell.Block ?? Value.NoWay;
            }
            how = Undone.NotFree;
            var need = spec.NeedOf?.Invoke(offer) ?? FreeNeed.For(offer);
            return Roster.WhyNot(bot, need) ?? "先給船上的人，或還沒算到";
        }
    }
}
