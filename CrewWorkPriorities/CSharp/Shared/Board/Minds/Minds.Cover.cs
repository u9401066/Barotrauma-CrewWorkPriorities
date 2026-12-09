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
        public const float CoverBand = 59.3f;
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
            /// <summary>When it was asked (game seconds).</summary>
            public double Since;
        }

        private static readonly Dictionary<int, CoverAsk> covers = new Dictionary<int, CoverAsk>();
        /// <summary>Cover leases whose end is already queued (one release each).</summary>
        private static readonly HashSet<BoardLease> ending = new HashSet<BoardLease>();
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

        /// <summary>Aboard, not hurt, not escaping, not on something more important.</summary>
        private static FreeNeed CoverNeed(WorkOffer offer) =>
            new FreeNeed(WorkKind.Cover, WorkClass.Support, float.NaN, HullById(offer.SiteHull), FreeFlags.Aboard, FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Leased);

        /// <summary>The walk to the asker for an armed bot that isn't the asker; +infinity otherwise.</summary>
        private static float CoverCost(Character bot, WorkOffer offer)
        {
            if (bot == null || bot.ID == offer.Key.Target || !Armed(bot, drawn: false)) { return float.PositiveInfinity; }
            var asker = offer.Key.Target > 0 && offer.Key.Target <= ushort.MaxValue ? Entity.FindEntityByID((ushort)offer.Key.Target) as Character : null;
            var to = asker?.CurrentHull ?? HullById(offer.SiteHull);
            return to == null ? float.PositiveInfinity : HullChart.Seconds(bot, to);
        }

        /// <summary>The Cover offer for a request (republished every second while it stands); for a player's task it says so.</summary>
        private static WorkOffer CoverOffer(Character asker, WorkKey key, Hull room, bool forPlayer) =>
            new WorkOffer(key, $"掩護 {asker.Name}（{Awareness.RoomName(room)}）", "心智", 40f, siteHull: room.ID, cls: WorkClass.Support,
                needs: WorkNeeds.Armed | (forPlayer ? WorkNeeds.ForPlayer : WorkNeeds.None), ttl: 5f);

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
            var offer = CoverOffer(asker, key, room, forPlayer);
            bool standing = covers.TryGetValue(asker.ID, out var old) && old.Key.Equals(key);
            if (!standing)
            {
                var need = CoverNeed(offer);
                bool any = false;
                foreach (var c in Character.CharacterList)
                {
                    if (c != asker && Config.IsManagedBot(c) && Armed(c, drawn: false) && Roster.WhyNot(c, need) == null) { any = true; break; }
                }
                if (!any) { return false; }
            }
            covers[asker.ID] = new CoverAsk { Asker = asker, Key = key, Task = task.Key, Room = room, ForPlayer = forPlayer, Since = standing ? old.Since : now };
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
                    WorkFeed.Publish(CoverOffer(asker, ask.Key, ask.Room, ask.ForPlayer));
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
            bool over = Timing.TotalTime - lease.GrantedAt > CoverFor || asker == null || asker.Removed || asker.IsDead;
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
