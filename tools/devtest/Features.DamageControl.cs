// What the test harness reads and sets in DamageControl's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class DamageControl
    {
        /// <summary>For the self-test: why a room isn't counted as dry ("" when it is).</summary>
        internal static string WetReason(Hull hull) =>
            hull == null ? "" : hull.IsWetRoom ? "濕艙" : ballastWhy.TryGetValue(hull, out string why) ? why : "";

        /// <summary>For the self-test: what the pumps take out of this room's pool per second.</summary>
        internal static float PoolPumped(Hull hull) => hull != null && poolOf.TryGetValue(hull, out var pool) ? pool.Pumped : 0f;

        /// <summary>For the test harness: seconds until damage control ends if nothing starts it again (0: not running).</summary>
        internal static double ActiveLeft => Active ? Math.Max(0, HoldTime - (GameClock.Now - lastTrigger)) : 0;
    }

    internal static partial class Dispatch
    {
        /// <summary>The bot acts on its job: the objective it runs through is raised to the duty's priority (every duty boost is at least that).</summary>
        internal static bool Acting(Character c) =>
            c?.AIController is HumanAIController ai && DutyObjective(ai.ObjectiveManager, c) is AIObjective o && Ranked(o);
    }

    internal static partial class DoorControl
    {
        /// <summary>For the test harness: since when (Timing.TotalTime) every button of this door has been in the flames' reach (NaN: not now).</summary>
        internal static double InFlamesSince(Door door) => door != null && doorsInFlames.TryGetValue(door, out double at) ? at : double.NaN;

        /// <summary>For the test harness: since when nobody has been able to get to this door's button without crossing the fire's compartment (NaN: not now).</summary>
        internal static double CutOffSince(Door door) => door != null && doorsCutOff.TryGetValue(door, out double at) ? at : double.NaN;
    }

    internal static partial class FireSafety
    {
        /// <summary>For the test harness: the doors that shut this room's compartment in (duct blocks left out).</summary>
        internal static List<Door> BoundaryOf(Hull room) => room == null ? new List<Door>() : Boundary(Compartment(room)).Where(d => !d.Impassable).ToList();

        /// <summary>
        /// For the test harness: the first verdict on this room's fire (kind: 量測, 門, 沒人, 滅火器, 不夠). Forgotten once the
        /// room stops burning: it was kept all round, and the next burn run on the same room read the earlier run's
        /// (2.18.0 review).
        /// </summary>
        internal static (string Kind, int Sprayers, int Target, int Cap, double SprayedFor)? VerdictOf(Hull hull) =>
            hull != null && verdicts.TryGetValue(hull, out var v) ? v : ((string, int, int, int, double)?)null;

        /// <summary>For the test harness: a new run on this room starts without an earlier fire's verdict.</summary>
        internal static void ForgetVerdict(Hull hull)
        {
            if (hull != null) { verdicts.Remove(hull); }
        }

        /// <summary>For the test harness: how often a contained fire was declared winnable again this round.</summary>
        internal static int Flips => flips;

        /// <summary>For the test harness: the escape taking this bot out of the flames right now (null: none).</summary>
        internal static AIObjectiveLeaveFire EscapeOf(Character c) => c != null && states.TryGetValue(c, out var s) ? s.Escape : null;

        /// <summary>For the test harness: how often the reactor's hand touched the controls in the flames this round.</summary>
        internal static int Touches => touches;

        /// <summary>For the test harness: what decided the bot's last escape (預測, 原版找安全處往火裡帶, 已在範圍內, 超時, 撐不住…).</summary>
        internal static string EscapeReason(Character c) => c != null && states.TryGetValue(c, out var s) ? s.Why : "";
    }

    internal sealed partial class AIObjectiveLeaveBlast
    {
        /// <summary>For the test harness: how it is getting out (or waiting).</summary>
        internal Meltdown.WayKind Kind => way.Kind;
    }

    internal static partial class Meltdown
    {
        /// <summary>For the test harness: bots sent out of a blast, run-ups found past saving, and early starts from behind the fire, this round.</summary>
        internal static int Evacuations => evacuations;

        internal static int DoomedCount => doomed;

        internal static int TrappedStarts => trappedStarts;

        /// <summary>For the test harness: how the bot is getting out of the blast (None: not leaving one).</summary>
        internal static WayKind WayOf(Character c) => c != null && escapes.TryGetValue(c, out var escape) ? escape.Kind : WayKind.None;
    }

    internal static partial class ReactorFuel
    {
        /// <summary>For the smoke check: this watched reactor could burn up any leftover (<see cref="CouldBurnUp"/>).</summary>
        internal static bool BurnsUpIn(Item reactorItem) => reactorItem != null && watches.TryGetValue(reactorItem, out var watch) && CouldBurnUp(watch);

        /// <summary>
        /// The smoke check: how a rod lying aboard counts, each by its own rule and one class only. With leftovers: new
        /// (fuel left, at least "fresh"), leftover (fuel left, less), spent (<see cref="WantsToBurn"/> says no reactor here
        /// burns it); otherwise 2.20.6/phase A's spare, leftover, at or below the recycle line.
        /// </summary>
        internal static (bool Spare, bool Leftover, bool Spent) RodKinds(Item rod)
        {
            if (!Settings.Leftovers) { return (IsSpare(rod), IsLeftover(rod), rod.HasTag(FuelTag) && rod.ConditionPercentage <= SpentAt(rod.Prefab)); }
            bool burns = WantsToBurn(rod);
            return (burns && rod.ConditionPercentage >= Settings.Fresh, burns && rod.ConditionPercentage < Settings.Fresh, rod.HasTag(FuelTag) && !burns);
        }

        /// <summary>The smoke check: this reactor's measured burn of its weakest rod (% a second, 0: not measured).</summary>
        internal static float RateOf(Item reactor) => reactor != null && watches.TryGetValue(reactor, out var watch) ? watch.Rate : 0f;

        /// <summary>
        /// For the smoke check: this reactor's plan as the swap would make it now, the rod chosen for any of our bots (none
        /// asked, so no reach or lock), and every rod it chose among. Null for something that isn't a watched reactor.
        /// </summary>
        internal static FuelPlan ProbePlan(Item reactorItem, out List<Item> candidates)
        {
            candidates = new List<Item>();
            if (reactorItem == null || !watches.TryGetValue(reactorItem, out var watch)) { return null; }
            var plan = MakePlan(watch);
            ChooseRod(watch, null, plan, candidates);
            return plan;
        }

        /// <summary>For the smoke check: whether a rod would last the lead time at this plan's burn.</summary>
        internal static bool LastsIn(FuelPlan plan, Item rod) => rod != null && Lasts(rod, plan.Burn);

        /// <summary>For the smoke check: whether a rod is worth a refuel trip at this plan's burn.</summary>
        internal static bool UsefulIn(FuelPlan plan, Item rod) => rod != null && Useful(rod, plan.Burn);

        /// <summary>For the smoke check: the fuel this rod adds in this reactor.</summary>
        internal static float HeatIn(Item reactorItem, Item rod) =>
            reactorItem?.GetComponent<ItemContainer>() is ItemContainer c && rod != null ? Heat(c, rod) : 0f;

        /// <summary>
        /// For the smoke checks and BurnWhyNot: a warden would feed this reactor this rod (structural: the warden and the
        /// board's fuel kind on, the reactor swap-only, it takes the rod, like for like on manual control, and the rod outlasts
        /// the staging round trip, so leftovers stop counting spent on swap-only subs).
        /// </summary>
        internal static bool WardenFeedsRod(Item reactor, Item rod) => reactor != null && watches.TryGetValue(reactor, out var watch) && WardenFeeds(watch, rod);

        /// <summary>
        /// For the upkeep smoke: the most a worn rod in this reactor comes out at under the rule (%): with a warden feeding
        /// it the last-rod swap point at the burn now; otherwise 2.20.7's line, or earlier when the rod would run out within
        /// the hold safety first.
        /// </summary>
        internal static float WorstPull(Item reactor, Item rod)
        {
            if (reactor == null || rod == null) { return float.NaN; }
            if (watches.TryGetValue(reactor, out var watch) && Fixes && watch.SwapOnly && watch.Item.Submarine == Submarine.MainSub)
            {
                float burn = FuelClock.BurnNow(Exempt(reactor) ? 0f : watch.Reactor.FissionRate, Consumption(watch.Reactor));
                return rod.MaxCondition > 0f ? 100f * burn * System.Math.Max(Settings.SwapAt, Settings.LastSwapAt) / rod.MaxCondition : 0f;
            }
            return System.Math.Max(PullAt(rod.Prefab), RateOf(reactor) * HoldSafety);
        }
    }

    internal static partial class RepairRules
    {
        /// <summary>
        /// 2.22.2 (K4, SPEC M5): the repair filter above as one call (the actuated repair duty's abort, the damage board's cell):
        /// true when the bot may repair <paramref name="item"/> now.
        /// </summary>
        internal static bool Allowed(Character bot, Item item) => Denied(bot, item, quiet: true) == null;
    }
}
