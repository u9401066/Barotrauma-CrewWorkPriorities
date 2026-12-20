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
    /// The turret kinds on the work board (2.21.0): Gun (battle posts and the second gunner) and Watch, still solved by
    /// 2.20.7's seat planner and watch roster, now with the roster's free test, the drafted bot's lease value as its draft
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
        private static readonly Dictionary<Character, (double At, float Dist, bool Shrank)> approach = new Dictionary<Character, (double, float, bool)>();
        /// <summary>Since when each of our post / watch leases' holders has been doing something else (the smoke check's "租約逾時沒收回").</summary>
        private static readonly Dictionary<BoardLease, double> awayFrom = new Dictionary<BoardLease, double>();
        /// <summary>Every stand-in hand-over of the watch this round: when, in combat, the damage-control level, who (the smoke check).</summary>
        private static readonly List<(double At, bool Combat, int Level, string Who)> standIns = new List<(double, bool, int, string)>();
        /// <summary>Since when a player has been at each turret's controls (PlayerWatch, Gun kind on; the smoke check).</summary>
        private static readonly Dictionary<Item, double> playerSince = new Dictionary<Item, double>();

        /// <summary>For the smoke check: seconds a player has been at this turret (0: none, or the Gun kind off).</summary>
        internal static double PlayerFor(Gun g) => g?.Item != null && playerSince.TryGetValue(g.Item, out double since) ? Timing.TotalTime - since : 0.0;

        /// <summary>The Gun kind's spec (owner-solved: the seat planner).</summary>
        public static KindSpec GunSpec() => new KindSpec(WorkKind.Gun)
        {
            ParkAfter = 5f,
            ExpireAfter = 10f,
            Present = GunPresent,
            OnPark = GunParked,
            OnEnd = GunEnded,
        };

        /// <summary>The Watch kind's spec (owner-solved: the watch roster and its make-before-break hand-over).</summary>
        public static KindSpec WatchSpec() => new KindSpec(WorkKind.Watch)
        {
            // The 20 s away clock is WatchPresent's own (counted from leaving, as 2.20.7's): the board parks it at the next update after.
            ParkAfter = (float)UpdateInterval,
            ExpireAfter = 10f,
            Present = WatchPresent,
            OnPark = WatchParked,
            OnEnd = WatchEnded,
            OnRelief = WatchRelief,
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
            return Seen(lease, bot, task, gun, Timing.TotalTime, suitTrip: true);
        }

        /// <summary>
        /// The watch is present as a post is, and for <see cref="HandoverDelay"/> seconds after its holder left it; past that
        /// (2.20.7's away clock, counted from leaving) it stays present only in combat or a crisis (2.20.5) or while nobody
        /// could stand in, so the stand-in comes at the first update someone can, as in 2.20.7.
        /// </summary>
        private static bool WatchPresent(BoardLease lease)
        {
            var bot = lease?.Bot;
            if (bot == null) { return false; }
            double now = Timing.TotalTime;
            if (lease.Key.Sub == 1) { return incoming == bot && (Seen(lease, bot, incomingWatch, incomingGun, now, suitTrip: false) || AwayFor(lease, now) < HandoverDelay); }
            if (watcher != bot) { return false; }
            if (Seen(lease, bot, watch, GunOf(watch), now, suitTrip: false)) { return true; }
            // 2.20.5: in combat the profiles and the gunner placement decide, a crisis needs every hand: never parked then.
            if (WorldState.InCombat || DamageControl.Level >= 2) { return true; }
            if (AwayFor(lease, now) < HandoverDelay) { return true; }
            // As 2.20.7's away clock: the watch is only taken from a bot called away when someone can stand in.
            return Submarine.MainSub is Submarine sub && PickHand(sub, now, bot, anyBusy: false).bot == null;
        }

        /// <summary>Seconds the lease's holder has been away from its seat (0: at it; Seen keeps the clock).</summary>
        private static double AwayFor(BoardLease lease, double now) => awayFrom.TryGetValue(lease, out double since) ? now - since : 0.0;

        /// <summary>
        /// The seat's task is current, or alive with the bot walking nearer, or (a gun post, <paramref name="suitTrip"/>) alive
        /// while the bot fetches its diving gear (2.20.7 kept a post through a suit trip: "the diving gear still goes first",
        /// and the gunner comes back to it; the watch never had that: its holder away for any reason is stood in for after
        /// HandoverDelay); the time away is noted for the smoke check.
        /// </summary>
        private static bool Seen(BoardLease lease, Character bot, AIObjective task, Gun gun, double now, bool suitTrip)
        {
            var manager = ManagerOf(bot);
            if (task == null || manager == null) { return lease.Objective != null && Executor.Alive(manager, lease.Objective); }
            bool present = manager.CurrentObjective == task ||
                (Executor.Alive(manager, task) && gun?.Controller?.Item != null && Approaching(bot, gun.Controller.Item, now)) ||
                (suitTrip && Executor.Alive(manager, task) && FetchingGear(manager.CurrentObjective));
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
        /// The watch's lease parked (away 20 s with a stand-in free, or taken by the helm): 2.20.7's stand-in, make before
        /// break while the watcher still sits at its turret; nobody free: parked and said. Never in combat or a crisis.
        /// </summary>
        private static void WatchParked(BoardLease lease, string why)
        {
            if (lease == null || lease != watchLease || watcher != lease.Bot) { return; }
            if (WorldState.InCombat || DamageControl.Level >= 2) { return; }
            var mainSub = Submarine.MainSub;
            if (mainSub == null || !OrderPrefab.Prefabs.TryGet(OperateWeapons, out OrderPrefab prefab)) { return; }
            var gun = GunOf(watch);
            bool seated = gun != null && watcher.IsAnySelectedItem(gun.Controller.Item);
            string what = Executor.Trips.Describe(ManagerOf(watcher)?.CurrentObjective);
            var old = watcher;
            if (StandIn(mainSub, prefab, Timing.TotalTime, seated, what))
            {
                // Make before break: the parked lease expires while the next one may still walk; that mustn't call it off.
                if (incoming != null && watcher == old) { leaving = old; }
                return;
            }
            Journal.Note(Journal.Handover, $"值班：{watcher.Name} 被叫走了（{why}），值班先空著（沒有人能接）");
            Speech.Say(watcher, Talk.Chatter, Topic.Gunnery, Lines.Get("stations.watch.parked", "我被叫走了，[gun]的值班先空著。", ("gun", gun?.Name ?? "砲塔")), "cwpwatchparked", 120f);
        }

        /// <summary>The board ended the watch's (or the next watcher's) lease: the watch is freed, the handover called off.</summary>
        private static void WatchEnded(BoardLease lease, LeaseEnd end, string why)
        {
            if (lease == null) { return; }
            if (lease == incomingLease)
            {
                incomingLease = null;
                if (!Keeps(end) && incoming == lease.Bot) { CancelIncoming($"{incoming.Name}：{EndReason(lease, end, why)}，{watcher?.Name} 繼續值班"); }
                return;
            }
            if (lease != watchLease) { return; }
            watchLease = null;
            if (Keeps(end) || watcher != lease.Bot) { return; }
            // Handing over make-before-break (its park started it): the next one sits down, then this one comes off.
            if (leaving == watcher && incoming != null) { return; }
            Journal.Note(Journal.Handover, $"值班：釋出 {watcher.Name}｜{EndReason(lease, end, why)}");
            Release(null);
        }

        /// <summary>
        /// A relief was granted for the watch (a mind proposing it): 2.20.5's make-before-break hand-over to that bot; never
        /// in combat or a crisis (2.20.5: the profiles and the gunner placement decide then), recorded for the smoke check.
        /// </summary>
        private static void WatchRelief(BoardLease lease, Character reliever)
        {
            if (lease == null || lease != watchLease || watcher != lease.Bot || reliever == null || reliever == watcher) { return; }
            if (WorldState.InCombat || DamageControl.Level >= 2) { return; }
            if (!OrderPrefab.Prefabs.TryGet(OperateWeapons, out OrderPrefab prefab)) { return; }
            var old = watcher;
            double now = Timing.TotalTime;
            var gun = HandOver(reliever, prefab, now, keepSeat: true);
            if (gun == null) { return; }
            NoteHandOver(now, $"{old.Name} → {reliever.Name}（換班）");
            Journal.Note(Journal.Handover, $"值班：{old.Name} → {reliever.Name}（換班，{(incoming == reliever ? "等他坐好再下來" : "馬上交")}）");
        }

        /// <summary>Records a hand-over the watch's lease made (a stand-in, a relief) for the smoke check's combat rule.</summary>
        private static void NoteHandOver(double now, string who)
        {
            standIns.Add((now, WorldState.InCombat, DamageControl.Level, who));
            if (standIns.Count > 32) { standIns.RemoveAt(0); }
        }

        /// <summary>
        /// The stand-in (代班) for a watcher called away (2.20.7's Maintain, and the parked watch lease): the best free
        /// gunner with a contact out there, else the roster's next; the cut-short shift counts whole. False: nobody free.
        /// </summary>
        private static bool StandIn(Submarine mainSub, OrderPrefab prefab, double now, bool keepSeat, string what)
        {
            var (bot, _) = Alarm ? BestGunner(mainSub, now, watcher) : (null, null);
            if (bot == null) { (bot, _) = PickHand(mainSub, now, watcher, anyBusy: false); }
            if (bot == null)
            {
                Note($"[CWP] 砲塔值班暫停：{watcher.Name} 在處理 {what}，沒有空閒的人接手", Color.Orange);
                return false;
            }
            var old = watcher;
            // The shift cut short counts as a whole one (ChargedShift): the bot called away most isn't first again.
            stood[old] = (stood.TryGetValue(old, out double had) ? had : 0.0) + ChargedShift(stint, ShiftLength) - stint;
            var next = HandOver(bot, prefab, now, keepSeat);
            if (next == null) { return true; }
            NoteHandOver(now, $"{old.Name} → {bot.Name}（代班）");
            Log($"[CWP] 值班交接：代班，{old.Name} 去處理 {what} → {bot.Name}（武器 {bot.GetSkillLevel(WeaponsSkill):0}，本回合值班 {Minutes(bot)} 分）接手 {next.Name}", Color.LightBlue);
            Speech.Say(bot, Talk.Chatter, Topic.Gunnery, $"{old.DisplayName}去忙了，{next.Name}我來顧。", "cwpwatchswap", 120f);
            if (WatchOn) { Journal.Note(Journal.Handover, $"值班：{old.Name} → {bot.Name}（{old.Name} 去{what}，{(incoming == bot ? "等他坐好再交" : "馬上交")}）"); }
            return true;
        }

        /// <summary>The ends after which the seat stays as 2.20.7 has it: the round or the kind reset, the fallback.</summary>
        private static bool Keeps(LeaseEnd end) => end == LeaseEnd.Reset || end == LeaseEnd.Fallback;

        /// <summary>Why a lease ended, in the journal's words: called away (and to what), or the board's own reason.</summary>
        private static string EndReason(BoardLease lease, LeaseEnd end, string why) =>
            end == LeaseEnd.Expired || end == LeaseEnd.Preempted ? $"被叫去做別的（{Executor.Trips.Describe(ManagerOf(lease.Bot)?.CurrentObjective)}）"
            : !string.IsNullOrEmpty(why) ? why
            : end == LeaseEnd.Unfit ? "受傷或不適合值勤" : end == LeaseEnd.Ordered ? "收到玩家指令" : end == LeaseEnd.Player ? "玩家接手" : "租約結束";

        /// <summary>For the smoke check: each live post / watch / second-gunner lease and how long its holder has done something else (0: at it).</summary>
        internal static IEnumerable<(BoardLease Lease, double Away)> SeatLeases()
        {
            double now = Timing.TotalTime;
            var mine = posts.Values.Select(p => p.Lease).Concat(new[] { watchLease, incomingLease, mateLease });
            foreach (var lease in mine.Where(Live).ToList())
            {
                yield return (lease, awayFrom.TryGetValue(lease, out double since) ? now - since : 0.0);
            }
        }

        /// <summary>For the smoke check: the watch's stand-in hand-overs this round (when, in combat, the damage-control level, who).</summary>
        internal static IReadOnlyList<(double At, bool Combat, int Level, string Who)> StandIns => standIns;

        // 2.22.9 C0 (SPEC-2.22.9 §3.6, §4.3): the board-solved Gun and Watch kinds' NeedOf/Cost, stubs K3 fills and wires into
        // GunSpec/WatchSpec when it flips their Solver to Board (the names avoid the planner's own GunNeed(Hull) and WatchNeed).

        /// <summary>2.22.9 (C0 stub, K3 fills): the free test for a gun seat's offer (CanMan's terms). C0: the default free test.</summary>
        internal static FreeNeed GunNeedOf(WorkOffer offer) => FreeNeed.For(offer);

        /// <summary>2.22.9 (C0 stub, K3 fills): a bot's cost for a gun seat (the draft's terms, seconds). C0: +infinity (not offered).</summary>
        internal static float GunCostOf(Character bot, WorkOffer offer) => float.PositiveInfinity;

        /// <summary>2.22.9 (C0 stub, K3 fills): the free test for a watch post's offer. C0: the default free test.</summary>
        internal static FreeNeed WatchNeedOf(WorkOffer offer) => FreeNeed.For(offer);

        /// <summary>2.22.9 (C0 stub, K3 fills): a bot's cost for a watch post (the rotation's terms, seconds). C0: +infinity (not offered).</summary>
        internal static float WatchCostOf(Character bot, WorkOffer offer) => float.PositiveInfinity;
    }
}
