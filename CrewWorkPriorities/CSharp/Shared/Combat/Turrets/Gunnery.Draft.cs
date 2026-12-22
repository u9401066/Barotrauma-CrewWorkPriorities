using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The battle stations on the work board (2.21.0): one Gun offer per wanted turret (what a manned seat is worth, the lead
    /// threat's arrival as its clock during a fight or the alert), and the planner's side of drafting with the Gun kind on:
    /// who may be drafted (2.20.7's test and the roster's, a damage-control standby never), what it costs (2.20.7's draft,
    /// plus what the bot's current lease is worth, plus its mind's term), a seat asked for before it is taken, a hand that
    /// declined skipped while its mind remembers it, and the floor when every hand declined a wanted turret.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>This update's Gun offers by turret (for the requests and the minds' term).</summary>
        private static readonly Dictionary<Item, WorkOffer> gunOffers = new Dictionary<Item, WorkOffer>();
        /// <summary>Gun keys published and not resolved yet.</summary>
        private static readonly HashSet<WorkKey> published = new HashSet<WorkKey>();
        /// <summary>A hand the board refused for a turret, until when it isn't asked for that turret again.</summary>
        private static readonly Dictionary<(Character Bot, Item Gun), double> refused = new Dictionary<(Character, Item), double>();
        /// <summary>A gun offer lives this long without a republish (two updates).</summary>
        private const float OfferTtl = 4f;
        /// <summary>What the watch is worth while nothing is known out there (a lookout, below any real work).</summary>
        private const float QuietWatchValue = 5f;
        /// <summary>Drafting a bot that holds a Station lease (the helm) costs this many seconds.</summary>
        private const float StationLeaseSeconds = 15f;

        /// <summary>Puts an offer on the board (computed and logged also in shadow mode); an exception is a strike for its kind.</summary>
        internal static void Publish(in WorkOffer offer)
        {
            if (!WorkBoard.Active) { return; }
            try { WorkFeed.Publish(offer); }
            catch (Exception e) { WorkBoard.Strike(offer.Key.Kind, e); }
        }

        /// <summary>Takes a key off the board (the seat isn't wanted any more).</summary>
        internal static void Resolve(WorkKey key, string why)
        {
            if (!WorkBoard.Active) { return; }
            try { WorkFeed.Resolve(key, WorkOutcome.Gone, why); }
            catch (Exception e) { WorkBoard.Strike(key.Kind, e); }
        }

        /// <summary>One Gun offer per wanted turret and per post's turret, the ones no longer wanted resolved.</summary>
        private static void PublishGuns(List<Gun> hot, List<Gun> wanted, double now)
        {
            gunOffers.Clear();
            if (!WorkBoard.Active) { published.Clear(); return; }
            foreach (var g in wanted.Concat(posts.Values.Select(p => p.Gun)).Distinct())
            {
                if (g?.Item == null || g.Item.Removed) { continue; }
                var view = ViewOf(g, hot, wanted, now);
                var offer = OfferFor(g, 0, view.Value + view.Threat);
                gunOffers[g.Item] = offer;
                Publish(offer);
            }
            foreach (var key in published.Where(k => k.Sub == 0 && !gunOffers.Values.Any(o => o.Key.Equals(k))).ToList())
            {
                published.Remove(key);
                Resolve(key, "砲塔不用再上砲");
            }
            foreach (var o in gunOffers.Values) { published.Add(o.Key); }
        }

        /// <summary>Battle stations stand down: every Gun offer resolved.</summary>
        private static void ResolveGuns()
        {
            foreach (var key in published) { Resolve(key, "戰鬥崗位解除"); }
            published.Clear();
            gunOffers.Clear();
        }

        /// <summary>
        /// The Gun offer of a turret: its worth in the planner's seconds (at least 1), Station class, continuous, the room
        /// the gunner sits in, and the lead threat's arrival as its clock during a fight or the alert. 2.22.4 (§3.7): in Combat
        /// ship mode a stated Ship stake and a clock (<see cref="PostStake"/>, <see cref="PostClock"/>), on the post itself only
        /// (sub 0): the second gunner's offer (sub 1, a standby hand) stays Rest (2.22.4 recheck r2b-1).
        /// </summary>
        private static WorkOffer OfferFor(Gun g, int sub = 0, float? value = null)
        {
            if (sub == 0 && value == null && g?.Item != null && gunOffers.TryGetValue(g.Item, out var known)) { return known; }
            bool clocked = (WorldState.InCombat || Timing.TotalTime < alertUntil) && FreshLead;
            float clock = clocked ? Math.Max(1f, leadArrival) : float.PositiveInfinity;
            // 2.25.2: a gun that reaches the attacker under fire is the ship's own work (its class and worth), so it is manned before
            // a look at a noise or a worn pump; a hole about to sink the ship still weighs more.
            var cls = sub == 0 ? PostClass(g) : WorkClass.Station;
            return new WorkOffer(GunKey(g, sub), g?.Name ?? "砲塔", "砲塔值班", Math.Max(1f, value ?? FacingValue) + (cls == WorkClass.Ship ? FightValue : 0f),
                clock: sub == 0 ? PostClock(clock) : clock, siteHull: SiteOf(g)?.ID ?? 0, cls: cls,
                continuity: Continuity.Continuous, ttl: OfferTtl, stake: sub == 0 ? PostStake() : null);
        }

        /// <summary>The watch's offer (Sub 1: the next watcher's during a handover): a lookout (low) in peace, its turret's worth once something is known out there.</summary>
        private static WorkOffer WatchOffer(Gun g, int sub = 0) =>
            new WorkOffer(WatchKey(sub), (sub == 1 ? "接班" : "值班") + (g == null ? "" : $"（{g.Name}）"), "砲塔值班", WatchValue(g), siteHull: SiteOf(g)?.ID ?? 0,
                cls: WorkClass.Station, continuity: Continuity.Continuous, ttl: OfferTtl);

        /// <summary>What the watch at this turret is worth: <see cref="QuietWatchValue"/>, raised to the turret's battle-station value while the alarm is up.</summary>
        private static float WatchValue(Gun g)
        {
            if (!Alarm || g == null) { return QuietWatchValue; }
            return g.Threat >= MinThreat ? HotValue + g.Threat : FacingValue + Math.Max(g.Facing, 0f);
        }

        /// <summary>Puts the watch on the board while it runs (Watch kind computed or on); resolved once when it stops (not every update in port).</summary>
        private static void PublishWatch(bool wanted)
        {
            if (!wanted)
            {
                if (watchOffered) { Resolve(WatchKey(0), "不用值班"); }
                watchOffered = false;
                return;
            }
            Publish(WatchOffer(GunOf(watch)));
            watchOffered = WorkBoard.Active;
        }

        /// <summary>The watch's offer is on the board (published and not resolved since).</summary>
        private static bool watchOffered;

        /// <summary>
        /// May be drafted with the Gun kind on: the planner's test (<see cref="Draftable"/>) and the roster's (a Life or Ship
        /// lease, a tether, a reflex, unfit), and not holding the damage-control standby (<paramref name="reserveOk"/>: unless
        /// the planner is short of hands, see PlanPosts). The site name is the roster's record. The roster is asked only for a
        /// bot the planner's test lets go; the busy test (<see cref="Busy"/>, no threshold in GunNeed by design) stays the
        /// site's extra. 2.22.9 K3 (D1): no old verdict beside it (Roster.Verdicts is gone), and a failing board read counts a
        /// strike and drafts nobody (the kind struck out goes back to vanilla), not the old answer.
        /// </summary>
        private static bool BoardFree(Character c, string site, bool reserveOk = false)
        {
            if (!Draftable(c)) { return false; }
            // Also asked outside the planner's Guard (CanMan, from cover).
            try { return Roster.Free(c, GunNeed(null), site) && (reserveOk || !HoldsReserve(c)) && !float.IsPositiveInfinity(LeaseSeconds(Leases.Of(c))); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Gun, e); return false; }
        }

        /// <summary>What taking a bot off its current lease costs, in the planner's seconds (Life: never; Ship: only under fire, <see cref="ShipLeaseSeconds"/>).</summary>
        private static float LeaseSeconds(BoardLease held) => held == null ? 0f : held.Class switch
        {
            WorkClass.Life => float.PositiveInfinity,
            WorkClass.Ship => ShipLeaseSeconds(held),
            WorkClass.Station => StationLeaseSeconds,
            WorkClass.Support => 10f,
            WorkClass.Upkeep => 4f,
            WorkClass.Chore => 1f,
            _ => 0f,
        };

        /// <summary>
        /// The board's draft cost: 2.20.7's (<see cref="DraftCost"/>: base, the medic, the repair-skill quarter, the gunnery
        /// profile) plus the current lease's seconds, plus (<paramref name="minds"/>) the mind's term on the offer of the
        /// turret it would walk to first; a term that isn't finite is left out, and at strength 0 the term is 0 exactly.
        /// </summary>
        private static float BoardDraft(Character c, List<Gun> cand, float[] walk, bool minds)
        {
            float draft = DraftCost(c) + LeaseSeconds(Leases.Of(c));
            if (!minds || float.IsInfinity(draft) || cand.Count == 0) { return draft; }
            int best = 0;
            for (int i = 1; i < walk.Length && i < cand.Count; i++)
            {
                if (walk[i] < walk[best]) { best = i; }
            }
            float term = Minds.Term(c, OfferFor(cand[best]), draft);
            return float.IsNaN(term) || float.IsInfinity(term) ? draft : Math.Max(0f, draft + term);
        }

        /// <summary>The walks with the turrets this bot was just refused for, or whose offer its mind declined, out of reach.</summary>
        private static float[] Masked(Character c, List<Gun> cand, float[] walk, double now)
        {
            float[] masked = null;
            for (int i = 0; i < cand.Count; i++)
            {
                bool skip = (refused.TryGetValue((c, cand[i].Item), out double until) && now < until) || Minds.Declined(c, GunKey(cand[i]));
                if (!skip || float.IsPositiveInfinity(walk[i])) { continue; }
                masked ??= (float[])walk.Clone();
                masked[i] = float.PositiveInfinity;
            }
            return masked ?? walk;
        }

        /// <summary>
        /// Seats the bot as a post. With the Gun kind on it first asks for the lease (refused: the hand is skipped for this
        /// turret until the next update, said in the journal; no answer: seated without one); a seat that can't be made gives
        /// the lease back.
        /// </summary>
        private static bool Seat(Character bot, Gun gun, OrderPrefab prefab, double now, bool board, string reason, bool draft)
        {
            BoardLease lease = null;
            if (board)
            {
                lease = Ask(WorkKind.Gun, bot, OfferFor(gun), GunNeed(SiteOf(gun)), $"砲位 {gun.Name}：{reason}", null, draft, out string why);
                // No answer (the board failed: a strike counted): seated as 2.20.7 would, without a lease.
                if (lease == null && why != null)
                {
                    refused[(bot, gun.Item)] = now + RefuseHold;
                    if (refused.Count > 64) { foreach (var k in refused.Where(p => p.Value < now).Select(p => p.Key).ToList()) { refused.Remove(k); } }
                    Journal.Note(Journal.Handover, $"砲位 {gun.Name}：{bot.Name} 沒接（{why}）→ 換下一個");
                    return false;
                }
            }
            if (!AddPost(bot, gun, prefab, now))
            {
                Drop(ref lease, LeaseEnd.Released, "到不了砲塔");
                return false;
            }
            if (lease != null && posts.TryGetValue(bot, out var post))
            {
                post.Lease = lease;
                BindTo(lease, post.Objective);
            }
            return true;
        }

        /// <summary>
        /// For the smoke check: the last plan's hands rebuilt now with 2.20.7's costs and with the board's at minds strength 0
        /// (the posts held then keep their entries in both; the others get each model's draft and walks), in the plan's order.
        /// </summary>
        internal static (List<PlanHand> Legacy, List<PlanHand> Board) LastPlanHands(double now)
        {
            var legacy = new List<PlanHand>();
            var board = new List<PlanHand>();
            var cand = planGuns.ToList();
            for (int i = 0; i < planHands.Count && i < planBots.Count; i++)
            {
                var h = planHands[i];
                var c = planBots[i];
                if (i < planHolders || c == null || c.Removed)
                {
                    legacy.Add(h);
                    board.Add(h);
                    continue;
                }
                var oldWalk = Walks(c, cand, now, board: false);
                var newWalk = Walks(c, cand, now, board: true);
                legacy.Add(new PlanHand(h.Skill, h.Target, h.Held, DraftCost(c), oldWalk));
                board.Add(new PlanHand(h.Skill, h.Target, h.Held, BoardDraft(c, cand, newWalk, minds: false), newWalk));
            }
            return (legacy, board);
        }

        /// <summary>
        /// The draft floor: a wanted, open turret nobody sits at whose every feasible hand declined it (their minds) gets the
        /// least unwilling one, said and journalled by the board (a turret never stays empty for a mood while a hostile comes).
        /// </summary>
        private static void DraftFloor(Submarine mainSub, OrderPrefab prefab, double now, List<Gun> cand, List<PlanGun> views,
            List<(Character Bot, float Draft, float[] Walk)> all, List<Gun> hot)
        {
            for (int g = 0; g < cand.Count; g++)
            {
                var gun = cand[g];
                if (!views[g].Open || views[g].Value <= 0f || posts.Values.Any(p => p.Gun == gun) || Seated(gun) != null) { continue; }
                var feasible = all.Where(x => !posts.ContainsKey(x.Bot) && !float.IsPositiveInfinity(x.Walk[g])).ToList();
                if (feasible.Count == 0 || feasible.Any(x => !Minds.Declined(x.Bot, GunKey(gun)))) { continue; }
                var pick = feasible.OrderBy(x => x.Draft + x.Walk[g]).First();
                if (!Seat(pick.Bot, gun, prefab, now, board: true, "每個人都不想去，指派最不排斥的", draft: true)) { continue; }
                Log($"[CWP] 戰鬥崗位：{pick.Bot.Name} 被指派到 {gun.Name}（{SeatWhy(gun, hot)}；能去的人都推辭了）", Color.Orange);
                SayPost(pick.Bot, gun, mainSub);
                return;
            }
        }
    }
}
