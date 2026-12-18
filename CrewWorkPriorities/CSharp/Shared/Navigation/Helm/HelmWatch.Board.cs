// target: CrewWorkPriorities/CSharp/Shared/Navigation/Helm/HelmWatch.Board.cs
// contract 2.21.0 (base commit; the base also makes HelmWatch partial). Owner after fan-out: WP6 stations.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The helm on the work board (2.21.0): published only while it needs a hand (a player outside, the sub left moving,
    /// our hold), board-solved from the bots' bids instead of PickHelmsman, with a presence heartbeat (a helmsman called
    /// away is parked after 5 s and replaced, instead of keeping the claim), players at the helm read through PlayerWatch.
    /// </summary>
    internal static partial class HelmWatch
    {
        /// <summary>The board hasn't granted the helm this long after it was offered: 2.20.7's own pick (and its lease) instead.</summary>
        private const double FallbackAfter = 15.0;
        /// <summary>A helmsman's lease the board ended is released by its OnEnd; past this without one, here.</summary>
        private const double LostGrace = 3.0;
        /// <summary>In the board's seconds: a bot that isn't the captain walks this much farther (2.20.7's +40 for the captain).</summary>
        private const float NotCaptain = 40f;
        /// <summary>In the board's seconds: the caregiver (2.20.7's −25 for the medic).</summary>
        private const float Caregiver = 25f;
        /// <summary>The helm's value with a player outside (the sub must not drift away from them), and otherwise.</summary>
        private const float OutsideValue = 300f, QuietValue = 40f;
        /// <summary>The straight-line distance to the helm must have shrunk by this much over the window to count as walking there.</summary>
        private const float ApproachStep = 20f;
        private const double ApproachWindow = 3.0;

        private static BoardLease helmLease;
        private static WorkOffer offer;
        private static bool offered;
        /// <summary>2.22.2 (§22 fix 3): the player is aboard another vessel or an outpost, not in the water: the "party" offer.</summary>
        private static bool partyOffer;
        private static double offeredSince = double.NaN, leaseLostAt = double.NaN;
        private static string offerWhy = "";
        private static bool fallbackSaid;
        private static (double At, float Dist, bool Shrank) approach = (double.NegativeInfinity, 0f, false);
        /// <summary>Since when the helmsman has been doing something else, and since when a player has been at the helm (the smoke check).</summary>
        private static double awaySince = double.NaN, playerSince = double.NaN;

        /// <summary>A player of the crew is outside the sub right now (as of the last update): the stow trip waits for the helmsman.</summary>
        internal static bool PlayerOutside { get; private set; }

        private static bool On => WorkBoard.IsOn(WorkKind.Helm);

        /// <summary>The Helm kind's spec (board-solved).</summary>
        public static KindSpec HelmSpec() => new KindSpec(WorkKind.Helm)
        {
            Solver = KindSolver.Board,
            ParkAfter = 5f,
            ExpireAfter = 10f,
            NeedOf = NeedOf,
            Cost = Cost,
            Present = Present,
            OnPark = Parked,
            OnGrant = Granted,
            OnEnd = Ended,
        };

        private static void ResetBoard()
        {
            helmLease = null;
            offered = false;
            offeredSince = leaseLostAt = double.NaN;
            offerWhy = "";
            partyOffer = false;
            fallbackSaid = false;
            approach = (double.NegativeInfinity, 0f, false);
            awaySince = playerSince = double.NaN;
            PlayerOutside = false;
        }

        /// <summary>
        /// The helm on the board: value 300 with a player outside (its clock that player's air, when known), else 40;
        /// Station class, continuous, in the helm's room. Computed also in shadow mode. 2.22.2 (§22 fix 3, helmhold): the
        /// 300 and the air clock only for a player in the water; a player aboard another vessel or an outpost makes the
        /// "keep station for the party" offer (HelmPartyValue points, Rest layer, no clock). 2.22.4 (§3.7): in Combat ship mode a
        /// stated Ship stake and a clock (<see cref="HelmStake"/>, <see cref="HelmClock"/>).
        /// </summary>
        private static void Publish(Character outside, string why, double now)
        {
            bool water = outside != null && (!Fixes.HelmHold.On || InWater(outside));
            partyOffer = outside != null && !water;
            offerWhy = partyOffer ? $"{outside.Name} 在別的船上" : why;
            if (!WorkBoard.Active || helm?.Item == null) { offered = false; offeredSince = double.NaN; return; }
            float clock = water ? Supplies.AirLeft(outside) : float.PositiveInfinity;
            var w = Weights.Default;
            Stake? stake = partyOffer ? new Stake(Layer.Rest, 0f, 0f, w.WorkOf(WorkKind.Helm), points: w.HelmPartyValue) : null;
            offer = new WorkOffer(new WorkKey(WorkKind.Helm, helm.Item.ID), "駕駛台", "駕駛值班", water ? OutsideValue : partyOffer ? w.HelmPartyValue : QuietValue,
                clock: HelmClock(float.IsNaN(clock) ? float.PositiveInfinity : clock), siteHull: helm.Item.CurrentHull?.ID ?? 0, cls: WorkClass.Station,
                needs: water ? WorkNeeds.ForPlayer : WorkNeeds.None, continuity: Continuity.Continuous, ttl: 3f, stake: HelmStake(stake));
            try { WorkFeed.Publish(offer); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Helm, e); }
            // The fallback's clock counts the time the helm has gone unmanned on offer: a helmsman released later (called
            // away, expired) gives the board its own 15 s again before 2.20.7's pick steps in.
            if (!offered || helmsman != null)
            {
                offeredSince = now;
                fallbackSaid = false;
            }
            offered = true;
            // A lease the board ended without its OnEnd (or one OnEnd couldn't finish): freed here after a moment.
            if (helmLease != null && !Live(helmLease))
            {
                if (double.IsNaN(leaseLostAt)) { leaseLostAt = now; }
                else if (now - leaseLostAt >= LostGrace) { helmLease = null; leaseLostAt = double.NaN; Release("租約結束", null); }
            }
            else { leaseLostAt = double.NaN; }
        }

        /// <summary>The helm needs nobody now: taken off the board.</summary>
        private static void Unpublish()
        {
            if (!offered) { return; }
            offered = false;
            offeredSince = double.NaN;
            fallbackSaid = false;
            if (!WorkBoard.Active) { return; }
            try { WorkFeed.Resolve(offer.Key, WorkOutcome.Gone, "不用人掌舵"); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Helm, e); }
        }

        /// <summary>The board has had the helm on offer for <see cref="FallbackAfter"/> seconds without granting it to anyone.</summary>
        private static bool FallbackDue(double now)
        {
            if (!offered || double.IsNaN(offeredSince) || now - offeredSince < FallbackAfter) { return false; }
            if (!fallbackSaid)
            {
                fallbackSaid = true;
                Journal.Note(Journal.Board, $"駕駛：工作板 {FallbackAfter:0} 秒沒有派到人，照 2.20.7 自己挑（{offerWhy}）");
            }
            return true;
        }

        /// <summary>2.20.7's pick seated a helmsman with the kind on: it asks for the lease too (the board then sees the helm held).</summary>
        private static void Adopt(Character bot, double now)
        {
            WorkBoard.Guard(WorkKind.Helm, () =>
            {
                if (Leases.Request(bot, offer, NeedOf(offer), "2.20.7 的挑法（工作板沒派人）", watch, null, out var lease, out _) == AdmitVerdict.Refuse || lease == null) { return; }
                helmLease = lease;
                Executor.Bind(lease, watch);
            }, null);
        }

        /// <summary>Our lease goes with the helmsman (cleared first, so its OnEnd finds nothing of ours to undo).</summary>
        private static void DropLease(string why)
        {
            var held = helmLease;
            helmLease = null;
            leaseLostAt = double.NaN;
            awaySince = double.NaN;
            if (held == null) { return; }
            try
            {
                if (Live(held)) { Leases.Release(held, LeaseEnd.Released, why ?? ""); }
            }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Helm, e); }
        }

        /// <summary>The lease is still the board's live one on its key.</summary>
        private static bool Live(BoardLease lease)
        {
            if (lease == null) { return false; }
            try { return Leases.Holder(lease.Key) == lease; }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Helm, e); return false; }
        }

        /// <summary>Who may be asked: aboard the main sub, fit, not escaping (the rest, busy and the captain, is in <see cref="Cost"/>).</summary>
        private static FreeNeed NeedOf(WorkOffer o) => new FreeNeed(WorkKind.Helm, WorkClass.Station, float.NaN, helm?.Item?.CurrentHull,
            FreeFlags.Aboard | FreeFlags.MainSub, FreeClaims.Unfit | FreeClaims.Escape);

        /// <summary>
        /// A bot's cost for the helm, in seconds (+infinity: not this bot), 2.20.7's pick in the board's unit: the walk, 40
        /// more for anyone but the captain, 25 more for the caregiver; never a gunner at a post, a Teamwork helper, an ordered
        /// bot, or one busy at the helm's priority or above (the main watch counts as free).
        /// </summary>
        private static float Cost(Character bot, WorkOffer o)
        {
            var mainSub = Submarine.MainSub;
            if (bot == null || helm?.Item == null || mainSub == null || !WorldState.IsAboard(bot, mainSub)) { return float.PositiveInfinity; }
            if (Teamwork.IsHelper(bot) || Gunnery.HoldsPost(bot) || bot.AIController is not HumanAIController ai) { return float.PositiveInfinity; }
            var manager = ai.ObjectiveManager;
            if (manager.CurrentOrder != null || Escort.HasActiveOrders(manager)) { return float.PositiveInfinity; }
            var current = manager.CurrentObjective;
            bool busy = current != null && current is not AIObjectiveIdle && current != watch && current.Priority >= Settings.Priority && !Gunnery.IsMainWatch(current);
            // 2.22.2 (§22 fix 1, helmhold): the holder isn't made infeasible by an objective that tops its list for a moment (a
            // real preemption ends the lease through the board with its own line); only unfit, down, ordered or escaping
            // (the free test's claims and the order check above) take it off.
            if (busy && !(Fixes.HelmHold.On && bot == helmsman && Live(helmLease))) { return float.PositiveInfinity; }
            return HullChart.Seconds(bot, helm.Item.CurrentHull) + (Speech.IsJob(bot, "captain") ? 0f : NotCaptain) + (WorldState.IsCaregiver(bot) ? Caregiver : 0f);
        }

        /// <summary>The helmsman is present: its steer task is current, or alive while it walks nearer the helm.</summary>
        private static bool Present(BoardLease lease)
        {
            var bot = lease?.Bot;
            if (bot == null || bot != helmsman || watch == null) { return false; }
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null) { return false; }
            double now = Timing.TotalTime;
            bool present = manager.CurrentObjective == watch || (Executor.Alive(manager, watch) && helm?.Item != null && Approaching(bot, helm.Item, now));
            if (present) { awaySince = double.NaN; }
            else if (double.IsNaN(awaySince)) { awaySince = now; }
            return present;
        }

        /// <summary>
        /// Parked (the helmsman called away): its time away starts again if it resumes. 2.22.6.1 H7 (&lt;IncidentFixes
        /// ownsortie&gt;): taken by a Life job (a boarding cover, a rescue) the hand-over that follows is the ship's need, not
        /// 「沒理由換手」 (on 12-18 five such changes were red monitor lines while the board pulled helmsmen into cover).
        /// </summary>
        private static void Parked(BoardLease lease, string why)
        {
            if (lease != helmLease) { return; }
            awaySince = double.NaN;
            if (Fixes.OwnSortie.On && lease.Cause == Leases.ParkCause.Preempted && lease.ParkedBy?.Class == WorkClass.Life) { Forced(HandOver.Other); }
        }

        /// <summary>The bot got nearer <paramref name="target"/> (straight line) over the last window.</summary>
        private static bool Approaching(Character bot, Item target, double now)
        {
            float dist = Vector2.Distance(bot.WorldPosition, target.WorldPosition);
            if (now < approach.At || now - approach.At > 4 * ApproachWindow)
            {
                approach = (now, dist, false);
                return false;
            }
            if (now - approach.At < ApproachWindow) { return approach.Shrank; }
            bool shrank = dist < approach.Dist - ApproachStep;
            approach = (now, dist, shrank);
            return shrank;
        }

        /// <summary>
        /// The board granted the helm (at the holder's safe point): it takes the helm on "maintain position" (another bot
        /// there is relieved); not needed any more or unable: the lease goes back.
        /// </summary>
        private static void Granted(BoardLease lease)
        {
            var bot = lease?.Bot;
            if (bot == null) { return; }
            double now = Timing.TotalTime;
            if (!offered || helm?.Item == null || now < failedUntil)
            {
                Leases.Release(lease, LeaseEnd.Released, !offered ? "不用人掌舵了" : "駕駛台暫時去不了");
                return;
            }
            if (helmsman == bot && watch != null)
            {
                helmLease = lease;
                Executor.Bind(lease, watch);
                return;
            }
            if (helmsman != null) { Release($"換 {bot.Name} 掌舵", null); }
            if (!Man(bot))
            {
                failedUntil = now + FailCooldown;
                Leases.Release(lease, LeaseEnd.Released, "去不了駕駛台");
                Note($"[CWP 掌舵] {bot.Name} 去不了駕駛台（{helm.Item.Name}），1 分鐘後再試；自動駕駛仍原地待命");
                return;
            }
            helmLease = lease;
            Executor.Bind(lease, watch);
            fallbackSaid = false;
            // The grant's [CWP 交班] line (with the walk) is the board's own.
            Log.Line($"[CWP 掌舵] {offerWhy} → {bot.Name}（駕駛 {bot.GetSkillLevel(Tags.HelmSkill):0}）去 {helm.Item.Name} 原地待命（工作板）", Color.LightBlue);
            string said = partyOffer ? Lines.Get("economy.helm.party", "大家在別的船上，我去駕駛台把船穩住。")
                : PlayerOutside ? "有人在船外，我去駕駛台把船穩住。" : "駕駛台沒人，我去把船停穩。";
            Speech.Say(bot, Talk.Report, Topic.Helm, said, "cwphelm", 120f);
        }

        /// <summary>A player in the open water (no room, or K3's Place.Water), not aboard another vessel or an outpost.</summary>
        private static bool InWater(Character c) => c.CurrentHull == null || Sides.PlaceOf(c) == Place.Water;

        /// <summary>The board ended the helmsman's lease: it leaves the helm with the reason (the kind reset: it stays, as 2.20.7).</summary>
        private static void Ended(BoardLease lease, LeaseEnd end, string why)
        {
            if (lease == null || lease != helmLease) { return; }
            helmLease = null;
            if (end == LeaseEnd.Reset || end == LeaseEnd.Fallback || helmsman != lease.Bot) { return; }
            string reason = end == LeaseEnd.Expired || end == LeaseEnd.Preempted
                ? $"被叫去做別的（{Executor.Trips.Describe((lease.Bot?.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective)}）"
                : string.IsNullOrEmpty(why) ? "租約結束" : why;
            // 2.22.2 review fix: the board taking the helmsman for more important work (or an order, the bot unfit, a player)
            // is a forced hand-over, not churn; only an expiry or a plain release counts as unforced.
            switch (end)
            {
                case LeaseEnd.Preempted: case LeaseEnd.Relieved: Forced(HandOver.Other); break;
                case LeaseEnd.Ordered: case LeaseEnd.Player: Forced(HandOver.Order); break;
                case LeaseEnd.Unfit: Forced(HandOver.Unfit); break;
            }
            Journal.Note(Journal.Handover, $"駕駛：釋出 {lease.Bot?.Name}｜{reason}");
            Release(reason, null);
        }

        /// <summary>Since when a player has been at the helm (the smoke check's grace).</summary>
        private static void TrackPlayer(Character player, double now)
        {
            if (player == null) { playerSince = double.NaN; }
            else if (double.IsNaN(playerSince)) { playerSince = now; }
        }

        /// <summary>For the smoke check: the helm's live lease (null: none), how long its holder has done something else, and how long a player has been at the helm.</summary>
        internal static (BoardLease Lease, double Away, double PlayerFor) Duty
        {
            get
            {
                double now = Timing.TotalTime;
                return (Live(helmLease) ? helmLease : null, double.IsNaN(awaySince) ? 0.0 : now - awaySince, double.IsNaN(playerSince) ? 0.0 : now - playerSince);
            }
        }
    }
}
