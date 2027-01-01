// 2.21.0 minds (WP7): the Cover kind — a bot asks for someone armed to come along into a room with a known hostile.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Cover requests: a mind going to help someone (Treat, Carry, Help) in a room with a hostile it knows of publishes
    /// Cover(asker, room); the board gives it to an armed, free bot, who follows the asker (vanilla's go-to, repeating,
    /// 150 px) for at most 60 s or until the asker's task ends. Nobody armed and free: the asker says so and goes alone.
    /// </summary>
    internal static partial class Minds
    {
        /// <summary>The follower's go-to priority while it covers (below orders and reflexes, above posts).</summary>
        public const float CoverBand = Bands.Cover;
        /// <summary>A cover lasts at most this long (seconds).</summary>
        public const double CoverFor = 60.0;
        /// <summary>How close the follower keeps to the asker (pixels).</summary>
        private const float CoverClose = 150f;

        /// <summary>One cover request.</summary>
        private sealed class CoverAsk
        {
            /// <summary>Who asked.</summary>
            public Character Asker;
            /// <summary>The Cover task's key (Cover, asker, room).</summary>
            public WorkKey Key;
            /// <summary>The asker's own task.</summary>
            public WorkKey Task;
            /// <summary>The room with the hostile.</summary>
            public Hull Room;
            /// <summary>The asker's task is for a player (the cover then can't be declined either).</summary>
            public bool ForPlayer;
            /// <summary>2.21.1 (WP8): the work the cover protects (its class, clock and floor are the cover's; null: Support as in 2.21.0).</summary>
            public WorkOffer? Protects;
            /// <summary>When it was asked (game seconds).</summary>
            public double Since;
        }

        private static Dictionary<int, CoverAsk> covers => Mine.covers;
        /// <summary>Cover leases whose end is already queued (one release each).</summary>
        private static HashSet<BoardLease> ending => Mine.ending;
        private static readonly List<int> coversDone = new List<int>();

        /// <summary>The Cover kind: solved by the board among armed free bots; the follower's go-to at <see cref="CoverBand"/>.</summary>
        private static KindSpec BuildCoverSpec() => new KindSpec(WorkKind.Cover)
        {
            Solver = KindSolver.Board,
            NeedOf = CoverNeed,
            Cost = CoverCost,
            Band = (lease, objective, ruled) => lease?.Bot != null && Roster.Unfit(lease.Bot) ? ruled : Math.Max(ruled, CoverBand),
            ParkCap = true,
            OnGrant = StartCover,
            OnEnd = EndCover,
        };

        /// <summary>
        /// Aboard, not hurt, not escaping, not on something more important than Support (2.21.0's rule, whatever class the
        /// cover takes from the work it protects: that class keeps it from being declined, it doesn't let it take people off
        /// a patient, the ship, a gun, the helm or the watch; review fixes 2).
        /// </summary>
        private static FreeNeed CoverNeed(WorkOffer offer) =>
            new FreeNeed(WorkKind.Cover, WorkClass.Support, float.NaN, HullById(offer.SiteHull), FreeFlags.Aboard,
                FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Leased);

        /// <summary>The walk to the asker for an armed bot that isn't the asker and isn't on critical work; +infinity otherwise.</summary>
        private static float CoverCost(Character bot, WorkOffer offer)
        {
            if (bot == null || bot.ID == offer.Key.Target || !Armed(bot, drawn: false) || OnCriticalWork(bot)) { return float.PositiveInfinity; }
            var asker = offer.Key.Target > 0 && offer.Key.Target <= ushort.MaxValue ? Entity.FindEntityByID((ushort)offer.Key.Target) as Character : null;
            var to = asker?.CurrentHull ?? HullById(offer.SiteHull);
            return to == null ? float.PositiveInfinity : HullChart.Seconds(bot, to);
        }

        /// <summary>
        /// The Cover offer for a request (republished every second while it stands); for a player's task it says so. 2.21.1
        /// (WP8, &lt;MindFixes coverclass&gt;): it takes the class, the clock and the floor of the work it protects
        /// (<paramref name="protects"/>: a rescue is Life, so its cover is never declined; an errand's stays Support);
        /// unknown: Support.
        /// </summary>
        private static WorkOffer CoverOffer(Character asker, WorkKey key, Hull room, bool forPlayer, WorkOffer? protects)
        {
            var needs = WorkNeeds.Armed | (forPlayer ? WorkNeeds.ForPlayer : WorkNeeds.None);
            string label = $"掩護 {asker.Name}（{Awareness.RoomName(room)}）";
            if (protects is not WorkOffer work || work.Class >= WorkClass.Support)
            {
                return new WorkOffer(key, label, "心智", 40f, siteHull: room.ID, cls: WorkClass.Support, needs: needs, ttl: 5f);
            }
            return new WorkOffer(key, label, "心智", LeaseRules.ClassValue(work.Class), work.Clock, room.ID, work.Class, needs, ttl: 5f, floor: work.Floor);
        }

        /// <summary>The work the asker's cover protects now: its lease's offer on that task (the latest clock), else the task as asked.</summary>
        private static WorkOffer? Protected(Character asker, WorkKey task, WorkOffer? asked)
        {
            var lease = Leases.Holder(task);
            return lease != null && lease.Bot == asker ? lease.Offer : asked;
        }

        /// <summary>
        /// Can cover now (2.21.1 WP8: and isn't shaken, so the ask isn't refused as soon as it's made): an armed managed bot
        /// other than the asker that the roster finds free for the cover.
        /// </summary>
        private static bool CanCover(Character c, Character asker, in FreeNeed need) =>
            c != asker && Config.IsManagedBot(c) && Armed(c, drawn: false) && Roster.WhyNot(c, need) == null && !Shaken(c) && !OnCriticalWork(c);

        /// <summary>
        /// 2.21.1 (WP8, &lt;MindFixes coverclass&gt;): the bot holds work a cover must not take it from: an exclusive lease more
        /// important than Support (a patient, the ship with or without a clock, a gun, the helm, the watch) or a standby
        /// (a reserve, which a Life or Ship offer would otherwise break). The cover keeps the protected work's class only so
        /// no mind declines it; by its worth a Life cover would otherwise park all of these.
        /// </summary>
        private static bool OnCriticalWork(Character bot)
        {
            if (bot == null) { return false; }
            if (Leases.Of(bot) is BoardLease held && held.Kind != WorkKind.Cover && held.Class < WorkClass.Support) { return true; }
            foreach (var l in Leases.All(bot))
            {
                if (l.Hold == LeaseHold.Reserve && l.Live && l.State != LeaseState.Parked) { return true; }
            }
            return false;
        }

        /// <summary>The bot's mind is shaken now (stress at its shaken line, scaled with the strength); never while the minds are off.</summary>
        internal static bool Shaken(Character bot)
        {
            float s = Strength;
            return s > 0f && !Bypass && minds.TryGetValue(bot, out var mind) && mind.State.Stress >= MindRules.ShakenLine(s);
        }

        /// <summary>
        /// Asks for a cover into the task's room, the one publisher of Cover tasks (a mind's own fear, and the caregivers'
        /// ask through Patients); false when the board doesn't do covers (the Cover kind off: refuse="false", cwp_board off
        /// cover) or no armed bot is free (the asker goes alone and says so). <paramref name="task"/> is the asker's own task
        /// (Treat, Carry, Help), which the request follows; never a Cover task. A request for the same room that stands
        /// (asked before, perhaps already followed by someone, who is then no longer "free") is kept: it takes the new task
        /// and keeps its start (the 60 s cap).
        /// </summary>
        private static bool AskCover(Character asker, in WorkOffer task, double now)
        {
            if (!WorkBoard.IsOn(WorkKind.Cover) || task.Key.Kind == WorkKind.Cover) { return false; }
            var room = HullById(task.SiteHull) ?? asker.CurrentHull;
            if (room == null) { return false; }
            var key = new WorkKey(WorkKind.Cover, asker.ID, room.ID);
            bool forPlayer = (task.Needs & WorkNeeds.ForPlayer) != 0;
            var protects = Protected(asker, task.Key, task);
            var offer = CoverOffer(asker, key, room, forPlayer, protects);
            bool standing = covers.TryGetValue(asker.ID, out var old) && old.Key.Equals(key);
            if (old != null && !standing)
            {
                WorkFeed.Resolve(old.Key, WorkOutcome.Gone, "掩護位置已改變");
                covers.Remove(asker.ID);
            }
            if (!standing)
            {
                var need = CoverNeed(offer);
                bool any = false;
                foreach (var c in Character.CharacterList)
                {
                    if (CanCover(c, asker, need)) { any = true; break; }
                }
                if (!any) { return false; }
            }
            covers[asker.ID] = new CoverAsk { Asker = asker, Key = key, Task = task.Key, Room = room, ForPlayer = forPlayer, Protects = protects, Since = standing ? old.Since : now };
            WorkFeed.Publish(offer);
            return true;
        }

        /// <summary>
        /// The caregivers' standing request (Patients, every second while a caregiver holds a patient in a room with a
        /// hostile it knows of): asked again each second, so an ask nobody could take is tried again as soon as an armed bot
        /// is free, and a request that stands follows the caregiver's patient of now (the next patient in the same room keeps
        /// the cover). Only the line is the caller's to pace. False: no cover (the kind off, nobody armed and free now).
        /// </summary>
        internal static bool KeepCover(Character asker, in WorkOffer task, double now)
        {
            if (Bypass || asker == null || !Config.IsAuthority) { return false; }
            try { return AskCover(asker, task, now); }
            catch (Exception e) { ModLog.Error("Minds.KeepCover", e); return false; }
        }

        /// <summary>The actual job that requested this guard. The asker and the beneficiary can be different people.</summary>
        internal static WorkKey CoveredTask(WorkKey key) =>
            key.Kind == WorkKind.Cover && covers.TryGetValue(key.Target, out var ask) && ask.Key.Equals(key) ? ask.Task : default;

        /// <summary>Keeps the requests published while the asker is on its task (at most 60 s); resolves the rest.</summary>
        private static void TickCovers(double now)
        {
            if (covers.Count == 0) { return; }
            coversDone.Clear();
            foreach (var pair in covers)
            {
                var ask = pair.Value;
                var asker = ask.Asker;
                string why = asker == null || asker.Removed || asker.IsDead || asker.IsIncapacitated ? "要求的人倒下或不在了"
                    : now - ask.Since > CoverFor ? "超過 60 秒"
                    : now - ask.Since > 5.0 && Leases.Holder(ask.Task)?.Bot != asker ? "要求的人不再做那件事"
                    : null;
                if (why == null)
                {
                    WorkFeed.Publish(CoverOffer(asker, ask.Key, ask.Room, ask.ForPlayer, Protected(asker, ask.Task, ask.Protects)));
                    continue;
                }
                coversDone.Add(pair.Key);
                WorkFeed.Resolve(ask.Key, WorkOutcome.Gone, why);
            }
            foreach (var id in coversDone) { covers.Remove(id); }
        }

        /// <summary>Granted (at the follower's safe point): vanilla's go-to following the asker, bound to the lease.</summary>
        private static void StartCover(BoardLease lease)
        {
            var bot = lease?.Bot;
            var asker = lease == null || lease.Key.Target <= 0 || lease.Key.Target > ushort.MaxValue ? null : Entity.FindEntityByID((ushort)lease.Key.Target) as Character;
            var ai = bot?.AIController as HumanAIController;
            var manager = ai?.ObjectiveManager;
            if (manager == null || asker == null || asker.Removed || asker.IsDead) { return; }
            AIObjectiveGoTo follow = null;
            follow = new AIObjectiveGoTo(asker, bot, manager, repeat: true, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: CoverClose)
            {
                SpeakIfFails = false,
                DebugLogWhenFails = false,
                AllowGoingOutside = false,
                IgnoreIfTargetDead = true,
                PriorityGetter = () => CoverPriority(lease, follow, asker),
            };
            // V1 grant: the Cover kind's OnGrant (the board granted this lease); bound to it by Executor.Bind below.
            manager.AddObjective(follow);
            lease.Objective = follow;
            Executor.Bind(lease, follow);
            ai.SortTimer = 0f;
            Journal.Note(Journal.Mind, $"{bot.Name}：去掩護 {asker.Name}（{Awareness.RoomName(asker.CurrentHull)}）");
        }

        /// <summary>
        /// The follower's go-to priority: <see cref="CoverBand"/> while its lease is live and the cover lasts; otherwise it gives
        /// itself up (an orphan never stays) and the lease's end is queued once.
        /// </summary>
        private static float CoverPriority(BoardLease lease, AIObjectiveGoTo follow, Character asker)
        {
            bool live = WorkBoard.Active && Leases.Holder(lease.Key) == lease;
            bool over = GameClock.Now - lease.GrantedAt > CoverFor || asker == null || asker.Removed || asker.IsDead;
            if (live && !over) { return CoverBand; }
            if (follow != null) { follow.Abandon = true; }
            if (live && ending.Add(lease)) { WorkBoard.Defer(lease.Bot, () => Leases.Release(lease, LeaseEnd.Done, "掩護結束")); }
            return 0f;
        }

        /// <summary>Ended (at a safe point): the go-to goes.</summary>
        private static void EndCover(BoardLease lease, LeaseEnd end, string why)
        {
            if (lease == null) { return; }
            ending.Remove(lease);
            if (lease.Objective is AIObjectiveGoTo follow)
            {
                follow.Abandon = true;
                var manager = (lease.Bot?.AIController as HumanAIController)?.ObjectiveManager;
                manager?.Objectives.Remove(follow);
            }
            if (lease.Bot != null) { Journal.Note(Journal.Mind, $"{lease.Bot.Name}：掩護結束（{why}）"); }
        }
    }
}
