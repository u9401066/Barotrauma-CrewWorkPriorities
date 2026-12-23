// 2.22.1 P1 home loop: the Keep kind's board callbacks (SPEC §4): who may be the watch and at what cost, the tether and the
// objective on grant, and the end. They run at the holder's WorkBoard.Apply (a safe point), never inside vanilla's loops.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The Keep kind's spec: the watch is picked from the bots' bids, walks aboard to its post and stays within its leash.</summary>
    internal static partial class SubWatch
    {
        /// <summary>Seconds of preference for a bot already aboard, and again for an engineer or a captain (§4).</summary>
        private const float Prefer = 10f;

        /// <summary>The live Keep lease this side granted (null: none).</summary>
        private static ref BoardLease current => ref Mine.current;

        /// <summary>
        /// The Keep kind's spec (registered in BoardKinds.Connect; board-solved, a tether; 2.22.9: &lt;HomeFixes watch&gt; retired,
        /// the kind's only spec): the walk aboard as the cost, a <see cref="Leash"/>-second tether at the post, its own objective's priority
        /// (no band: AIObjectiveKeepWatch is high only while the watch is away from its post).
        /// </summary>
        public static KindSpec KeepSpec() => new KindSpec(WorkKind.Keep)
        {
            Solver = KindSolver.Board,
            NeedOf = Need,
            Cost = Cost,
            // 2.22.8 keepwatch (8S-1): aboard and within the leash counts as present, whatever the bot does (SubWatch.Keep.cs).
            Present = KeepPresent,
            Leash = () => Leash,
            OnGrant = Granted,
            OnEnd = Ended,
        };

        /// <summary>The free test: at home or aboard, not unfit or escaping (a player order refuses it: the roster's rule).</summary>
        private static FreeNeed Need(WorkOffer offer) =>
            new FreeNeed(WorkKind.Keep, offer.Class, float.NaN, Leases.HullOf(offer.SiteHull), FreeFlags.Aboard, FreeClaims.Unfit | FreeClaims.Escape);

        /// <summary>
        /// A bot's seconds: its walk to the post, <see cref="Prefer"/> less aboard and again for an engineer or captain;
        /// 2.22.8 keepwatch: no other bot while the holder keeps it (SubWatch.HoldsAgainst: the ship busy, or its first minute).
        /// </summary>
        private static float Cost(Character bot, WorkOffer offer)
        {
            if (bot == null || Leases.HullOf(offer.SiteHull) is not Hull site || HoldsAgainst(bot)) { return float.PositiveInfinity; }
            float walk = HullChart.Seconds(bot, site);
            if (float.IsInfinity(walk) || float.IsNaN(walk)) { return float.PositiveInfinity; }
            if (WorldState.IsAboard(bot, Submarine.MainSub)) { walk -= Prefer; }
            if (Speech.IsJob(bot, "engineer") || Speech.IsJob(bot, "captain")) { walk -= Prefer; }
            // 2.23.0: with the station under attack the fighters are needed there; someone else keeps the sub.
            if (StationAlarm.On && CombatRoles.FrontLine(bot, out _)) { walk += 2f * Prefer; }
            return Math.Max(0f, walk);
        }

        /// <summary>
        /// Granted: the tether at the post with the <see cref="Leash"/>, the objective made and bound (it walks aboard, then
        /// leaves the bot to its work within the leash; idle is pinned to the post by TaskSpawner), one line and one radio line.
        /// </summary>
        private static void Granted(BoardLease lease)
        {
            var bot = lease.Bot;
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            var site = Leases.HullOf(lease.Offer.SiteHull);
            if (manager == null || site == null)
            {
                Leases.Release(lease, LeaseEnd.Released, "找不到值班的位置");
                return;
            }
            Leases.SetTether(lease, site, Leash, "在留船值班");
            var objective = new AIObjectiveKeepWatch(bot, manager, site);
            current = lease;
            // V1 grant: the watch lease starts it and binds it (Executor.Bind below)
            manager.AddObjective(objective);
            Executor.Bind(lease, objective);
            Grants++;
            NoteGrant(bot, GameClock.Now);
            Journal.Note(Audit.Mechanism.HomePort, $"{bot.Name} 留船值班（{HullChart.RoomName(site)}）", always: true);
            Speech.Say(bot, Talk.Report, Topic.Work, Lines.Get("home.watch", "我留在船上值班，有事叫我。"), "cwphomewatch", 300f, crew: true);
        }

        /// <summary>Ended: the objective taken off the bot's list; a line unless the board reset or handed it over (its own line).</summary>
        private static void Ended(BoardLease lease, LeaseEnd end, string why)
        {
            if (current == lease) { current = null; }
            var manager = (lease.Bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (lease.Objective is AIObjectiveKeepWatch objective && manager != null)
            {
                objective.Abandon = true;
                manager.Objectives.Remove(objective);
            }
            if (end == LeaseEnd.Reset || end == LeaseEnd.Relieved || lease.Bot == null) { return; }
            Journal.Note(Audit.Mechanism.HomePort, $"{lease.Bot.Name} 不再值班（{why}）");
        }

        /// <summary>
        /// The objective is bound to the live Keep lease of a kind that is on (else it abandons itself: no orphan after the
        /// switch, the kind or the board went off, or a lease ended without its OnEnd).
        /// </summary>
        internal static bool Bound(AIObjectiveKeepWatch objective) =>
            objective != null && WorkBoard.IsOn(WorkKind.Keep) && current != null && current.Objective == objective &&
            Leases.Holder(current.Key) == current;

        /// <summary>The watch's lease is parked (an order, a reflex): its objective waits.</summary>
        internal static bool Parked(AIObjectiveKeepWatch objective) =>
            current != null && current.Objective == objective && current.State == LeaseState.Parked;
    }
}
