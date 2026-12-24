using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The holder of a task in the clearing. 2.23.1 (play 12-22: "多的搬去哨站" changed hands every second among three bots, 67
    /// hand-overs with "原本 …：沒出價" in the session): the job itself made its holder unfit for it (the trip it runs counted as
    /// "on a trip", its own priority as "busy", the item in its hands as "no room"), and the grace that covers a holder without
    /// a bid was counted per task, so the next holder had none left.
    /// </summary>
    internal static partial class WorkBoard
    {
        /// <summary>The held keys whose holder has had no open cell of its own, that holder, and since when (§22 fix 2).</summary>
        private static Dictionary<WorkKey, (int Bot, double Since)> holderBlockedSince => Mine.holderBlockedSince;
        /// <summary>The keys in their holder's grace this solve (reused).</summary>
        private static HashSet<WorkKey> graceKeys => Mine.graceKeys;

        /// <summary>
        /// The need as the task's own holder is asked: the run its lease started is neither another trip nor other work it is
        /// busy with. Everyone else: the need as it is. No allocation.
        /// </summary>
        private static FreeNeed AskedOf(Character bot, BoardLease holding, in FreeNeed need)
        {
            if (holding?.Bot != bot || holding.Objective is not AIObjective own) { return need; }
            var claims = need.Claims;
            float busy = need.BusyAbove;
            if ((claims & FreeClaims.Trip) != 0 && Executor.Trips.TryGet(own, out _)) { claims &= ~FreeClaims.Trip; }
            if (!float.IsNaN(busy) && Executor.InCurrent(bot, own)) { busy = float.NaN; }
            return new FreeNeed(need.Kind, need.Class, busy, need.Site, need.Flags, claims);
        }

        /// <summary>
        /// The holder is on this very task now, and no life or ship clock asks for anyone better: its start test (free hands,
        /// room in the pockets, the item still in the cabinet) says nothing about a job under way. The lease's own watch, time
        /// limit and presence end it.
        /// </summary>
        private static bool AtWork(in WorkOffer offer, BoardLease holding) =>
            offer.Class > WorkClass.Ship && holding.Live && Executor.InCurrent(holding.Bot, holding.Objective) && !holding.Objective.IsCompleted && !holding.Objective.Abandon;

        /// <summary>
        /// §22 fix 2: the held board offers whose holder has no feasible bid of its own (a briefly higher objective, a busy
        /// cell) for less than Weights.HolderGrace seconds, or while it is at work on it (<see cref="AtWork"/>): nobody else is
        /// granted them meanwhile. The grace is each holder's own. 2.27.0: and, bid or no bid, the ones whose thing the holder has on him
        /// (<see cref="Leases.Carrying"/>; 79 station loads changed hands on 12-22), unless a life or ship clock asks.
        /// </summary>
        private static HashSet<WorkKey> Graced(double now)
        {
            graceKeys.Clear();
            float grace = Weights.Default.HolderGrace;
            foreach (var offer in boardOffers)
            {
                var key = offer.Key;
                var holding = Leases.Holder(key);
                if (offer.Class > WorkClass.Ship && holding?.Bot != null && holding.Live && Leases.Carrying(holding, now))
                {
                    holderBlockedSince.Remove(key);
                    graceKeys.Add(key);
                    continue;
                }
                if (holding?.Bot == null || HasOpenBid(holding.Bot.ID, key)) { holderBlockedSince.Remove(key); continue; }
                if (AtWork(offer, holding))
                {
                    holderBlockedSince.Remove(key);
                    graceKeys.Add(key);
                    continue;
                }
                int bot = holding.Bot.ID;
                if (!holderBlockedSince.TryGetValue(key, out var blocked) || blocked.Bot != bot) { holderBlockedSince[key] = blocked = (bot, now); }
                if (now - blocked.Since < grace) { graceKeys.Add(key); }
            }
            return graceKeys;
        }

        /// <summary>The bot has a finite bid on the key this solve.</summary>
        private static bool HasOpenBid(int bot, WorkKey key)
        {
            foreach (var b in boardBids)
            {
                if (b.MemberId == bot && b.Key.Equals(key) && !float.IsNaN(b.Total) && !float.IsInfinity(b.Total)) { return true; }
            }
            return false;
        }
    }
}
