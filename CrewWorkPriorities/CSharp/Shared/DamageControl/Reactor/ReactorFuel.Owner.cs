// 2.22.8 (K3, SPEC-2.22.8 §3.7 R1-R3, D-8.9, D-8.10, D-8.27; <BoardFixes reactorowner>, latched at round start): the reactor's
// single owner. The Fuel kind is the owner kind: one key per reactor (FuelKey), re-priced every second by its most urgent
// need and never re-keyed, one lease kept across the modes (ReactorRules.Mode with the OwnerHold dwell), one objective at a
// time: Cool/PowerUp/Auto vanilla's AIObjectiveOperateItem with option "powerup" and Override false (Ref R111, R110), Swap the
// 2.20.7 rod job run by the owner (AIObjectiveSwapRod stays its executor: cut item D-8.29), Leave no objective (Meltdown's
// AIObjectiveLeaveBlast takes everyone out), Idle no offer at all. The objectives are managed here, not by the actuator (one run
// per lease, no mode change). 2.27.0: an ordinary, exclusive piece of work; the warden who stood by a reactor is gone, the ship's
// watch (Duties/ShipWatch) is who usually takes it (OwnerCost).
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): the reactor owner's seat, its spec and the lease callbacks.</summary>
    internal static partial class ReactorFuel
    {
        /// <summary>No executor yet (a mode value outside the enum).</summary>
        private const ReactorMode NoExec = (ReactorMode)255;
        /// <summary>The writer's name in the I7 record (DeviceWrites) for the owner and its take-over clear.</summary>
        internal const string OwnerWriter = "反應爐主人";

        /// <summary>One reactor's owner: its mode, its lease and executor, its offer, and what was said.</summary>
        private sealed class Seat
        {
            /// <summary>The mode the owner is in.</summary>
            public ReactorMode Mode = ReactorMode.Idle;
            /// <summary>The last second the current mode was still wanted (the dwell's start, ReactorRules.Mode).</summary>
            public double Since;
            /// <summary>The owner lease (null: none held).</summary>
            public BoardLease Lease;
            /// <summary>The mode the lease's executor serves now (<see cref="NoExec"/>: none started).</summary>
            public ReactorMode Exec = NoExec;
            /// <summary>A switch of executor queued for the holder's safe point (<see cref="NoExec"/>: none).</summary>
            public ReactorMode Pending = NoExec;
            /// <summary>The Cool/PowerUp/Auto objective (null: none).</summary>
            public AIObjectiveReactorOwner Operate;
            /// <summary>The owner's offer stands this second.</summary>
            public bool Published;
            /// <summary>The 2.20.7 swap path asked for a rod swap at this time (errand 28's rule).</summary>
            public double SwapAsk = double.NegativeInfinity;
            /// <summary>The asked swap was in danger (the early swap: combat, boarders, a crisis, fire or water at the reactor).</summary>
            public bool SwapDanger;
            /// <summary>When the owner's last one-for-one swap finished (self-check 反應爐 (c)).</summary>
            public double SwapDoneAt = double.NegativeInfinity;
            /// <summary>The offer's label (made on a mode change only).</summary>
            public string Label;
            /// <summary>The mode <see cref="Label"/> was made for.</summary>
            public ReactorMode LabelMode = NoExec;
            /// <summary>The bot the "我來顧" line and the 唯一主人 line were last said for.</summary>
            public Character Said;
            /// <summary>A player's manual setting was kept (counted once per stretch).</summary>
            public bool PlayerKept;
            /// <summary>Why no offer stands (the last words logged), so it is said once.</summary>
            public string Idle;
            /// <summary>The Auto chore's end is queued for the holder's safe point.</summary>
            public bool Ending;
            /// <summary>"Driven by a circuit, left alone" was logged this round (review reactor-power-4).</summary>
            public bool SignalSaid;
        }

        /// <summary>&lt;BoardFixes reactorowner&gt; as read at round start (D-7.13: a change applies next round).</summary>
        private static ref bool? ownerSwitch => ref Mine.ownerSwitch;

        /// <summary>
        /// The single owner runs: &lt;BoardFixes reactorowner&gt; (latched), fuel management on and the Fuel kind on the board, on the
        /// server.
        /// </summary>
        internal static bool OwnerOn => Config.IsAuthority && Fixes && (ownerSwitch ??= CrewWorkPriorities.Fixes.BoardReactorOwner.On);

        /// <summary>The Fuel kind's spec: the reactor owner's.</summary>
        internal static KindSpec OwnerSpec() => new KindSpec(WorkKind.Fuel)
        {
            Solver = KindSolver.Board,
            ParkCap = true,
            NeedOf = OwnerNeed,
            Cost = OwnerCost,
            Band = OwnerBand,
            Present = OwnerPresent,
            OnGrant = OwnerGranted,
            OnPark = OwnerParked,
            OnEnd = OwnerEnded,
        };

        /// <summary>The Fuel lease's key on a reactor.</summary>
        private static WorkKey FuelKey(Item reactor) => new WorkKey(WorkKind.Fuel, reactor.ID, 0);

        /// <summary>The watched reactor a Fuel key is about.</summary>
        private static Watch WatchOfKey(in WorkKey key)
        {
            foreach (var watch in watches.Values) { if (watch.Item.ID == key.Target) { return watch; } }
            return null;
        }

        /// <summary>Who may be asked: aboard or at home, both hands, not unfit or escaping (a player order refuses it).</summary>
        private static FreeNeed OwnerNeed(WorkOffer offer) => new FreeNeed(WorkKind.Fuel, offer.Class, float.NaN, Leases.HullOf(offer.SiteHull),
            FreeFlags.Aboard | FreeFlags.BothHands, FreeClaims.Unfit | FreeClaims.Escape);

        /// <summary>The reactor's own checks: ours, hands not locked, the reactor usable by it and its room not unsafe for it.</summary>
        private static bool MayTend(Watch watch, Character c)
        {
            if (c == null || !Config.IsManagedBot(c) || c.LockHands || c.AIController is not HumanAIController ai) { return false; }
            var item = watch.Item;
            if (!item.IsInteractable(c) || !watch.Container.HasRequiredItems(c, addMessage: false)) { return false; }
            return item.CurrentHull == null || !ai.UnsafeHulls.Contains(item.CurrentHull);
        }

        /// <summary>The seat of a lease's reactor while the owner runs (null: off, or not a reactor we watch).</summary>
        private static Seat SeatOf(BoardLease lease) => lease != null && OwnerOn && WatchOfKey(lease.Key) is Watch w ? w.Seat : null;

        /// <summary>What a rod change or a chore at the reactor costs whoever has something better to do there and then, in seconds.</summary>
        private const float OutOfTheWay = 60f;

        /// <summary>
        /// A bot's cost: the walk to the reactor, 10 s less for an engineer; for the controls also up to 10 s less for skill
        /// (PickHand's skill first, APPROX); +infinity when it can't use them or is leaving a blast. A spare (leaving a fire, a
        /// surgeon at work) bids only while no other bot could take them (recheck 3 r3b-1: a reactor without a hand melts down).
        /// 2.27.0: a rod change and the way back to automatic are the ship's watch's in calm; with a hostile known, whoever sits at a
        /// gun is the last to go, and nobody leaves a battle post for them. Only while somebody better placed could go: the clock runs,
        /// and seconds put on top of the only hand's walk would make him seem too late to be sent at all. Whoever has it keeps it.
        /// </summary>
        private static float OwnerCost(Character bot, WorkOffer offer)
        {
            var watch = WatchOfKey(offer.Key);
            if (watch == null || !OwnerOn || Meltdown.Evacuating(bot)) { return float.PositiveInfinity; }
            var mode = watch.Seat.Mode;
            float cost = mode == ReactorMode.Swap ? TendCost(watch, bot) : ControlCost(watch, bot);
            if (float.IsInfinity(cost)) { return cost; }
            if (SpareHand(bot)) { return RegularHandAboard(watch) ? float.PositiveInfinity : cost; }
            if (mode is not (ReactorMode.Swap or ReactorMode.Auto)) { return cost; }
            if (Leases.Holder(offer.Key)?.Bot == bot) { return cost; }
            var need = OwnerNeed(offer);
            if (!Gunnery.AlarmOn) { return ShipWatch.Watcher is Character first && first != bot && Could(watch, first, need) ? cost + OutOfTheWay : cost; }
            if (!Gunnery.IsGunner(bot) || !Roster.Bots.Any(c => !Gunnery.IsGunner(c) && Could(watch, c, need))) { return cost; }
            return Gunnery.HoldsPostAny(bot) ? float.PositiveInfinity : cost + OutOfTheWay;
        }

        /// <summary>The walk to the reactor to change a rod (+infinity: it can't use the reactor or get there).</summary>
        private static float TendCost(Watch watch, Character bot)
        {
            float walk = watch.Item.CurrentHull is Hull hull && MayTend(watch, bot) ? HullChart.Seconds(bot, hull) : float.PositiveInfinity;
            return float.IsNaN(walk) ? float.PositiveInfinity : Math.Max(0f, walk - (Speech.IsJob(bot, "engineer") ? 10f : 0f));
        }

        /// <summary>This bot could change the rod now: free by the roster, on nothing as urgent, able to get there.</summary>
        private static bool Could(Watch watch, Character c, in FreeNeed need) =>
            Leases.Of(c)?.Class is not (WorkClass.Life or WorkClass.Ship) && !SpareHand(c) && !float.IsInfinity(TendCost(watch, c)) && Roster.WhyNot(c, need) == null;

        /// <summary>A bot that takes the controls only when nobody else can (2.22.7 PickHand's spare): leaving a fire, a surgeon at work.</summary>
        private static bool SpareHand(Character bot) =>
            (FireSafety.On && FireSafety.Escaping(bot)) || Surgery.Operates(bot);

        /// <summary>When each reactor's "a regular hand is aboard" was last asked, and its answer (once a second).</summary>
        private static System.Collections.Generic.Dictionary<Item, (double At, bool Any)> regularHands => Mine.regularHands;

        /// <summary>
        /// Another bot could take <paramref name="watch"/>'s controls: an available managed bot, not a spare, not leaving a blast,
        /// with a finite <see cref="ControlCost"/> (APPROX: the roster's free test is not asked). Kept a second.
        /// </summary>
        private static bool RegularHandAboard(Watch watch)
        {
            double now = GameClock.Now;
            if (regularHands.TryGetValue(watch.Item, out var known) && now - known.At < 1.0) { return known.Any; }
            if (regularHands.Count > 16) { regularHands.Clear(); }
            bool any = false;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || !c.IsBot || !WorldState.IsAvailable(c) || !Config.IsManagedBot(c)) { continue; }
                if (SpareHand(c) || Meltdown.Evacuating(c) || float.IsInfinity(ControlCost(watch, c))) { continue; }
                any = true;
                break;
            }
            regularHands[watch.Item] = (now, any);
            return any;
        }

        /// <summary>The controls' cost for <paramref name="bot"/> (+infinity: it can't use them or get there).</summary>
        private static float ControlCost(Watch watch, Character bot)
        {
            var hull = watch.Item.CurrentHull;
            // 2.22.8 review (reactor-power-1): a room unsafe only for its fire doesn't rule a bot out when the hand rule lets it run
            // the controls there (2.22.7's PickHand exception), else an overheating reactor that set its room on fire had no owner.
            if (hull == null || !(MayTend(watch, bot) || MayRunInFire(watch, bot))) { return float.PositiveInfinity; }
            float walk = HullChart.Seconds(bot, hull);
            if (float.IsInfinity(walk) || float.IsNaN(walk)) { return float.PositiveInfinity; }
            float skill = Math.Min(watch.Reactor.DegreeOfSuccess(bot), 1f);
            // 2.22.8 review (reactor-power-2): 2.22.7 PickHand's rule: vanilla bots below this skill never load a rod, so an empty
            // reactor isn't given to one to power up or cool.
            if (watch.Reactor.AvailableFuel <= 0f && skill <= DamageControl.RefuelSkill) { return float.PositiveInfinity; }
            float cost = walk - 10f * skill - (Speech.IsJob(bot, "engineer") ? 10f : 0f);
            return Math.Max(0f, cost);
        }

        /// <summary>MayTend's checks except the unsafe room, with the room unsafe only for its fire and FireSafety's hand rule allowing it.</summary>
        private static bool MayRunInFire(Watch watch, Character bot)
        {
            if (bot == null || !Config.IsManagedBot(bot) || bot.LockHands || bot.AIController is not HumanAIController) { return false; }
            if (!watch.Item.IsInteractable(bot) || !watch.Container.HasRequiredItems(bot, addMessage: false)) { return false; }
            return FireSafety.OwnerMayRunInFire(bot, watch.Reactor);
        }

        /// <summary>
        /// The band of the lease's objective: the owner's operate objective by mode (Cool through
        /// FireSafety.OverheatPriority at <see cref="Bands.ReactorCool"/>, PowerUp <see cref="Bands.ReactorPowerUp"/>, Auto the
        /// Cool band, as the Bands note says), and FireSafety.RunsReactor for a hand given the controls (PriorityRules' rule for
        /// the hand); anything else (the rod job's trip) keeps its value. A badly hurt bot's deferral stands.
        /// </summary>
        private static float OwnerBand(BoardLease lease, AIObjective objective, float ruled)
        {
            var seat = SeatOf(lease);
            if (seat == null || objective != seat.Operate || Casualty.Defers(lease.Bot, objective)) { return ruled; }
            var reactor = seat.Operate.Component as Reactor;
            if (reactor == null) { return ruled; }
            float band = seat.Exec == ReactorMode.Cool ? FireSafety.OverheatPriority(lease.Bot, reactor, Bands.ReactorCool)
                : seat.Exec == ReactorMode.PowerUp ? Bands.ReactorPowerUp : Bands.ReactorCool;
            if (band > 0f) { FireSafety.RunsReactor(lease.Bot, reactor); }
            return band;
        }

        /// <summary>Presence: the operate objective alive; a swap the 2.20.7 path still wants or the owner runs.</summary>
        private static bool OwnerPresent(BoardLease lease)
        {
            var watch = WatchOfKey(lease.Key);
            var seat = watch == null || !OwnerOn ? null : watch.Seat;
            if (seat == null || seat.Lease != lease) { return false; }
            switch (seat.Exec)
            {
                case ReactorMode.Cool:
                case ReactorMode.PowerUp:
                case ReactorMode.Auto:
                    return Executor.Alive(ManagerOf(lease.Bot), seat.Operate);
                case ReactorMode.Swap:
                    return (jobs.TryGetValue(watch.Item, out var job) && job.Bot == lease.Bot) || GameClock.Now - seat.SwapAsk < SwapAskHold;
                default:
                    // Between two executors (the switch waits for the holder's safe point): present.
                    return seat.Pending != NoExec || seat.Exec == NoExec;
            }
        }

        /// <summary>Granted: the seat takes the lease and its mode's executor starts.</summary>
        private static void OwnerGranted(BoardLease lease)
        {
            var watch = WatchOfKey(lease.Key);
            var seat = watch == null || !OwnerOn ? null : watch.Seat;
            if (seat == null)
            {
                Leases.Release(lease, LeaseEnd.Released, "反應爐不用人了");
                return;
            }
            // A Ship grant can run before the former holder's next safe point. The old lease retains its own objective.
            if (seat.Lease?.Bot != lease.Bot) { seat.Operate = null; }
            seat.Lease = lease;
            seat.Exec = seat.Pending = NoExec;
            ownerGrants++;
            SayOwner(watch, seat, lease.Bot);
            Begin(watch, seat, lease, seat.Mode);
        }

        /// <summary>
        /// Starts <paramref name="mode"/>'s executor on the held lease (at the holder's safe point): Cool, PowerUp and Auto the
        /// operate objective; Swap waits for the 2.20.7 swap path, which runs it with this bot; Leave and Idle let the lease go
        /// (nobody goes to a reactor about to blow; nothing is left to do).
        /// </summary>
        private static void Begin(Watch watch, Seat seat, BoardLease lease, ReactorMode mode)
        {
            if (lease == null || !lease.Live || lease.Bot == null) { return; }
            seat.Exec = mode;
            seat.Pending = NoExec;
            seat.Ending = false;
            modeStarts[(int)mode]++;
            switch (mode)
            {
                case ReactorMode.Cool:
                case ReactorMode.PowerUp:
                case ReactorMode.Auto:
                    StartOperate(watch, seat, lease, mode);
                    break;
                case ReactorMode.Swap:
                    // The 2.20.7 swap path starts the rod job with this bot at its next check (TakeSwap).
                    break;
                default:
                    Leases.Release(lease, LeaseEnd.Released, mode == ReactorMode.Leave ? "熔毀撤離：主人也離開" : "沒有要做的了");
                    return;
            }
            OwnerLine(watch, seat, lease.Bot, mode);
        }

        /// <summary>
        /// The operate objective (AIObjectiveReactorOwner: vanilla's operate, option "powerup", Override false, Ref R111: the
        /// default true overrides a player's settings, D-8.10), its priority the mode's band (OverridePriority skips the
        /// autonomous 0 of a running reactor, Ref R111; vanilla's other zeros stay), bound to the lease.
        /// </summary>
        private static void StartOperate(Watch watch, Seat seat, BoardLease lease, ReactorMode mode)
        {
            var bot = lease.Bot;
            var manager = ManagerOf(bot);
            if (manager == null) { return; }
            if (seat.Operate != null && Executor.Alive(manager, seat.Operate))
            {
                Executor.Bind(lease, seat.Operate);
                return;
            }
            var op = new AIObjectiveReactorOwner(watch.Reactor, bot, manager, mode == ReactorMode.PowerUp ? Bands.ReactorPowerUp : Bands.ReactorCool);
            seat.Operate = op;
            // V1 grant: the reactor owner's lease starts it and binds it (Executor.Bind below)
            manager.AddObjective(op);
            Executor.Bind(lease, op);
            WorkBoard.Rerank(bot);
        }

        /// <summary>The operate objective out of the bot's list (at its safe point) and the reactor let go: vanilla then turns automatic control back on (Ref R110, V9).</summary>
        private static void StopOperate(Seat seat, Character bot)
        {
            var op = seat.Operate;
            seat.Operate = null;
            if (op == null) { return; }
            op.Abandon = true;
            ManagerOf(bot)?.Objectives.Remove(op);
            if (bot != null && op.Component?.Item is Item item && bot.SelectedItem == item) { bot.SelectedItem = null; }
        }

        /// <summary>Parked: the rod he waits with goes in before he leaves; a yield of the controls to more urgent work is counted and said.</summary>
        private static void OwnerParked(BoardLease lease, string why)
        {
            var watch = WatchOfKey(lease.Key);
            if (watch == null || !OwnerOn || watch.Seat.Lease != lease || !lease.Live || lease.State != LeaseState.Parked) { return; }
            SwapBeforeLeaving(watch, lease);
            // 2.22.8 review (reactor-power-7): a yield only when the owner ran the controls.
            if (lease.Cause == Leases.ParkCause.Preempted && RanControls(watch.Seat)) { Yielded(watch, lease.Bot, why); }
        }

        /// <summary>
        /// The bot with the swap is called away (an order, his own escape, more urgent work, another hand): standing at the reactor with
        /// the next rod he puts it in now. True: done, or there was nothing of his to do (the job ends at the next check).
        /// </summary>
        private static bool SwapBeforeLeaving(Watch watch, BoardLease lease)
        {
            if (!jobs.TryGetValue(watch.Item, out var job) || !job.Owned || job.Bot != lease.Bot ||
                job.Objective != lease.Objective || job.Objective.Done) { return true; }
            if (!job.Objective.SwapNow()) { return false; }
            Speech.Say(lease.Bot, Talk.Report, Topic.Damage, Lines.Get("fuel.early", "要走了，燃料棒我先提早換掉，剩的放回去。"), $"cwpfuelearly{watch.Item.ID}", 30f, fresh: true);
            return true;
        }

        /// <summary>
        /// Ended: a swap he had begun is made on the spot, or his rod is left lying for the next one, who starts at once; the owner's
        /// objective removed, the seat freed; outranked counts as a yield.
        /// </summary>
        private static void OwnerEnded(BoardLease lease, LeaseEnd end, string why)
        {
            var watch = WatchOfKey(lease.Key);
            if (watch?.Seat.Lease != lease)
            {
                RetireControls(lease, watch?.Seat.Operate);
                if (watch == null) { return; }
            }
            if (!SwapBeforeLeaving(watch, lease)) { DropOwnedJob(watch, why, leaveSpare: true); }
            var seat = watch.Seat;
            if (seat.Lease != lease) { return; }
            bool ran = RanControls(seat);
            StopOperate(seat, lease.Bot);
            seat.Lease = null;
            seat.Exec = seat.Pending = NoExec;
            if (lease.EndCause == EndCause.Outranked && ran) { Yielded(watch, lease.Bot, why); }
        }

        /// <summary>At the old holder's safe point, retire only its detached objective. Keep new orders and selections intact.</summary>
        internal static void RetireControls(BoardLease ended, AIObjectiveReactorOwner current)
        {
            if (ended == null || ended.Live || ended.Kind != WorkKind.Fuel || ended.Objective is not AIObjectiveReactorOwner old ||
                old == current || old.character != ended.Bot || old.Component?.Item?.ID != ended.Key.Target ||
                Executor.LeasesOf(old).Count != 0) { return; }
            old.Abandon = true;
            ManagerOf(ended.Bot)?.Objectives.Remove(old);
        }

        /// <summary>The owner's executor is an operate mode (Cool, PowerUp, Auto): it had the controls, so leaving is a yield.</summary>
        private static bool RanControls(Seat seat) => seat != null && seat.Exec is ReactorMode.Cool or ReactorMode.PowerUp or ReactorMode.Auto;

        /// <summary>The rod errand's 2.22.8 board path is on: the owner carries the swap on its lease.</summary>
        private static bool RodOnBoard() => OwnerOn;
    }
}
