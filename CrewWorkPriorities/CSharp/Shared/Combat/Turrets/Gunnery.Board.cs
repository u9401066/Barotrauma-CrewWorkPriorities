// target: CrewWorkPriorities/CSharp/Shared/Combat/Turrets/Gunnery.Board.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP6 stations.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The turret kinds on the work board (2.21.0): Gun (battle posts and the second gunner), still solved by 2.20.7's seat
    /// planner, now with the roster's free test, the drafted bot's lease value as its draft
    /// cost, leases with a presence heartbeat (a post left for other work is parked, then reopened), players read through
    /// PlayerWatch; and Standby (a caregiver kept free for care, the best repair hands kept free for damage control).
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>The straight-line distance to the turret must have shrunk by this much over <see cref="ApproachWindow"/> (px).</summary>
        private const float ApproachStep = 20f;
        /// <summary>Seconds over which a walk toward the turret counts as presence.</summary>
        private const double ApproachWindow = 3.0;
        /// <summary>Per bot: the last distance sample toward its seat, when, and whether the window before it shrank.</summary>
        private static Dictionary<Character, (double At, float Dist, bool Shrank)> approach => Mine.approach;
        /// <summary>Since when each of our post leases' holders has been doing something else (the smoke check's "租約逾時沒收回").</summary>
        private static Dictionary<BoardLease, double> awayFrom => Mine.awayFrom;
        /// <summary>Since when a player has been at each turret's controls (PlayerWatch, Gun kind on; the smoke check).</summary>
        private static Dictionary<Item, double> playerSince => Mine.playerSince;

        /// <summary>For the smoke check: seconds a player has been at this turret (0: none, or the Gun kind off).</summary>
        internal static double PlayerFor(Gun g) => g?.Item != null && playerSince.TryGetValue(g.Item, out double since) ? GameClock.Now - since : 0.0;

        /// <summary>The Gun kind's spec (owner-solved: the seat planner).</summary>
        public static KindSpec GunSpec() => new KindSpec(WorkKind.Gun)
        {
            ParkAfter = 5f,
            ExpireAfter = 10f,
            Present = GunPresent,
            OnPark = GunParked,
            OnEnd = GunEnded,
        };

        /// <summary>The Standby kind's spec (board-solved reserves: Sub 0 care, Sub 1 damage control).</summary>
        public static KindSpec StandbySpec() => new KindSpec(WorkKind.Standby)
        {
            Solver = KindSolver.Board,
            NeedOf = StandbyNeed,
            Cost = StandbyCost,
            Present = StandbyPresent,
            OnGrant = StandbyGranted,
        };

        /// <summary>
        /// A post (or the second gunner) is present: its task is the bot's current one (a reload is part of it), or the task
        /// is alive and the bot got nearer the turret over the last 3 s (a long ladder shows no change of room).
        /// </summary>
        private static bool GunPresent(BoardLease lease)
        {
            var bot = lease?.Bot;
            if (bot == null) { return false; }
            AIObjective task = null;
            Gun gun = null;
            if (lease.Key.Sub == 1)
            {
                if (mate == bot) { task = mateWatch; gun = GunOf(mateWatch); }
            }
            else if (posts.TryGetValue(bot, out var post) && post.Lease == lease) { task = post.Objective; gun = post.Gun; }
            return Seen(lease, bot, task, gun, GameClock.Now);
        }

        /// <summary>
        /// The seat's task is current, or alive with the bot walking nearer, or alive while the bot fetches its diving gear (2.20.7:
        /// "the diving gear still goes first", and the gunner comes back to it); the time away is noted for the smoke check.
        /// </summary>
        private static bool Seen(BoardLease lease, Character bot, AIObjective task, Gun gun, double now)
        {
            var manager = ManagerOf(bot);
            if (task == null || manager == null) { return lease.Objective != null && Executor.Alive(manager, lease.Objective); }
            bool present = manager.CurrentObjective == task ||
                (Executor.Alive(manager, task) && gun?.Controller?.Item != null && Approaching(bot, gun.Controller.Item, now)) ||
                (Executor.Alive(manager, task) && FetchingGear(manager.CurrentObjective));
            if (present) { awayFrom.Remove(lease); }
            else if (!awayFrom.ContainsKey(lease)) { awayFrom[lease] = now; }
            return present;
        }

        /// <summary>The bot's current work is getting its diving gear (the suit trip, or a find-safety that fetches gear first).</summary>
        private static bool FetchingGear(AIObjective current) =>
            current is AIObjectiveFindDivingGear || (current is AIObjectiveFindSafety && current.CurrentSubObjective is AIObjectiveFindDivingGear);

        /// <summary>The bot got nearer <paramref name="target"/> (straight line) over the last window.</summary>
        private static bool Approaching(Character bot, Item target, double now)
        {
            float dist = Vector2.Distance(bot.WorldPosition, target.WorldPosition);
            if (!approach.TryGetValue(bot, out var last) || now < last.At)
            {
                approach[bot] = (now, dist, false);
                return false;
            }
            // R20 hold: the approach reading's age per target
            if (now - last.At < ApproachWindow) { return last.Shrank; }
            bool shrank = dist < last.Dist - ApproachStep;
            if (approach.Count > 64) { approach.Clear(); }
            approach[bot] = (now, dist, shrank);
            return shrank;
        }

        /// <summary>A parked post pins nothing in the plan (it was moved there a moment ago: forgotten); its time away starts again when it resumes.</summary>
        private static void GunParked(BoardLease lease, string why)
        {
            if (lease == null) { return; }
            awayFrom.Remove(lease);
            if (lease.Bot != null && lease.Key.Sub == 0) { lastMove.Remove(lease.Bot); }
        }

        /// <summary>
        /// The board ended a post's or the second gunner's lease: its seat is freed with the reason (called away: what the
        /// bot does now). Reset or a fallback (the kind switched off, struck out) keeps the 2.20.7 seat.
        /// </summary>
        private static void GunEnded(BoardLease lease, LeaseEnd end, string why)
        {
            if (lease == null) { return; }
            if (lease.Key.Sub == 1)
            {
                if (mateLease != lease) { return; }
                mateLease = null;
                if (!Keeps(end) && mate == lease.Bot) { ReleaseMate(EndReason(lease, end, why)); }
                return;
            }
            var bot = lease.Bot;
            if (bot == null || !posts.TryGetValue(bot, out var post) || post.Lease != lease) { return; }
            post.Lease = null;
            if (Keeps(end)) { return; }
            string reason = EndReason(lease, end, why);
            Journal.Note(Journal.Handover, $"砲位 {post.Gun.Name}：釋出 {bot.Name}｜{reason}");
            ReleasePost(bot, null);
        }

        /// <summary>
        /// The ends after which the seat stays for now: the round or the kind reset (a strike-out's isolation too), the
        /// fallback. 2.22.9 (D1): a kind no longer on lets the seat go at the next update (PostsOn).
        /// </summary>
        private static bool Keeps(LeaseEnd end) => end == LeaseEnd.Reset || end == LeaseEnd.Fallback;

        /// <summary>Why a lease ended, in the journal's words: called away (and to what), or the board's own reason.</summary>
        private static string EndReason(BoardLease lease, LeaseEnd end, string why) =>
            end == LeaseEnd.Expired || end == LeaseEnd.Preempted ? $"被叫去做別的（{Executor.Trips.Describe(ManagerOf(lease.Bot)?.CurrentObjective)}）"
            : !string.IsNullOrEmpty(why) ? why
            : end == LeaseEnd.Unfit ? "受傷或不適合值勤" : end == LeaseEnd.Ordered ? "收到玩家指令" : end == LeaseEnd.Player ? "玩家接手" : "租約結束";

        /// <summary>For the smoke check: each live post / second-gunner lease and how long its holder has done something else (0: at it).</summary>
        internal static IEnumerable<(BoardLease Lease, double Away)> SeatLeases()
        {
            double now = GameClock.Now;
            var mine = posts.Values.Select(p => p.Lease).Concat(new[] { mateLease });
            foreach (var lease in mine.Where(Live).ToList())
            {
                yield return (lease, awayFrom.TryGetValue(lease, out double since) ? now - since : 0.0);
            }
        }
    }
}
