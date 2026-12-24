// 2.27.0 (package W; the owner, 12-24: 「但船上留守會有其他用處？兼具維護跟沒啥事就去守衛站砲塔？」). One role instead of three: the
// reactor warden, the dock watch (SubWatch) and the gun watch's own roster are gone. Here the role and its second; who takes it
// is ShipWatch.Spec.cs, the numbers Domain/Watch/WatchRules.cs, his seat Combat/Turrets/Gunnery.Seat.cs.
using Barotrauma;
using System;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 值班, the ship's watch: one hand stays with the boat, docked, leaving and at sea alike, by one lease (Keep, a tether that means
    /// "aboard"). He is given no work here. The rod, a leak, a fire, the round of the boat and the overhaul are offers he bids for
    /// like everybody, and aboard he is the nearest; with nothing to do he sits at a turret, else he waits by the reactor.
    /// </summary>
    internal static partial class ShipWatch
    {
        /// <summary>The module: its own second (&lt;Gunnery watch&gt; switches it, the Keep kind of the board carries it).</summary>
        internal static Module Register() => new Module("值班") { Tick = (manager, bot) => Tick() };

        private const double StepEvery = 1.0;
        /// <summary>A new watch at sea waits this long (s) for a round of the boat that is due before he sits down.</summary>
        private const double RoundWait = 30.0;

        /// <summary>The Keep key on the main sub (empty without one).</summary>
        private static WorkKey Key => Submarine.MainSub is Submarine sub ? new WorkKey(WorkKind.Keep, sub.ID, 0) : default;

        /// <summary>The live lease (null: nobody holds it).</summary>
        private static BoardLease Current => Leases.Holder(Key);

        /// <summary>The bot on watch now (null: nobody, or an order or a reflex has him).</summary>
        public static Character Watcher => Current is BoardLease lease && lease.State != LeaseState.Parked ? lease.Bot : null;

        /// <summary>The bot is the ship's watch.</summary>
        public static bool IsWatch(Character bot) => bot != null && bot == Watcher;

        /// <summary>A watch is wanted, as of the last step, and the bots there were for it.</summary>
        internal static bool Wanted { get => Mine.Wanted; private set => Mine.Wanted = value; }
        /// <summary>See <see cref="Wanted"/>.</summary>
        internal static int Fit { get => Mine.Fit; private set => Mine.Fit = value; }
        /// <summary>Since when a wanted watch has had nobody aboard (NaN: he is there, or not wanted).</summary>
        internal static double MissingSince { get => Mine.MissingSince; private set => Mine.MissingSince = value; }

        /// <summary>
        /// Who should be at the watch's turret now (null: nobody): the watch, once he is aboard. At sea a new one walks a round of the
        /// boat that is due first, unless a hostile is known.
        /// </summary>
        internal static Character ToSeat
        {
            get
            {
                if (Current is not BoardLease lease || lease.State == LeaseState.Parked || !WorldState.IsAboard(lease.Bot, Submarine.MainSub)) { return null; }
                bool roundFirst = !WorldState.Docked && !Gunnery.AlarmOn && !Gunnery.KeepsSeat(lease.Bot) && Upkeep.RoundAhead(lease.Bot, GameClock.Now - lease.GrantedAt < RoundWait);
                return roundFirst ? null : lease.Bot;
            }
        }

        private static void Tick()
        {
            double now = GameClock.Now;
            if (!Config.Enabled || !Config.IsAuthority || !Cadence.Due(ref Mine.nextStep, now, StepEvery)) { return; }
            try { Step(now); }
            catch (Exception e) { ModLog.Error("ShipWatch.Step", e); }
        }

        /// <summary>The second: the offer while a watch is wanted, a lease that must pass on let go, the walk aboard, the counts.</summary>
        private static void Step(double now)
        {
            double dt = Math.Clamp(now - Mine.lastStep, 0.0, 5.0);
            Mine.lastStep = now;
            var key = Key;
            if (key.IsEmpty) { return; }
            Fit = Roster.Bots.Count(c => WorldState.IsAble(c) && !Roster.Unfit(c) && (HomeScope.IsAtHome(c) || WorldState.IsAboard(c, Submarine.MainSub)));
            string why = !Gunnery.WatchOn ? "值班關閉" : ShipMode.Mode == ShipModeState.Abandon ? "要棄船了" : Fit < (WorldState.Docked ? 2 : 1) ? "能做事的人不夠" : null;
            Wanted = why == null;
            var lease = Current;
            if (why != null)
            {
                MissingSince = double.NaN;
                if (lease != null) { Leases.Release(lease, LeaseEnd.Released, why); }
                WorkFeed.Resolve(key, WorkOutcome.Gone, why);
                return;
            }
            if (lease != null && lease.State == LeaseState.Parked && lease.Cause == Leases.ParkCause.Ordered) { Leases.Release(lease, LeaseEnd.Ordered, "玩家命令，換人值班"); }
            else if (lease != null && WorldState.IsCaregiver(lease.Bot) && Gunnery.SeriousPatient()) { Leases.Release(lease, LeaseEnd.Released, "有傷患，先去照顧"); }
            if (Post(now) is Hull site) { WorkFeed.Publish(new WorkOffer(key, "值班", "值班", OfferValue, siteHull: site.ID, cls: WorkClass.Station, continuity: Continuity.Continuous)); }
            var bot = Watcher;
            if (bot != null && WorldState.IsAboard(bot, Submarine.MainSub)) { MissingSince = double.NaN; }
            else if (double.IsNaN(MissingSince)) { MissingSince = now; }
            if (bot == null) { return; }
            ComeAboard(bot);
            Count(bot, now, dt);
        }

        /// <summary>His time by what he does, for the round's line and the next pick, and a line when he is back at his seat from other work.</summary>
        private static void Count(Character bot, double now, double dt)
        {
            Mine.stood[bot] = Stood(bot) + dt;
            Mine.total += dt;
            var current = (bot.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
            bool seated = Leases.AtTurret(bot);
            if (seated) { Mine.seated += dt; }
            else if (current is AIObjectiveUpkeepRound) { Mine.onRound += dt; }
            else if (current == null || Roster.IdleLike(current)) { Mine.idle += dt; }
            else { Mine.working += dt; }
            if (Leases.Of(bot) is BoardLease job && job.Kind != WorkKind.Gun) { if (Mine.left.Label == null) { Mine.left = (job.Label, now); } }
            else if (seated && Mine.left.Label != null)
            {
                Journal.Note(Journal.Watch, $"{bot.Name} 去「{Mine.left.Label}」→ 回來，離開 {now - Mine.left.At:0} 秒");
                Mine.left = default;
            }
        }

        /// <summary>
        /// Why the watch isn't called off for work with this need, in words (null: he may go; Roster.KeptAtPost, App/RosterClaims asks
        /// before Gunnery's own answer for a battle post). His own needs, his lease, his gun, the work he already has and the rest of a
        /// round he began are never held against him; the one he relieved stays the same way until he sits.
        /// </summary>
        internal static string Stays(Character bot, in FreeNeed need)
        {
            bool relieved = bot == Gunnery.Relieved;
            if (!relieved && !IsWatch(bot)) { return null; }
            if (need.Kind is WorkKind.Keep or WorkKind.Gun || (need.Kind != WorkKind.Errand && WorkKinds.HoldOf(need.Kind) == LeaseHold.Pinned) ||
                (Leases.Of(bot) is BoardLease own && own.Kind == need.Kind && own.Class == need.Class)) { return null; }
            // At a dock his seat is only where he waits, unless battle stations made it a post.
            var place = !Gunnery.KeepsSeat(bot) || (WorldState.Docked && !Gunnery.HoldsPostAny(bot)) ? WatchPlace.Free : Gunnery.AlarmOn ? WatchPlace.Contact : WatchPlace.Calm;
            switch (WatchRules.Leaves(place, need.Class))
            {
                case WatchLeave.Goes: return null;
                // LifeFloor: the board asks again because nobody else bid.
                case WatchLeave.IfNobodyElse:
                    if ((need.Flags & FreeFlags.LifeFloor) != 0 || (need.Class == WorkClass.Upkeep && Upkeep.RoundHolds(bot)) || (!relieved && !AnotherCould(bot, need))) { return null; }
                    break;
            }
            return "在值班";
        }

        /// <summary>
        /// Somebody else could take it: free by the roster, and for the ship's own work or a station not already on something as urgent
        /// (a second leak is his when the only other welder has the first). A chore waits until one of them is done.
        /// </summary>
        private static bool AnotherCould(Character watch, in FreeNeed need)
        {
            foreach (var c in Roster.Bots)
            {
                if (c != watch && Leases.TetherOf(c) == null && !(need.Class <= WorkClass.Station && Leases.Of(c) is BoardLease busy && busy.Class <= need.Class) && Roster.WhyNot(c, need) == null) { return true; }
            }
            return false;
        }

        /// <summary>Who has the watch and what he does, for "!狀態" and cwp_home ("": none is wanted).</summary>
        internal static string Status()
        {
            if (!Wanted) { return ""; }
            if (Watcher is not Character bot) { return Lines.Get("watch.none", "值班：現在沒有人。"); }
            string doing = ReactorFuel.IsRefueling(bot) ? Lines.Get("watch.rod", "在換燃料棒") : Upkeep.RoundHolds(bot) ? Lines.Get("watch.round", "巡船中")
                : Leases.AtTurret(bot) && Gunnery.SeatName is string gun ? Lines.Get("watch.seat", "坐[gun]", ("gun", gun)) : Lines.Get("watch.aboard", "在船上");
            return Lines.Get("watch.now", "值班：[who]，[doing]", ("who", bot.DisplayName), ("doing", doing));
        }

        /// <summary>For cwp_status: who stood how long this round, the longest first.</summary>
        internal static string Turns()
        {
            var members = Mine.stood.Where(p => !p.Key.Removed && !p.Key.IsDead).OrderByDescending(p => p.Value).Select(p => $"{p.Key.Name} {p.Value / 60.0:0}").ToList();
            return $"｜輪值（{(Gunnery.Settings.Shift <= 0f ? "不輪班" : $"每班 {Gunnery.Settings.Shift / 60f:0.#} 分")}）：{(members.Count == 0 ? "還沒有人" : string.Join("、", members) + " 分")}";
        }

        /// <summary>The round line: "值班：40 分（坐砲塔 31、巡船 4、做事 4、閒著 1），換人 4 次"; "" when nobody stood.</summary>
        internal static string RoundLine() => Mine.total < 1.0 ? "" :
            $"值班：{Mine.total / 60.0:0} 分（坐砲塔 {Mine.seated / 60.0:0}、巡船 {Mine.onRound / 60.0:0}、做事 {Mine.working / 60.0:0}、閒著 {Mine.idle / 60.0:0}），換人 {Mine.changes} 次";

        /// <summary>The ASCII fields of the [CWP RESULT] line, in minutes (" watch_min=… watch_gun=… watch_round=… watch_work=… watch_idle=… watch_swaps=…").</summary>
        internal static string ResultFields() => string.Format(CultureInfo.InvariantCulture, " watch_min={0:0.#} watch_gun={1:0.#} watch_round={2:0.#} watch_work={3:0.#} watch_idle={4:0.#} watch_swaps={5}",
            Mine.total / 60.0, Mine.seated / 60.0, Mine.onRound / 60.0, Mine.working / 60.0, Mine.idle / 60.0, Mine.changes);
    }
}
