using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The turret seats' leases on the work board (2.21.0): every post, the watch, the next watcher during a handover and
    /// the second gunner hold one while the Gun / Watch kinds are on. A new post asks for its lease before it is seated
    /// (Gunnery.Draft.cs); the rest is reconciled after every update (<see cref="SyncLeases"/>: a watch taken over as a post,
    /// a gunner moved, a new watcher), so no seat holds a stale lease and no lease outlives its seat. A lease the board ends
    /// (its holder called away, a more urgent task) frees the seat with the reason (Gunnery.Board.cs). 2.22.9 K3 (D1): with
    /// a kind off (board mode off or shadow, or struck out for the round) its seats are vanilla's: the planner keeps no post
    /// (Gun) or no watch (Watch) and frees the ones it had (<see cref="PostsOn"/>, <see cref="WatchKept"/>). The seats stay
    /// owner-solved by the planner with Ask (SPEC-2.22.9 §7.2 cut item 1: Gun/Watch onto the board is 2.22.10's).
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>The watch's lease, the next watcher's during a handover, the second gunner's.</summary>
        private static ref BoardLease watchLease => ref Mine.watchLease;
        private static ref BoardLease incomingLease => ref Mine.incomingLease;
        private static ref BoardLease mateLease => ref Mine.mateLease;
        /// <summary>Since when the watch's / the next watcher's / the second gunner's lease was seen ended without its OnEnd (NaN: not).</summary>
        private static ref double watchLostAt => ref Mine.watchLostAt;
        private static ref double incomingLostAt => ref Mine.incomingLostAt;
        private static ref double mateLostAt => ref Mine.mateLostAt;
        /// <summary>The objective each of our leases is bound to (rebound when the seat's task is replaced).</summary>
        private static Dictionary<BoardLease, AIObjective> bound => Mine.bound;
        /// <summary>Bots that wouldn't take the watch (the board refused them), until when they aren't asked again.</summary>
        private static Dictionary<Character, double> watchRefused => Mine.watchRefused;
        /// <summary>A lease the board ended is released by its OnEnd; past this without one, the seat is freed here.</summary>
        private const double LostGrace = 3.0;
        /// <summary>A hand the board refused for a turret isn't asked again for this long (its next scan).</summary>
        private const double RefuseHold = 3.0;
        /// <summary>
        /// A bot the board refused the watch isn't picked again for this long (the roster's retry): a watch handed to a bot
        /// busy with life or ship work would be asked for and refused at every update.
        /// </summary>
        private const double WatchRefuseHold = ChangeRetry;
        /// <summary>
        /// A player at the watch's or the second gunner's turret this long (PlayerWatch): the bot comes off it when the
        /// sector moves (two updates) couldn't take it elsewhere, so a seat a player holds keeps no bot's lease.
        /// </summary>
        private const double PlayerSeatHold = 4.0;
        /// <summary>
        /// The watcher whose parked lease started a make-before-break hand-over: its lease ending (away past the expiry
        /// while the next one still walks) doesn't call the hand-over off, and no new lease is asked for it meanwhile.
        /// </summary>
        private static ref Character leaving => ref Mine.leaving;

        /// <summary>The Gun kind is on (not off, shadow or struck out).</summary>
        private static bool GunOn => WorkBoard.IsOn(WorkKind.Gun);
        /// <summary>The Watch kind is on (not off, shadow or struck out).</summary>
        private static bool WatchOn => WorkBoard.IsOn(WorkKind.Watch);
        /// <summary>2.22.9 K3 (D1): battle-station posts are kept: &lt;Gunnery combatgunners&gt; above 0 and the Gun kind on (off: vanilla's gunners).</summary>
        private static bool PostsOn => Settings.CombatGunners > 0 && GunOn;
        /// <summary>2.22.9 K3 (D1): the watch is kept: &lt;Gunnery watch&gt; on and the Watch kind on (off: nobody is put on watch).</summary>
        private static bool WatchKept => Settings.Watch && WatchOn;
        /// <summary>Why the posts are let go now (null: they may stay), the round line's words.</summary>
        private static string PostsOffWhy => Settings.CombatGunners <= 0 ? "已關閉" : !GunOn ? "砲位交給原版（工作板的砲位沒開）" : null;

        private static void ResetBoard()
        {
            leaving = null;
            watchOffered = false;
            watchLease = incomingLease = mateLease = null;
            watchLostAt = incomingLostAt = mateLostAt = double.NaN;
            bound.Clear();
            watchRefused.Clear();
            refused.Clear();
            gunOffers.Clear();
            published.Clear();
            careKeys.Clear();
            reserveKeys = 0;
            reserveNote = null;
            approach.Clear();
            awayFrom.Clear();
            standIns.Clear();
            playerSince.Clear();
            planHolders = 0;
        }

        /// <summary>A Gun key: the turret (its item's id); Sub 1 is the second gunner's seat.</summary>
        private static WorkKey GunKey(Gun g, int sub = 0) => new WorkKey(WorkKind.Gun, g?.Item?.ID ?? 0, sub);

        /// <summary>The watch's key (one watch per sub); Sub 1 is the next watcher during a handover.</summary>
        private static WorkKey WatchKey(int sub) => new WorkKey(WorkKind.Watch, 0, sub);

        /// <summary>The room a gunner sits in at this turret (its controller's), null when unknown.</summary>
        private static Hull SiteOf(Gun g) => g?.Controller?.Item?.CurrentHull ?? g?.Item?.CurrentHull;

        /// <summary>
        /// Who may take a post (the plan's need): aboard, fit, not escaping, not on a fire team, not helping a crewmate or
        /// cutting itself free, plus the board's leases. No busy threshold (NaN): 2.20.7's busy test (<see cref="Draftable"/>,
        /// AND-ed in <see cref="BoardFree"/>) exempts a turret task, so a bot its profile already seated at a turret above
        /// the combat priority is still the post's natural holder (a roster threshold dropped it and posted a second bot there).
        /// </summary>
        private static FreeNeed GunNeed(Hull site) => new FreeNeed(WorkKind.Gun, Balanced ? WorkClass.Ship : WorkClass.Station, float.NaN, site, FreeFlags.Aboard,
            FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Leased | FreeClaims.FireTeam | FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.Rescuer);

        /// <summary>Who may take the watch, as 2.20.7's roster asked it (Rotation.cs Hands): nothing at the watch's priority or above, no claim.</summary>
        private static FreeNeed WatchNeed => new FreeNeed(WorkKind.Watch, WorkClass.Station, Settings.WatchPriority, null, FreeFlags.Aboard | FreeFlags.IdleLikeIsFree,
            FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Leased | FreeClaims.FireTeam | FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.Rescuer);

        /// <summary>The lease is still the board's live one on its key.</summary>
        internal static bool Live(BoardLease lease)
        {
            if (lease == null) { return false; }
            try { return Leases.Holder(lease.Key) == lease; }
            catch (Exception e) { WorkBoard.Strike(lease.Kind, e); return false; }
        }

        /// <summary>Live and parked (its holder called away: the seat pins nothing, cover doesn't count on it).</summary>
        internal static bool Parked(BoardLease lease) => Live(lease) && lease.State == LeaseState.Parked;

        /// <summary>
        /// Asks the board for a lease (the owner's request, or with <paramref name="draft"/> the floor that ignores the mind),
        /// bound to <paramref name="objective"/> when given; null when refused, with the reason. Inside WorkBoard.Guard: the
        /// kind off, or an exception (a strike for the kind), gives null with <paramref name="why"/> null, which every caller
        /// takes as "no answer" for this update (2.22.9: no 2.20.7 delegate; a struck-out kind's seats go back to vanilla at
        /// the next update, <see cref="PostsOn"/>, <see cref="WatchKept"/>).
        /// </summary>
        internal static BoardLease Ask(WorkKind kind, Character bot, WorkOffer offer, FreeNeed need, string reason, AIObjective objective, bool draft, out string why)
        {
            BoardLease got = null;
            string said = null;
            bool answered = false;
            WorkBoard.Guard(kind, () =>
            {
                var verdict = draft
                    ? Leases.Draft(bot, offer, need, reason, objective, null, out got, out said)
                    : Leases.Request(bot, offer, need, reason, objective, null, out got, out said);
                if (verdict == AdmitVerdict.Refuse) { got = null; }
                if (got == null && string.IsNullOrEmpty(said)) { said = "沒有原因"; }
                if (got != null && objective != null) { BindTo(got, objective); }
                answered = true;
            });
            why = answered ? said : null;
            return answered ? got : null;
        }

        /// <summary>Releases our lease (the reference is cleared first, so its OnEnd finds nothing of ours to undo).</summary>
        internal static void Drop(ref BoardLease lease, LeaseEnd end, string why)
        {
            var held = lease;
            lease = null;
            if (held == null) { return; }
            bound.Remove(held);
            awayFrom.Remove(held);
            try
            {
                if (Live(held)) { Leases.Release(held, end, why ?? ""); }
            }
            catch (Exception e) { WorkBoard.Strike(held.Kind, e); }
        }

        /// <summary>Binds the lease to the seat's current task (again when the task was replaced: a move, a retarget).</summary>
        private static void BindTo(BoardLease lease, AIObjective objective)
        {
            if (lease == null || objective == null || (bound.TryGetValue(lease, out var was) && was == objective)) { return; }
            try
            {
                if (was != null) { Executor.Unbind(lease); }
                Executor.Bind(lease, objective);
                bound[lease] = objective;
            }
            catch (Exception e) { WorkBoard.Strike(lease.Kind, e); }
        }

        /// <summary>
        /// After every update: each seat holds exactly its lease. The kinds off: our references are forgotten (the board
        /// released the leases itself, with Reset); the seats themselves were let go by the update (PostsOn, WatchKept).
        /// </summary>
        private static void SyncLeases(Submarine mainSub, double now)
        {
            if (!WatchOn)
            {
                watchLease = incomingLease = null;
                watchLostAt = incomingLostAt = double.NaN;
            }
            else { WorkBoard.Guard(WorkKind.Watch, () => SyncWatch(mainSub, now)); }
            if (!GunOn)
            {
                mateLease = null;
                mateLostAt = double.NaN;
                foreach (var post in posts.Values) { post.Lease = null; }
            }
            else { WorkBoard.Guard(WorkKind.Gun, () => SyncPosts(now)); }
            foreach (var gone in bound.Keys.Where(l => !Live(l)).ToList()) { bound.Remove(gone); }
            foreach (var gone in awayFrom.Keys.Where(l => !Live(l)).ToList()) { awayFrom.Remove(gone); }
        }

        /// <summary>The watch and the next watcher: asked when set, released when gone, rebound when their task changed.</summary>
        private static void SyncWatch(Submarine mainSub, double now)
        {
            // A player has held the watch's turret past the sector moves: the bot comes off it (the player keeps watch there).
            if (watcher != null && GunOf(watch) is Gun seat && PlayerFor(seat) >= PlayerSeatHold)
            {
                Journal.Note(Journal.Handover, $"值班：釋出 {watcher.Name}｜玩家在用 {seat.Name}");
                Release($"玩家在用 {seat.Name}");
            }
            if (leaving != null && (leaving != watcher || incoming == null)) { leaving = null; }
            // The watcher handing over make-before-break after its lease parked: nothing to ask until the next one sits down.
            bool handingOver = leaving != null && watchLease == null;
            switch (handingOver ? Seat_Fine : Keep(ref watchLease, ref watchLostAt, watcher, WatchKey(0), watch, now))
            {
                case Seat_Lost: Journal.Note(Journal.Handover, $"值班：釋出 {watcher.Name}｜租約結束"); Release(null); break;
                case Seat_Ask:
                    var lease = AskWatch(mainSub, watcher, GunOf(watch), watch, now, out string why);
                    if (lease != null) { watchLease = lease; break; }
                    if (why == null) { break; }
                    Release(null);
                    break;
            }
            if (incoming != null) { Publish(WatchOffer(incomingGun, 1)); }
            switch (Keep(ref incomingLease, ref incomingLostAt, incoming, WatchKey(1), incomingWatch, now))
            {
                case Seat_Lost: CancelIncoming($"{incoming.Name} 的租約結束，{watcher?.Name} 繼續值班"); break;
                case Seat_Ask:
                    var lease = Ask(WorkKind.Watch, incoming, WatchOffer(incomingGun, 1), WatchNeed, $"接班：{incomingGun?.Name ?? "砲塔"}", incomingWatch, draft: false, out string why);
                    if (lease != null) { incomingLease = lease; break; }
                    if (why == null) { break; }
                    watchRefused[incoming] = now + WatchRefuseHold;
                    CancelIncoming($"{incoming.Name} 沒接（{why}），{watcher?.Name} 繼續值班");
                    break;
            }
        }

        /// <summary>
        /// Asks for the watch's lease for <paramref name="bot"/> at <paramref name="gun"/> (bound to <paramref name="objective"/>
        /// when given); every other hand busy or declining and the bot's mind declined: the floor (a voyage never goes without
        /// a watch for a mind's mood). Refused (<paramref name="why"/> set): the bot isn't picked again for a while, journalled.
        /// </summary>
        private static BoardLease AskWatch(Submarine mainSub, Character bot, Gun gun, AIObjective objective, double now, out string why)
        {
            string at = gun?.Name ?? "砲塔";
            var lease = Ask(WorkKind.Watch, bot, WatchOffer(gun), WatchNeed, $"值班：{at}", objective, draft: false, out why);
            if (lease == null && why != null && Minds.Declined(bot, WatchKey(0)) && PickHand(mainSub, now, bot, anyBusy: false).bot == null)
            {
                lease = Ask(WorkKind.Watch, bot, WatchOffer(gun), WatchNeed, $"值班：{at}（沒人肯接）", objective, draft: true, out why);
            }
            if (lease != null || why == null) { return lease; }
            watchRefused[bot] = now + WatchRefuseHold;
            Journal.Note(Journal.Handover, $"值班：{bot.Name} 沒接（{why}）→ 換下一個");
            return null;
        }

        /// <summary>The posts and the second gunner: the same, the post's turret in its key (a move asks for the new turret).</summary>
        private static void SyncPosts(double now)
        {
            foreach (var (bot, post) in posts.ToList())
            {
                switch (Keep(ref post.Lease, ref post.LeaseLostAt, bot, GunKey(post.Gun), post.Objective, now))
                {
                    case Seat_Lost: Journal.Note(Journal.Handover, $"砲位 {post.Gun.Name}：釋出 {bot.Name}｜租約結束"); ReleasePost(bot, null); break;
                    case Seat_Ask:
                        var lease = Ask(WorkKind.Gun, bot, OfferFor(post.Gun), GunNeed(SiteOf(post.Gun)), $"砲位：{post.Gun.Name}", post.Objective, draft: false, out string why);
                        if (lease != null) { post.Lease = lease; break; }
                        if (why == null) { break; }
                        ReleasePost(bot, $"沒接砲位（{why}）");
                        break;
                }
            }
            var mateGun = GunOf(mateWatch);
            // A player has held the second gunner's turret past the sector moves: it comes off (no bot lease on a player's seat).
            if (mate != null && mateGun != null && PlayerFor(mateGun) >= PlayerSeatHold)
            {
                Journal.Note(Journal.Handover, $"第二砲手：釋出 {mate.Name}｜玩家在用 {mateGun.Name}");
                ReleaseMate($"玩家在用 {mateGun.Name}");
                mateGun = null;
            }
            if (mate != null && mateGun != null) { Publish(OfferFor(mateGun, 1, WatchValue(mateGun))); }
            switch (Keep(ref mateLease, ref mateLostAt, mate, GunKey(mateGun, 1), mateWatch, now))
            {
                case Seat_Lost: ReleaseMate("租約結束"); break;
                case Seat_Ask:
                    var lease = Ask(WorkKind.Gun, mate, OfferFor(mateGun, 1, WatchValue(mateGun)), GunNeed(SiteOf(mateGun)), $"第二砲手：{mateGun?.Name ?? "砲塔"}", mateWatch, draft: false, out string why);
                    if (lease != null) { mateLease = lease; break; }
                    if (why == null) { break; }
                    ReleaseMate($"沒接（{why}）");
                    break;
            }
        }

        private const int Seat_Fine = 0, Seat_Ask = 1, Seat_Lost = 2;

        /// <summary>
        /// One seat against its lease: no holder → release; a lease of another bot or key (a move, a new watcher) → released,
        /// ask anew; ours and live → rebound; ours, same key, ended by the board → its OnEnd frees the seat, or after
        /// <see cref="LostGrace"/> the caller does (Seat_Lost).
        /// </summary>
        private static int Keep(ref BoardLease lease, ref double lostAt, Character holder, WorkKey key, AIObjective objective, double now)
        {
            if (holder == null || objective == null)
            {
                Drop(ref lease, LeaseEnd.Released, "座位空了");
                lostAt = double.NaN;
                return Seat_Fine;
            }
            if (lease != null && (lease.Bot != holder || !lease.Key.Equals(key)))
            {
                Drop(ref lease, LeaseEnd.Released, lease.Bot != holder ? "換人" : "換砲塔");
                lostAt = double.NaN;
            }
            if (lease == null) { return Seat_Ask; }
            if (Live(lease))
            {
                lostAt = double.NaN;
                BindTo(lease, objective);
                return Seat_Fine;
            }
            if (double.IsNaN(lostAt)) { lostAt = now; }
            // R20 hold: a lost seat's grace before the lease is dropped
            if (now - lostAt < LostGrace) { return Seat_Fine; }
            lease = null;
            lostAt = double.NaN;
            return Seat_Lost;
        }

        /// <summary>
        /// Removes the bot's other turret tasks (they would compete with the one kept); with the turret kinds on, each is
        /// also forgotten by the task spawner (C-F3: three writers of turret tasks).
        /// </summary>
        private static void DropTurretTasks(Character bot, AIObjectiveManager manager, AIObjective keep, AIObjective keep2 = null)
        {
            var removed = GunOn || WatchOn ? new List<AIObjective>() : null;
            manager.Objectives.RemoveAll(o =>
            {
                bool drop = o != keep && o != keep2 && o is AIObjectiveOperateItem op && op.Component is Turret;
                if (drop) { removed?.Add(o); }
                return drop;
            });
            if (removed == null) { return; }
            foreach (var o in removed) { TaskSpawner.Forget(bot, o); }
        }

        /// <summary>The player at the turret's controls (PlayerWatch: the controller or the turret itself), null: none.</summary>
        private static Character PlayerAtGun(Gun g) => g?.Controller?.Item == null ? null : PlayerWatch.AtItem(g.Controller.Item) ?? PlayerWatch.AtItem(g.Item);
    }
}
