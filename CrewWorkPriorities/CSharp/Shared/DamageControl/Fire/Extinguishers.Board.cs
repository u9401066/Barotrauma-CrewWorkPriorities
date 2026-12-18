// 2.22.7 (K4, SPEC-2.22.7 §3.7 W1): the bracket swap as a wave-2 board job (ErrandSource.Extinguisher, 10). The bracket and
// the spare are chosen as before (Pick, every 3 s in peace, one swap at a time); the board chooses the bot. Ship when the
// bracket is in a fire room whose recovery checklist waits for its extinguishers (FireFirst, the fire risk the crew just
// lived through; APPROX: the gunnery post's share of everyone aboard), else Rest with the feature's priority as points.
// Wiring (C0): App/BoardKinds.Logistics calls Publish once a second.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K4): the bracket swap as a wave-2 board job.</summary>
    internal static partial class Extinguishers
    {
        /// <summary>The report's group of the bracket jobs.</summary>
        private const string BoardGroup = "滅火器";

        /// <summary>The swap Pick chose last, offered on the board.</summary>
        private sealed class Due
        {
            /// <summary>Offered now (the last look in peace found it, and no swap is under way).</summary>
            public bool Live;
            /// <summary>The bracket.</summary>
            public Item Bracket;
            /// <summary>What is in it now (null: empty).</summary>
            public Item Old;
            /// <summary>The spare to bring.</summary>
            public Item Spare;
            /// <summary>How full the old one is (%; -1: none).</summary>
            public float Has;
            /// <summary>The swap's vanilla priority (Rest points).</summary>
            public float Priority;
            /// <summary>In a fire room whose recovery still waits for extinguishers (Ship).</summary>
            public bool Fire;
        }

        /// <summary>The offered swap (one at a time, as before).</summary>
        private static readonly Due due = new Due();
        /// <summary>One board job per bracket (made once; a bracket's key never changes).</summary>
        private static readonly Dictionary<Item, BoardJob> bracketJobs = new Dictionary<Item, BoardJob>();

        /// <summary>Start's board branch: the pair is offered (no bot is picked here).</summary>
        private static void Offer(Item bracket, Item old, float has, Item spare, float priority, double now)
        {
            due.Bracket = bracket;
            due.Old = old;
            due.Has = has;
            due.Spare = spare;
            due.Priority = priority;
            due.Fire = FireFirst(bracket, now);
            due.Live = true;
        }

        /// <summary>Once a second (BoardJobs.Sources): the offered swap, while no swap is under way.</summary>
        internal static void Publish(double now)
        {
            if (!ChoreBoard.On || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority || job != null || !due.Live) { return; }
            var bracket = due.Bracket;
            if (bracket == null || bracket.Removed || due.Spare == null || due.Spare.Removed) { return; }
            if (!bracketJobs.TryGetValue(bracket, out var j))
            {
                var b = bracket;
                j = new BoardJob
                {
                    Appraise = (bot, offer) => Appraise(b, bot),
                    Act = lease => Act(b, lease),
                    Wanted = () => Wanted(b),
                    Ended = (lease, end, why) => Ended(lease),
                    Group = BoardGroup,
                    Closed = ChoreBoard.Counted, // 2.22.7 merge: a wave-2 job (capped, counted in 雜務, end refined)
                };
                bracketJobs[bracket] = j;
            }
            var key = new WorkKey(WorkKind.Job, bracket.ID, (int)ErrandSource.Extinguisher);
            var cls = due.Fire ? WorkClass.Ship : WorkClass.Upkeep;
            j.Offer = new WorkOffer(key, "補滅火器架", "Extinguishers", LeaseRules.ClassValue(cls), siteHull: bracket.CurrentHull?.ID ?? 0, cls: cls,
                needs: WorkNeeds.BothHands, ttl: 3f, stake: due.Fire ? ChoreBoard.Ship() : ChoreBoard.Rest(due.Priority));
            BoardJobs.Publish(j);
        }

        /// <summary>
        /// The old pick's tests as an appraisal (both hands free, on our sub, not hurt, the spare a restock source in reach):
        /// the walk to the spare and on to the bracket.
        /// </summary>
        private static Appraisal Appraise(Item bracket, Character bot)
        {
            var j = job;
            var spare = j != null && j.Bracket == bracket ? j.Spare : due.Bracket == bracket ? due.Spare : null;
            if (spare == null || spare.Removed) { return Appraisal.Blocked("沒有可拿的滅火器"); }
            if (!ChoreBoard.Able(bot) || !WorldState.HasHands(bot, both: true)) { return Appraisal.Blocked("雙手沒空"); }
            if (j != null && j.Bot != bot) { return Appraisal.Blocked("別人在補"); }
            if (!CanCarry(bot, spare, bracket)) { return Appraisal.Blocked("拿不到或不在船上"); }
            var cls = due.Fire ? WorkClass.Ship : WorkClass.Upkeep;
            if (spare.GetRootInventoryOwner() == bot) { return ChoreBoard.Trip(bot, null, bracket.CurrentHull, cls); }
            return ChoreBoard.Trip(bot, spare.CurrentHull, bracket.CurrentHull, cls, spare.ID);
        }

        /// <summary>The grant: the spare still free, then Begin with the lease. Taken meanwhile: no actuation.</summary>
        private static Actuation Act(Item bracket, BoardLease lease)
        {
            double now = Timing.TotalTime;
            if (job != null || !due.Live || due.Bracket != bracket || lease.Bot == null || !ChoreBoard.On) { return null; }
            var spare = due.Spare;
            if (spare == null || spare.Removed || !IsSpare(spare, now)) { return null; }
            Begin(lease.Bot, bracket, due.Old, due.Has, spare, due.Priority, now, lease);
            if (job == null || job.Lease != lease) { return null; }
            due.Live = false;
            return ChoreBoard.Bound(job.Objective, (float)Timeout);
        }

        /// <summary>Still wanted: the swap under way at this bracket (its lease), or offered and nothing under way.</summary>
        private static bool Wanted(Item bracket)
        {
            if (!ChoreBoard.On || !Settings.Enabled || bracket.Removed) { return false; }
            var j = job;
            return j != null ? j.Bracket == bracket && j.Lease != null : due.Live && due.Bracket == bracket;
        }

        /// <summary>A swap's lease ended (done, failed or taken by the board): settled now, as the 3 s follow-up would.</summary>
        private static void Ended(BoardLease lease)
        {
            if (job == null || job.Lease != lease) { return; }
            job.Lease = null;
            Follow(Timing.TotalTime, ended: true);
        }

        /// <summary>Round start: the board's side forgotten.</summary>
        private static void ResetBoard()
        {
            due.Live = false;
            due.Bracket = due.Old = due.Spare = null;
            bracketJobs.Clear();
        }
    }
}
