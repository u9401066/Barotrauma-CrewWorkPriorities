// 2.27.0 (package W): the Keep kind's board callbacks: who takes the watch, for how long, and the walk aboard. They run at the
// holder's safe point (WorkBoard.Apply), never inside vanilla's loops.
using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who has the watch: the cheapest bid on the board, once a second. Nobody takes it from the holder while he can stand it and his
    /// shift isn't up; then his own cost rises above what the board holds a lease by, and whoever stood least takes over.
    /// </summary>
    internal static partial class ShipWatch
    {
        /// <summary>The offer's value: a station's.</summary>
        private const float OfferValue = 100f;
        /// <summary>The room is looked for again this often (a reactor room doesn't move; a destroyed one does).</summary>
        private const double PostEvery = 10.0;
        /// <summary>The walk aboard ranks as the bot's second profile task, under every order.</summary>
        private static float WalkPriority => Math.Max(Config.MinPriority, Config.TopPriority - Config.Step);

        /// <summary>The kind's spec (App/BoardKinds): board-solved, a tether; no objective of its own, present means aboard.</summary>
        public static KindSpec Spec() => new KindSpec(WorkKind.Keep)
        {
            Solver = KindSolver.Board,
            NeedOf = offer => new FreeNeed(WorkKind.Keep, offer.Class, float.NaN, Leases.HullOf(offer.SiteHull), FreeFlags.Aboard, FreeClaims.Unfit | FreeClaims.Escape),
            Cost = Cost,
            Present = lease => WorldState.IsAboard(lease.Bot, Submarine.MainSub) || (Mine.walk?.character == lease.Bot && Executor.Alive(Manager(lease.Bot), Mine.walk)),
            OnGrant = Granted,
            OnEnd = Ended,
        };

        private static AIObjectiveManager Manager(Character bot) => (bot?.AIController as HumanAIController)?.ObjectiveManager;

        /// <summary>
        /// A bot's seconds (<see cref="WatchRules.Cost"/>); +infinity: no way there, at an operation, a caregiver with a patient waiting,
        /// or the watch isn't to be had: the holder can stand it and his shift isn't up, or it is and this one has work in hand (nobody
        /// drops what he carries for a change of shift; he is asked again when he is done).
        /// </summary>
        private static float Cost(Character bot, WorkOffer offer)
        {
            if (Leases.HullOf(offer.SiteHull) is not Hull site || Surgery.Operates(bot)) { return float.PositiveInfinity; }
            bool caregiver = WorldState.IsCaregiver(bot);
            if (caregiver && Gunnery.SeriousPatient()) { return float.PositiveInfinity; }
            var lease = Current;
            bool up = lease != null && ShiftUp(lease, GameClock.Now);
            if (lease != null && lease.Bot != bot && WorldState.IsAble(lease.Bot) && (!up || Leases.Of(bot) != null)) { return float.PositiveInfinity; }
            float walk = HullChart.Seconds(bot, site);
            if (float.IsInfinity(walk) || float.IsNaN(walk)) { return float.PositiveInfinity; }
            // Work ashore as well: the watch would park it for as long as he stands, with what he carries still on him.
            bool last = caregiver || Share(bot) <= 0f || (Leases.Of(bot) is BoardLease job && (job.Class == WorkClass.Station || HomeScope.InStation(bot)));
            // Against whoever could take turns: a medic who never stands would leave everybody else equally far behind.
            double least = Roster.Bots.Where(c => Share(c) > 0f && !WorldState.IsCaregiver(c) && WorldState.IsAble(c)).Select(Weighted).DefaultIfEmpty(0.0).Min();
            return WatchRules.Cost(walk, Weighted(bot), least, last,
                StationAlarm.On && CombatRoles.FrontLine(bot, out _), up && lease.Bot == bot);
        }

        /// <summary>The holder's shift is up, and nobody he relieved still sits for him.</summary>
        private static bool ShiftUp(BoardLease lease, double now) => Gunnery.Relieved == null &&
            WatchRules.ShiftDue(now - lease.GrantedAt, Gunnery.Settings.Shift <= 0f ? 0f : Minds.Shift(lease.Bot, MindDial.WatchShift, Gunnery.Settings.Shift), Gunnery.QuietFor(now));

        /// <summary>The profile's share of the watch (watch="1"; 0: only when nobody else can).</summary>
        private static float Share(Character bot) => Config.GetProfile(bot)?.Watch ?? 1f;

        /// <summary>Seconds on watch this round.</summary>
        private static double Stood(Character bot) => Mine.stood.TryGetValue(bot, out double s) ? s : 0.0;

        private static double Weighted(Character bot) => Share(bot) is float share && share > 0f ? Stood(bot) / share : Stood(bot);

        /// <summary>Granted: he comes aboard if he isn't, and says so in port; at sea he tells the one he relieves.</summary>
        private static void Granted(BoardLease lease)
        {
            var (bot, old) = (lease.Bot, Mine.last);
            Mine.last = bot;
            Mine.left = default;
            if (old != null && old != bot) { Mine.changes++; }
            ComeAboard(bot);
            Journal.Note(Journal.Watch, $"{bot.Name} 值班（{HullChart.RoomName(lease.TetherHull)}，本回合 {Stood(bot) / 60.0:0} 分）", always: true);
            if (WorldState.Docked) { Speech.Say(bot, Talk.Report, Topic.Work, Lines.Get("home.watch", "我留在船上值班，有事叫我。"), "cwphomewatch", 300f, crew: true); }
            else if (old != null && old != bot && Gunnery.KeepsSeat(old)) { Speech.Say(bot, Talk.Chatter, Topic.Gunnery, $"換我值班，{old.DisplayName}去休息吧。", "cwpwatchshift", 120f); }
        }

        /// <summary>Ended: his walk aboard is off; a line, unless the board reset or handed it on (its own line).</summary>
        private static void Ended(BoardLease lease, LeaseEnd end, string why)
        {
            if (Mine.walk?.character == lease.Bot)
            {
                Mine.walk.Abandon = true;
                Manager(lease.Bot)?.Objectives.Remove(Mine.walk);
                Mine.walk = null;
            }
            if (end is not (LeaseEnd.Reset or LeaseEnd.Relieved)) { Journal.Note(Journal.Watch, $"{lease.Bot?.Name} 不再值班（{why}）"); }
        }

        /// <summary>
        /// The watch is off the boat: vanilla's walk to the watch's room. Made again when vanilla cleared his list (Ref R123), not when he couldn't
        /// get there: then the lease runs out and somebody else is asked.
        /// </summary>
        private static void ComeAboard(Character bot)
        {
            if (Manager(bot) is not AIObjectiveManager manager || Current?.TetherHull is not Hull room || WorldState.IsAboard(bot, Submarine.MainSub)) { return; }
            if (Mine.walk?.character == bot && (Mine.walk.Abandon || Executor.Alive(manager, Mine.walk))) { return; }
            Mine.walk = new AIObjectiveGoTo(room, bot, manager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 150f)
            {
                SpeakIfFails = false,
                DebugLogWhenFails = false,
                OverridePriority = WalkPriority,
            };
            // V1 grant: the watch's lease sends him aboard; only the walk, so nothing is bound to it
            manager.AddObjective(Mine.walk);
        }

        /// <summary>The watch's room: the main sub's reactor's, else its helm's, else the rest room by the dock (kept <see cref="PostEvery"/> s).</summary>
        internal static Hull Post(double now)
        {
            var sub = Submarine.MainSub;
            if (Mine.post != null && !Mine.post.Removed && Mine.post.Submarine == sub && now - Mine.postAt < PostEvery) { return Mine.post; }
            Mine.postAt = now;
            Hull RoomOf(ScanBucket bucket) => ItemScan.Of(bucket).FirstOrDefault(i => i.Submarine == sub && i.CurrentHull != null)?.CurrentHull;
            return Mine.post = RoomOf(ScanBucket.Reactor) ?? RoomOf(ScanBucket.Steering) ?? HomeLoop.DockRoom(now);
        }
    }
}
