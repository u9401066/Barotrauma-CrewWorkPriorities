// 2.22.8 (K3, SPEC-2.22.8 §3.7): the reactor owner's second. Per watched reactor: the reading (the damage-control need, the
// meltdown model, PowerFeed's starved causes, the 2.20.7 swap path's ask), the mode by ReactorRules (OwnerHold dwell), the one
// offer on the reactor's Fuel key (class by the most urgent need: Ship for overheating, no power, a source down, an overload
// or a rod swap; Station or Ship by the safe clock for the warden, as 2.21.0; Upkeep for the auto chore), and the executor
// switched at the holder's safe point when the mode changed under a held lease. Hot path (ReactorOwner.Publish): no LINQ,
// no allocation but a label on a mode change and the switch's closure.
using Barotrauma;
using Barotrauma.Items.Components;
using System;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): the owner's per-second step.</summary>
    internal static partial class ReactorFuel
    {
        /// <summary>A swap the 2.20.7 path asked for stays wanted this long without being asked again (it asks once a second).</summary>
        private const double SwapAskHold = 3.0;
        /// <summary>The warden's assessment counts this long (it runs once a second in Check).</summary>
        private const double AssessFresh = 2.5;

        /// <summary>Once a second (ReactorOwner.Publish): every watched reactor's owner step; off, any owner offer is withdrawn.</summary>
        internal static void PublishOwners(double now)
        {
            bool on = OwnerOn;
            foreach (var watch in watches.Values)
            {
                if (on) { OwnerStep(watch, now); }
                else if (watch.Seat.Published) { Withdraw(watch, "反應爐主人關閉"); }
            }
        }

        /// <summary>One reactor's second: its reading and mode, the offer or its withdrawal, the executor and the I7 record.</summary>
        private static void OwnerStep(Watch watch, double now)
        {
            var seat = watch.Seat;
            var item = watch.Item;
            var reactor = watch.Reactor;
            if (item.Removed || item.Condition <= 0f || !WorldState.IsCrewSub(item.Submarine))
            {
                Withdraw(watch, item.Condition <= 0f ? "反應爐壞了（修理是損管的工作）" : "反應爐不在船上了");
                return;
            }
            var r = Reading(watch, now);
            if (r.BySignals && !r.AutoTemp && !r.LastUserWasPlayer && !seat.SignalSaid)
            {
                seat.SignalSaid = true;
                CrewWorkPriorities.Log.Detail(LogArea.Damage, $"[CWP 反應爐] {Label(item)} 由船上電路訊號控制（手動）→ 主人不改自動、不去碰", Microsoft.Xna.Framework.Color.Gray);
            }
            var wanted = ReactorRules.Wanted(r);
            if (wanted == seat.Mode) { seat.Since = now; }
            var mode = ReactorRules.Mode(r, new OwnerState(seat.Mode, seat.Since, now));
            if (mode != seat.Mode)
            {
                seat.Mode = mode;
                seat.Since = now;
                seat.PlayerKept = false;
            }
            NotePlayerKept(seat, reactor);
            string idle = IdleWhy(watch, seat, mode, now);
            if (idle != null)
            {
                Withdraw(watch, idle);
                return;
            }
            WorkFeed.Publish(OwnerOffer(watch, seat, mode));
            seat.Published = true;
            seat.Idle = null;
            watch.View.Published = mode == ReactorMode.Ward;
            var lease = seat.Lease;
            if (lease == null || !lease.Live || Leases.Holder(lease.Key) != lease)
            {
                // Recheck 3 (r3b-1): an operate or swap offer nobody holds (the round line's 有工作沒主人).
                if (mode != ReactorMode.Ward) { unheldSeconds++; }
                return;
            }
            if (seat.Exec != mode && seat.Pending != mode && lease.State != LeaseState.Parked) { QueueSwitch(watch, seat, lease, mode); }
            OperateSecond(watch, seat, lease, now);
        }

        /// <summary>
        /// The reactor as the rules see it: overheating and no power from damage control (known overheating only), a source
        /// down or an overload from PowerFeed's starved causes, the swap the 2.20.7 path asked for (in danger: the early swap),
        /// the meltdown's seconds only when Meltdown found it past saving, the headroom (max output − load, A-8.8).
        /// </summary>
        private static ReactorReading Reading(Watch watch, double now)
        {
            var seat = watch.Seat;
            var item = watch.Item;
            var reactor = watch.Reactor;
            var need = DamageControl.Need(item);
            bool sourceDown = DamageControl.SourceDownAt(item) && !reactor.LastUserWasPlayer && (reactor.AvailableFuel > 0f || DamageControl.FuelAboard);
            bool swap = now - seat.SwapAsk < SwapAskHold || (jobs.TryGetValue(item, out var job) && job.Owned);
            float meltdown = Meltdown.Doomed(item) ? Math.Max(0f, Meltdown.SecondsLeft(item)) : float.PositiveInfinity;
            return new ReactorReading(reactor.Temperature, reactor.FissionRate, reactor.TargetFissionRate, reactor.AutoTemp, reactor.LastUserWasPlayer,
                reactor.AvailableFuel, swap && !seat.SwapDanger ? 1 : 0, need == DamageControl.ReactorNeed.Overheat,
                need == DamageControl.ReactorNeed.NoPower || sourceDown, DamageControl.OverloadAt(item), swap && seat.SwapDanger, meltdown,
                reactor.MaxPowerOutput - reactor.Load, reactor.PowerOn, reactor.CurrentlyControlledBySignals);
        }

        /// <summary>
        /// Why no owner offer stands now (null: one does): a player at the controls (the player's settings win), the meltdown
        /// blast coming (Leave: nobody goes), or Ward without the warden's own need (its assessment fresh, no rod job running).
        /// </summary>
        private static string IdleWhy(Watch watch, Seat seat, ReactorMode mode, double now)
        {
            if (mode == ReactorMode.Leave) { return "熔毀撤離：沒人去反應爐"; }
            if (mode != ReactorMode.Ward && mode != ReactorMode.Swap && PlayerHere(watch.Item)) { return "玩家在控制台"; }
            // 2.22.8 review (reactor-power-6): an order to operate it wins; the owner does not sit idle holding the lease.
            if (mode != ReactorMode.Ward && mode != ReactorMode.Swap && OrderedOnto(watch.Reactor)) { return "有人奉命操作反應爐（命令優先）"; }
            if (mode != ReactorMode.Ward) { return null; }
            var v = watch.View;
            if (!v.Needs || now - seat.AssessedAt > AssessFresh || jobs.ContainsKey(watch.Item)) { return "沒有要做的"; }
            return null;
        }

        /// <summary>A bot has a current order operating <paramref name="reactor"/> (no LINQ).</summary>
        private static bool OrderedOnto(Reactor reactor)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.IsDead || !c.IsBot || c.AIController is not HumanAIController ai) { continue; }
                foreach (var order in ai.ObjectiveManager.CurrentOrders)
                {
                    if (order.Objective is AIObjectiveOperateItem op && op.Component == reactor) { return true; }
                }
            }
            return false;
        }

        /// <summary>
        /// The owner's offer on the reactor's Fuel key: Ward the warden's own (Station, Ship inside the recall window); Cool and
        /// PowerUp Ship with the meltdown's or the power clock and the device lives (Weights.DeviceLivesMeltdown / Power × aboard,
        /// §4.2); Swap Ship with the safe seconds as errand 28 had them; Auto Upkeep (Rest-layer points), Ship while an overload is live (PowerFeedLives × aboard).
        /// </summary>
        private static WorkOffer OwnerOffer(Watch watch, Seat seat, ReactorMode mode)
        {
            if (mode == ReactorMode.Ward) { return OfferFor(watch); }
            var item = watch.Item;
            var w = Weights.Default;
            int aboard = Math.Max(1, HazardMap.Aboard());
            if (seat.LabelMode != mode || seat.Label == null)
            {
                seat.Label = $"反應爐主人：{ModeWord(mode)}（{item.Name}）";
                seat.LabelMode = mode;
            }
            bool overload = mode == ReactorMode.Auto && DamageControl.OverloadAt(item);
            var cls = mode == ReactorMode.Auto && !overload ? WorkClass.Upkeep : WorkClass.Ship;
            float lives = mode switch
            {
                ReactorMode.Cool => w.DeviceLivesMeltdown * aboard,
                ReactorMode.Auto => overload ? w.PowerFeedLives * aboard : 0f,
                _ => w.DeviceLivesPower * aboard,
            };
            float clock = mode switch
            {
                ReactorMode.Cool => DamageControl.MeltdownSeconds(watch.Reactor),
                ReactorMode.PowerUp => DamageControl.PowerClock,
                ReactorMode.Swap => float.IsInfinity(watch.View.Safe) || float.IsNaN(watch.View.Safe) ? Settings.Lead : Math.Max(0f, watch.View.Safe),
                _ => float.PositiveInfinity,
            };
            var stake = cls == WorkClass.Upkeep ? new Stake(Layer.Rest, 0f, 0f, w.DefaultWork, points: Config.MinPriority) : new Stake(Layer.Ship, lives, w.LifeQ, w.DefaultWork);
            return new WorkOffer(FuelKey(item), seat.Label, "燃料管理", LeaseRules.ClassValue(cls), clock, item.CurrentHull?.ID ?? 0, cls, WorkNeeds.BothHands,
                Continuity.Continuous, ttl: 3f, stake: stake);
        }

        /// <summary>No offer: withdrawn (a held lease ends through the feed, its OnEnd frees the seat), said once.</summary>
        private static void Withdraw(Watch watch, string why)
        {
            var seat = watch.Seat;
            if (seat.Published)
            {
                seat.Published = false;
                watch.View.Published = false;
                WorkFeed.Resolve(FuelKey(watch.Item), WorkOutcome.Gone, why);
            }
            if (seat.Idle == why) { return; }
            if (seat.Idle != null || seat.Lease != null) { CrewWorkPriorities.Log.Detail(LogArea.Damage, $"[CWP 反應爐] {Label(watch.Item)}：沒有主人的工作（{why}）"); }
            seat.Idle = why;
        }

        /// <summary>The mode changed under a held lease: the old executor stops and the new one starts at the holder's safe point.</summary>
        private static void QueueSwitch(Watch watch, Seat seat, BoardLease lease, ReactorMode mode)
        {
            seat.Pending = mode;
            var bot = lease.Bot;
            WorkBoard.Queue(bot, WorkKind.Fuel, () => SwitchTo(watch, seat, lease, mode));
        }

        /// <summary>
        /// At the safe point: still this lease and this mode → the warden's state forgotten (its objective, its staged rod put
        /// away) or the operate objective dropped, the owner's rod job dropped for a more urgent mode, then the new executor.
        /// </summary>
        private static void SwitchTo(Watch watch, Seat seat, BoardLease lease, ReactorMode mode)
        {
            if (seat.Lease != lease || !lease.Live || seat.Mode != mode || seat.Pending != mode) { return; }
            var from = seat.Exec;
            if (WardenOf(lease) is Warden w) { Forget(w, $"反應爐主人改去{ModeWord(mode)}"); }
            bool operate = mode is ReactorMode.Cool or ReactorMode.PowerUp or ReactorMode.Auto;
            if (!operate) { StopOperate(seat, lease.Bot); }
            if (from == ReactorMode.Swap && ReactorRules.Urgency(mode) > ReactorRules.Urgency(ReactorMode.Swap)) { DropOwnedJob(watch, $"改去{ModeWord(mode)}"); }
            if ((from is ReactorMode.Cool or ReactorMode.PowerUp or ReactorMode.Auto) && operate && seat.Operate != null)
            {
                seat.Exec = mode;
                seat.Pending = NoExec;
                seat.Operate.OverridePriority = mode == ReactorMode.PowerUp ? Bands.ReactorPowerUp : Bands.ReactorCool;
                modeStarts[(int)mode]++;
                OwnerLine(watch, seat, lease.Bot, mode);
                return;
            }
            Begin(watch, seat, lease, mode);
        }

        /// <summary>
        /// The operate modes' second: the I7 record while the owner is at the controls (vanilla's CrewAIOperate writes for it);
        /// Auto is done once the owner operated it (vanilla's LastAIUser): the objective goes and the reactor is let go, so
        /// vanilla turns automatic control back on as the bot leaves (Ref R110, ReactorBase.Update :168–180).
        /// </summary>
        private static void OperateSecond(Watch watch, Seat seat, BoardLease lease, double now)
        {
            if (seat.Operate == null || seat.Exec is not (ReactorMode.Cool or ReactorMode.PowerUp or ReactorMode.Auto)) { return; }
            var bot = lease.Bot;
            var reactor = watch.Reactor;
            if (bot.SelectedItem == watch.Item) { DeviceWrites.Record(watch.Item, ShipWrites.Reactor, OwnerWriter, bot, true, now); }
            if (seat.Ending || seat.Exec != ReactorMode.Auto || (reactor.LastAIUser != bot && !reactor.AutoTemp)) { return; }
            seat.Ending = true;
            WorkBoard.Queue(bot, WorkKind.Fuel, () => AutoDone(watch, seat, lease));
        }

        /// <summary>The Auto chore done: the objective out, the reactor let go, said; the lease ends Done unless another need holds it.</summary>
        private static void AutoDone(Watch watch, Seat seat, BoardLease lease)
        {
            seat.Ending = false;
            if (seat.Lease != lease || seat.Exec != ReactorMode.Auto) { return; }
            autoDone++;
            StopOperate(seat, lease.Bot);
            CrewWorkPriorities.Log.Key(LogArea.Damage, $"[CWP 反應爐] {Label(watch.Item)}：主人 {lease.Bot.Name} 改回自動控制（玩家沒有手動設定）");
            Speech.Say(lease.Bot, Talk.Chatter, Topic.Damage, Lines.Get("reactor.auto", "反應爐改回自動控制了。"), $"cwpreactorauto{watch.Item.ID}", 1800f, crew: true);
            seat.Exec = NoExec;
            if (lease.Live) { Leases.Release(lease, LeaseEnd.Done, "改回自動控制了"); }
        }

        /// <summary>The owner's rod job dropped for a more urgent mode (its rods put away as a failed swap's).</summary>
        private static void DropOwnedJob(Watch watch, string why)
        {
            if (!jobs.TryGetValue(watch.Item, out var job) || !job.Owned) { return; }
            jobs.Remove(watch.Item);
            var manager = ManagerOf(job.Bot);
            if (manager != null && manager.Objectives.Contains(job.Objective)) { Executor.Trips.Drop(manager, job.Objective, TripEnd.Preempted, why); }
            var spare = job.Objective.Spare;
            if (Settings.PutAway)
            {
                var held = new System.Collections.Generic.List<Item>(job.Objective.TakenOut);
                if (spare != null && !spare.Removed && spare.GetRootInventoryOwner() == job.Bot) { held.Add(spare); }
                QueueStow(job.Bot, held, Timing.TotalTime);
            }
            CrewWorkPriorities.Log.Detail(LogArea.Damage, $"[CWP 反應爐] {Label(watch.Item)}：{job.Bot.Name} 的「{job.Objective.What}」先停（{why}）");
        }

        /// <summary>
        /// The 2.20.7 swap path (Check) wants a rod swapped on this reactor: noted for the owner's Swap mode (in danger: the
        /// early swap). The owner's bot when it holds the lease in Swap mode and may go now; null: the owner's offer says it.
        /// </summary>
        private static Character TakeSwap(Watch watch, double now)
        {
            var seat = watch.Seat;
            seat.SwapAsk = now;
            seat.SwapDanger = watch.View.Danger != null;
            var lease = seat.Lease;
            if (lease == null || !lease.Live || lease.State == LeaseState.Parked || seat.Exec != ReactorMode.Swap || lease.Bot == null) { return null; }
            var bot = lease.Bot;
            return WorldState.IsAvailable(bot) && !bot.LockHands && WorldState.IsAboard(bot, watch.Item.Submarine) ? bot : null;
        }

        /// <summary>The owner's lease on <paramref name="reactor"/> (null: the owner is off or nobody holds it).</summary>
        private static BoardLease OwnerLease(Item reactor) =>
            OwnerOn && reactor != null && watches.TryGetValue(reactor, out var watch) && watch.Seat.Lease is BoardLease l && l.Live && Leases.Holder(l.Key) == l ? l : null;

        /// <summary>A mode in a word for the lines (看守, 降溫, 上電, 換燃料, 改自動, 撤離).</summary>
        internal static string ModeWord(ReactorMode mode) => mode switch
        {
            ReactorMode.Ward => "看守",
            ReactorMode.Cool => "降溫",
            ReactorMode.PowerUp => "上電",
            ReactorMode.Swap => "換燃料",
            ReactorMode.Auto => "改自動",
            ReactorMode.Leave => "撤離",
            _ => "?",
        };
    }
}
