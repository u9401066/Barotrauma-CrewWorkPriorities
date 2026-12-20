using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The warden's plan and its offer (2.21.0, IMPL 5.3, 5.8): each second per reactor the reading (vanilla's burn), the
    /// critical rod and its expected and safe seconds, whether a warden is wanted (swap-only, burning, a leftover or within
    /// &lt;ReactorFuel horizon&gt;, a loadable next rod, no danger, one reactor at a time), the offer on the board (Station
    /// until the recall window, then Ship with the safe seconds as its clock), and the fallback ladder: 2.20.7's early swap
    /// only when no live, unparked warden holds the reactor and 5 s passed without one or the time is short.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>Seconds without a warden before 2.20.7's swap path may act (ladder step 3).</summary>
        private const double WardenWait = 5.0;
        /// <summary>The next rod is chosen again this often (ChooseRod scans the items).</summary>
        private const double NextRodEvery = 5.0;
        /// <summary>Seconds over &lt;ReactorFuel horizon&gt; a minded or offered reactor may go before the warden is let go (no grant/release flapping).</summary>
        private const float HorizonSlack = 30f;
        /// <summary>A changed "nobody can" reason is logged again after this many seconds at the soonest (the bots' reasons change every second).</summary>
        private const double FallbackSayEvery = 30.0;

        /// <summary>One reactor's warden assessment of this second.</summary>
        private sealed class WardenView
        {
            public FuelReading Reading;
            /// <summary>The rods of <see cref="Reading"/>, in the same order.</summary>
            public readonly List<Item> RodItems = new List<Item>();
            public Item Critical;
            public float Expected = float.PositiveInfinity, Safe = float.PositiveInfinity, Needed;
            /// <summary>The live rods that outlast the critical one carry the load now: its death is harmless (swap at &lt;swapat&gt;, else &lt;lastswapat&gt;).</summary>
            public bool OthersCarry;
            /// <summary>Why it isn't safe to mind the reactor now (null: safe).</summary>
            public string Danger;
            /// <summary>A warden is wanted but can't be had (why); <see cref="Idle"/>: none is wanted (why).</summary>
            public string Blocked, Idle;
            public bool Needs;
            /// <summary>The next rod a warden would load (chosen every <see cref="NextRodEvery"/> s).</summary>
            public Item Next;
            public double NextAt = double.NegativeInfinity;
            public float NearestWalk = float.PositiveInfinity, StageSeconds = 30f;
            public double StageAt = double.NegativeInfinity;
            public bool Published;
            public double NoWardenSince = double.NaN, FallbackAt = double.NegativeInfinity, DangerAt = double.NegativeInfinity;
            public string FallbackSaid;
            public double FallbackSaidAt = double.NegativeInfinity;
            /// <summary>The safe clock's check (smoke): the critical rod watched, the latest time it may die by the clock, the rods and control then.</summary>
            public Item ClockRod;
            public double ClockBy = double.NaN;
            public int ClockContents;
            public bool ClockAuto;
            /// <summary>When the warden last changed the rods (a player's handling is told apart from it).</summary>
            public double TouchedAt = double.NegativeInfinity;
        }

        /// <summary>
        /// The warden's part of <see cref="Check"/>: true when the warden path holds the reactor this second (2.20.7's swap
        /// stays out); <paramref name="plan"/> is the plan it made (null: none, the caller makes it).
        /// </summary>
        private static bool WardenStep(Submarine mainSub, Watch watch, double now, out FuelPlan plan)
        {
            plan = null;
            if (!Settings.Enabled || !WardenOn || !WorkBoard.Active)
            {
                StandDown(watch, "燃料留守關閉");
                return false;
            }
            var made = plan = MakePlan(watch);
            if (WorkBoard.IsOn(WorkKind.Fuel))
            {
                bool held = false;
                // 2.22.9 (D1): a failing pass holds nothing (held stays false) and counts a strike.
                WorkBoard.Guard(WorkKind.Fuel, () => held = WardenBoard(mainSub, watch, made, now));
                return held;
            }
            // Shadow: published for the board's log and checks, nothing granted; 2.20.7 decides.
            if (WorkBoard.IsShadow(WorkKind.Fuel))
            {
                try
                {
                    // A warden left from before the kind went to shadow (three strikes, cwp_board shadow fuel): gone, or its
                    // state would keep 2.20.7's rod jobs off this reactor.
                    if (WardenAt(watch.Item) != null) { EndWardenOf(watch.Item, "工作板的燃料留守改成只試算"); }
                    Assess(mainSub, watch, made, now);
                    PublishOrResolve(watch);
                }
                catch (Exception e) { WorkBoard.Strike(WorkKind.Fuel, e); }
            }
            else { StandDown(watch, "工作板的燃料留守沒開"); }
            return false;
        }

        /// <summary>The board path: assess, tick the warden, publish, and the ladder's answer.</summary>
        private static bool WardenBoard(Submarine mainSub, Watch watch, FuelPlan plan, double now)
        {
            Assess(mainSub, watch, plan, now);
            if (WardenAt(watch.Item) is Warden w)
            {
                if (LeaseLive(w))
                {
                    w.GoneSince = double.NaN;
                    TickWarden(w, plan, now);
                }
                // Ended at the board: its OnEnd comes at the holder's next Apply; a state nobody ends is cleared after 10 s.
                else if (double.IsNaN(w.GoneSince)) { w.GoneSince = now; }
                else if (now - w.GoneSince > 10.0 || w.Lease.Bot == null || w.Lease.Bot.Removed) { Forget(w, "租約已經結束"); }
            }
            PublishOrResolve(watch);
            return Ladder(watch, now);
        }

        /// <summary>No warden wanted here any more: the offer resolved, a warden released.</summary>
        private static void StandDown(Watch watch, string why)
        {
            var v = watch.View;
            if (v.Published && !OwnerOn)
            {
                v.Published = false;
                try { WorkFeed.Resolve(FuelKey(watch.Item), WorkOutcome.Gone, why); }
                catch (Exception e) { WorkBoard.Strike(WorkKind.Fuel, e); }
            }
            v.NoWardenSince = double.NaN;
            if (WardenAt(watch.Item) != null) { EndWardenOf(watch.Item, why); }
        }

        /// <summary>The reading, the critical rod, its clocks, the debounced mode, danger, and whether a warden is wanted.</summary>
        private static void Assess(Submarine mainSub, Watch watch, FuelPlan plan, double now)
        {
            var v = watch.View;
            var container = watch.Container;
            watch.Seat.AssessedAt = now;
            v.Reading = ReadingOf(watch, v.RodItems);
            v.Needed = Needed(watch);
            int critical = FuelClock.Critical(v.Reading, v.Needed, out v.Expected, out v.Safe);
            v.Critical = critical >= 0 ? v.RodItems[critical] : null;
            var w = WardenAt(watch.Item);
            bool held = w != null && LeaseLive(w);
            // The rod the warden was after burnt out before its swap (late back): it stays the one to swap, now (released
            // here, the warden would put its rod down just when the reactor goes dark).
            bool dark = false;
            if (held && w.Objective?.Worn is Item dead && dead != v.Critical && !dead.Removed && dead.Condition <= 0f && container.Inventory.Contains(dead))
            {
                v.Critical = dead;
                v.Expected = v.Safe = 0f;
                dark = true;
            }
            TrackClock(watch, now);
            float others = 0f;
            if (v.Critical != null)
            {
                foreach (var r in v.RodItems) { if (r != v.Critical && r.Condition > v.Critical.Condition) { others += Heat(container, r); } }
            }
            v.OthersCarry = others > 0f && others >= NeededFuel(watch.Reactor.CorrectTurbineOutput);
            UpdateMode(watch, plan.Weakest != null && !plan.Add, now);
            v.Danger = DangerOf(watch, held ? w : null);
            v.NearestWalk = NearestWalk(watch, w?.Lease.Bot);
            if (now - v.StageAt > 30.0) { v.StageSeconds = StageSecondsOf(watch, v); v.StageAt = now; }
            v.Needs = false;
            v.Blocked = v.Idle = null;
            bool leftover = v.Critical != null && v.Critical.ConditionPercentage < Settings.Fresh;
            // Minded or offered: the horizon has some slack before it lets go (the expected seconds wobble with the fission).
            float horizon = held || v.Published ? Settings.Horizon + HorizonSlack : Settings.Horizon;
            if (watch.Item.Submarine != mainSub) { v.Idle = "不在主船上（不管）"; }
            else if (!watch.SwapOnly && !dark) { v.Idle = "可以加在旁邊讓舊的燒完"; }
            else if (!v.Reading.Burning && !dark) { v.Idle = "燃料棒沒在燒"; }
            else if (v.Critical == null) { v.Idle = "沒有在燒的燃料棒"; }
            else if (!leftover && v.Expected > horizon) { v.Idle = $"還久（約 {v.Expected:0} 秒）"; }
            else if (OtherReactorMinded(watch)) { v.Blocked = "另一座反應爐已經有人留守（一次只留守一座）"; }
            else if (v.Danger != null) { v.Blocked = v.Danger; }
            else if (NextRod(watch, now) == null) { v.Blocked = watch.Reactor.AutoTemp ? "船上沒有能換上的燃料棒" : "手動控制時只換熱量相同的，船上沒有"; }
            else { v.Needs = true; }
            ShadowYield(watch, held ? w.Lease.Bot : null, v.Needs || held, now);
            // No warden wanted any more and none left: the stretch is over, its fallback may be said again next time.
            if (v.Idle != null && w == null && !v.Published) { v.FallbackSaid = null; }
        }

        /// <summary>The reactor takes the next rod only one for one: a change counts after <see cref="ModeHold"/> s (a bot's visit to the controls doesn't publish and withdraw a warden).</summary>
        private static void UpdateMode(Watch watch, bool swapOnly, double now)
        {
            if (double.IsNaN(watch.SwapOnlySince))
            {
                watch.SwapOnly = watch.SwapOnlyRaw = swapOnly;
                watch.SwapOnlySince = now;
                return;
            }
            if (swapOnly != watch.SwapOnlyRaw)
            {
                watch.SwapOnlyRaw = swapOnly;
                watch.SwapOnlySince = now;
            }
            else if (swapOnly != watch.SwapOnly && now - watch.SwapOnlySince >= ModeHold) { watch.SwapOnly = swapOnly; }
        }

        /// <summary>
        /// Why minding this reactor isn't safe now (null: it is): combat, boarders, a boss, a crisis, fire or deadly water in
        /// the reactor's room, or no way there for the warden or from the staged rod (the chart counts burning and deadly rooms as walls).
        /// </summary>
        private static string DangerOf(Watch watch, Warden w)
        {
            if (WorldState.InCombat) { return "戰鬥中"; }
            if (WorldState.Boarded) { return "有敵人登船"; }
            if (Gunnery.BossActive) { return "大型怪物接近"; }
            if (DamageControl.Level >= 2) { return string.IsNullOrEmpty(DamageControl.CrisisReason) ? "危急搶修中" : $"危急搶修中（{DamageControl.CrisisReason}）"; }
            var hull = watch.Item.CurrentHull;
            if (hull == null) { return null; }
            if (hull.FireSources.Count > 0) { return "反應爐房間起火"; }
            if (hull.LethalPressure > 0f || hull.WaterPercentage > 80f) { return "反應爐房間淹水"; }
            if (w != null && float.IsInfinity(HullChart.Seconds(w.Lease.Bot, hull))) { return "去反應爐的路上起火或淹水"; }
            if (w?.Cabinet?.CurrentHull is Hull cabinet && float.IsInfinity(HullChart.Seconds(cabinet, hull))) { return "放下一根燃料棒的櫃子那邊過不去"; }
            return null;
        }

        /// <summary>Another reactor has a warden or an open offer (one at a time; a second keeps 2.20.7, logged once).</summary>
        private static bool OtherReactorMinded(Watch watch)
        {
            foreach (var other in watches.Values)
            {
                if (other == watch) { continue; }
                if (other.View.Published || (WardenAt(other.Item) is Warden w && LeaseLive(w))) { return true; }
            }
            return false;
        }

        /// <summary>Walking seconds of the nearest managed bot (not <paramref name="except"/>) the roster would let mind it.</summary>
        private static float NearestWalk(Watch watch, Character except)
        {
            var hull = watch.Item.CurrentHull;
            if (hull == null) { return float.PositiveInfinity; }
            var need = WardenNeedFor(hull, WorkClass.Ship);
            float best = float.PositiveInfinity;
            foreach (var c in Character.CharacterList)
            {
                if (c == except || !Config.IsManagedBot(c) || Roster.WhyNot(c, need) != null) { continue; }
                best = Math.Min(best, HullChart.Seconds(c, hull));
            }
            return best;
        }

        /// <summary>The loadable next rod for a warden (any of ours), chosen again every few seconds.</summary>
        private static Item NextRod(Watch watch, double now)
        {
            var v = watch.View;
            bool valid = v.Next != null && !v.Next.Removed && watch.Container.CanBeContained(v.Next) &&
                (Loadable(v.Next, null) || StagedFor(v.Next) == watch.Item);
            if (valid && now - v.NextAt < NextRodEvery) { return v.Next; }
            v.NextAt = now;
            v.Next = ChooseRod(watch, null, WardenPlanFor(watch));
            return v.Next;
        }

        /// <summary>The plan a warden's rod is chosen on: the critical rod comes out, the rods that outlast it stay, a leftover only has to outlast the staging round trip.</summary>
        private static FuelPlan WardenPlanFor(Watch watch)
        {
            var v = watch.View;
            var container = watch.Container;
            var plan = new FuelPlan { Reactor = watch.Item, Live = LiveRods(container).ToList(), Needed = v.Needed, Warden = true, StageSeconds = v.StageSeconds, Due = true };
            plan.Weakest = plan.Worn = v.Critical;
            plan.Total = plan.Live.Sum(i => Heat(container, i));
            plan.Rate = RateFor(watch, Math.Max(plan.Live.Count, 1));
            plan.Burn = BurnOf(watch, Math.Max(plan.Live.Count, 1));
            plan.Rest = v.Critical == null ? 0f : plan.Live.Where(r => r != v.Critical && r.Condition > v.Critical.Condition).Sum(r => Heat(container, r));
            plan.AddWhyNot = AddWhyNot(watch);
            return plan;
        }

        /// <summary>Two walks between the rods' home and the reactor plus the margin: what a leftover must last to be worth staging.</summary>
        private static float StageSecondsOf(Watch watch, WardenView v)
        {
            float walk = 10f;
            try
            {
                var rod = v.Next ?? v.Critical;
                var home = rod == null ? null : Storage.HomeFor(rod, null)?.Item?.CurrentHull;
                float seconds = home == null ? float.NaN : HullChart.Seconds(home, watch.Item.CurrentHull);
                if (!float.IsNaN(seconds) && !float.IsInfinity(seconds)) { walk = seconds; }
            }
            catch (Exception e) { ModLog.Error("ReactorFuel.StageSeconds", e); }
            return 2f * walk + Settings.Margin;
        }

        /// <summary>The offer on the board, or its resolution when no warden is wanted (2.22.8: the owner's step publishes it).</summary>
        private static void PublishOrResolve(Watch watch)
        {
            if (OwnerOn) { return; }
            var v = watch.View;
            if (v.Needs)
            {
                WorkFeed.Publish(OfferFor(watch));
                v.Published = true;
            }
            else if (v.Published)
            {
                v.Published = false;
                WorkFeed.Resolve(FuelKey(watch.Item), WorkOutcome.Gone, v.Blocked ?? v.Idle ?? "");
            }
        }

        /// <summary>
        /// The Fuel offer: Station, value 100, no clock while the safe seconds exceed the recall window (walk, fetch, margin)
        /// by 30 s; inside it Ship, value 300, the safe seconds as its clock (critical: no decline, the least unwilling goes).
        /// </summary>
        private static WorkOffer OfferFor(Watch watch)
        {
            var v = watch.View;
            var w = WardenAt(watch.Item);
            bool held = w != null && LeaseLive(w);
            float walk = held ? w.Walk : v.NearestWalk;
            float window = walk + (held ? w.Fetch : 0f) + Settings.Margin;
            bool ship = !(v.Safe > window + 30f);
            var hull = watch.Item.CurrentHull;
            return new WorkOffer(FuelKey(watch.Item), $"燃料留守（{watch.Item.Name}，最快 {Math.Max(0f, v.Safe):0} 秒）", "燃料管理",
                ship ? 300f : 100f, ship ? Math.Max(0f, v.Safe) : float.PositiveInfinity, hull?.ID ?? 0,
                ship ? WorkClass.Ship : WorkClass.Station, WorkNeeds.BothHands, Continuity.Continuous, ttl: 3f);
        }

        /// <summary>
        /// The fallback ladder (IMPL 5.8): a live, unparked warden holds the reactor → true; a warden wanted but none (or a
        /// parked one) → wait up to <see cref="WardenWait"/> s, then (or at once when the safe seconds are within the lead plus
        /// the nearest walk) 2.20.7's swap, said once; no warden wanted → 2.20.7.
        /// </summary>
        private static bool Ladder(Watch watch, double now)
        {
            var v = watch.View;
            var w = WardenAt(watch.Item);
            bool live = w != null && LeaseLive(w);
            if (live && !Parked(w))
            {
                v.NoWardenSince = double.NaN;
                return true;
            }
            // A lease that ended but whose objective is still out there (its OnEnd is pending): no rod job beside it.
            if (w != null && !live) { return true; }
            if (!v.Needs)
            {
                v.NoWardenSince = double.NaN;
                // Wanted but blocked (danger, another reactor minded, no rod): 2.20.7 runs, said once (IMPL 5.3, 5.8).
                if (v.Blocked != null) { SayFallback(watch, () => v.Blocked, now); }
                // A parked or ending warden on a reactor that no longer wants one: its OnEnd runs first (never a RodJob beside it).
                return live;
            }
            if (double.IsNaN(v.NoWardenSince)) { v.NoWardenSince = now; }
            bool tight = v.Safe <= Settings.Lead + v.NearestWalk;
            if (now - v.NoWardenSince < WardenWait && !tight) { return true; }
            if (live)
            {
                // Parked too long (or no time): 2.20.7 takes over, once the lease is gone (its OnEnd closes early if it can).
                Release(w, LeaseEnd.Fallback, $"{w.Lease.Bot.Name} 一直沒回來留守");
                return true;
            }
            SayFallback(watch, () => NobodyWhy(watch), now);
            return false;
        }

        /// <summary>Why nobody can mind it: each bot's reason in a few words ("Brady 玩家命令、Lindy 受傷").</summary>
        private static string NobodyWhy(Watch watch)
        {
            var hull = watch.Item.CurrentHull;
            if (hull == null) { return "反應爐不在房間裡"; }
            var need = WardenNeedFor(hull, WorkClass.Ship);
            var parts = new List<string>();
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c)) { continue; }
                string why = Roster.WhyNot(c, need) ?? (float.IsInfinity(WardenCost(c, OfferFor(watch))) ? "到不了或不能操作反應爐" : "工作板沒有指派");
                parts.Add($"{c.Name} {why}");
                if (parts.Count >= 4) { break; }
            }
            return parts.Count == 0 ? "船上沒有能用的 bot" : string.Join("、", parts);
        }

        /// <summary>
        /// "[CWP 燃料] 反應爐：沒人能留守（…）→ 照一般換棒…", once per reason per stretch and at most every
        /// <see cref="FallbackSayEvery"/> s (the reason is worked out only then), recorded for the smoke check.
        /// </summary>
        private static void SayFallback(Watch watch, Func<string> reason, double now)
        {
            var v = watch.View;
            v.FallbackAt = now;
            if (v.Danger != null) { v.DangerAt = now; }
            if (v.FallbackSaid != null && now - v.FallbackSaidAt < FallbackSayEvery) { return; }
            string why = reason();
            v.FallbackSaidAt = now;
            if (v.FallbackSaid == why) { return; }
            v.FallbackSaid = why;
            bool danger = v.Danger != null && why == v.Danger;
            if (danger) { dangerFallbacks++; } else { fallbacks++; }
            Note(watch, danger ? WardenEvent.Danger : WardenEvent.Fallback, null, why);
            Journal.Note(Journal.Fuel, danger
                ? $"{Label(watch.Item)}：{why}不留守 → 照一般換棒：剩約 {Settings.Lead:0} 秒時換、交給回收"
                : $"{Label(watch.Item)}：沒人能留守（{why}）→ 照一般換棒：剩約 {Settings.Lead:0} 秒時換、交給回收");
        }
    }
}
