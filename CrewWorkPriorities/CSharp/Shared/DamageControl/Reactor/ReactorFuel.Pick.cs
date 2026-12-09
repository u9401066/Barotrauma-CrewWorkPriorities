using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What one reactor's rods need now and which rod goes in (worked out once, for the swap and the smoke check alike).</summary>
    internal sealed class FuelPlan
    {
        public Item Reactor;
        /// <summary>The rods burning now, and the weakest of them.</summary>
        public List<Item> Live = new List<Item>();
        public Item Weakest;
        public float Total, Needed;
        /// <summary>One rod's burn (% a second) at the current number of rods; 0: unknown.</summary>
        public float Rate;
        /// <summary>The burn the rod tests use (2.20.7's <see cref="Rate"/>, or with the 2.21.0 fixes condition points).</summary>
        public RodBurn Burn;
        /// <summary>2.21.0: the rod is chosen for a warden, who stays: a leftover only has to last <see cref="StageSeconds"/> (the chain).</summary>
        public bool Warden;
        /// <summary>The staging round trip a leftover must outlast with a warden (two walks from the rods' home plus the margin).</summary>
        public float StageSeconds;
        /// <summary>The fuel that stays and lasts the lead time: the rods but the worn one (or all of them when adding).</summary>
        public float Rest;
        /// <summary>The weakest runs out within the lead time and the rods that last no longer carry the load (2.20.6: low, or about to run out).</summary>
        public bool Due;
        /// <summary>The next rod goes in beside the weakest, which burns to 0 (no swap); <see cref="AddWhyNot"/> otherwise.</summary>
        public bool Add;
        public string AddWhyNot;
        /// <summary>The rod a swap takes out (null when adding, or into an empty reactor).</summary>
        public Item Worn;
        public Item Choice;
        /// <summary>The choice keeps the load for the lead time together with the rest.</summary>
        public bool Covers;
        /// <summary>The choice is worth the trip (<see cref="ReactorFuel.Useful"/>): the next refuel is minutes away.</summary>
        public bool Useful;
        /// <summary>The choice is the fullest of those that would do (not peace, or none is worth the trip), not the most used.</summary>
        public bool Fullest;
        /// <summary>Taken from our station (none of the sub's own would do: a critical draw).</summary>
        public bool FromStation;
        /// <summary>Rods with fuel left the bot could load here: leftovers (below "fresh") and new ones.</summary>
        public int Leftovers, News;
    }

    /// <summary>
    /// Which rod a swap or a free slot takes (2.20.7, &lt;ReactorFuel leftovers&gt;): from the cabinets, the floors and the
    /// bot's own pockets (another's never), the most used rod worth the trip (<see cref="Useful"/>) that keeps the reactor's
    /// load for the lead time together with the rest; a new rod only when no leftover can; our station's rods only as the ownership boundary
    /// allows (a critical draw: nothing of the sub's own). The old choice (by heat, 20 % and up) stays for leftovers="false".
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>
        /// Partly used rods are spares too, down to this much (or "fresh", if lower), with leftovers="false": otherwise every
        /// rod taken out at half sat in a cabinet for good, and they piled up.
        /// </summary>
        private const float UseUpFrom = 20f;

        /// <summary>2.20.6's spare (leftovers="false"): ours, loose, at least <see cref="UseUpFrom"/> (or "fresh") and above its recycle line.</summary>
        private static bool IsSpare(Item i) =>
            !i.Removed && !i.Illegitimate && i.HasTag(FuelTag) && i.ConditionPercentage >= Math.Min(Settings.Fresh, UseUpFrom) && i.ConditionPercentage > SpentAt(i.Prefab) &&
            WorldState.IsCrewSub(i.Submarine) && i.Container?.GetComponent<Reactor>() == null && i.GetRootInventoryOwner() is not Character;

        /// <summary>
        /// A rod a reactor may be fed from: not in a reactor, with fuel left (more than &lt;ReactorFuel minleft&gt;), and either
        /// loose at home (the sub, our station while joined) or in <paramref name="bot"/>'s own pockets (with no bot: any of
        /// ours). With leftovers="false" 2.20.6's spare.
        /// </summary>
        private static bool Loadable(Item i, Character bot)
        {
            if (i == null || i.Removed || i.Illegitimate || !i.HasTag(FuelTag) || i.Container?.GetComponent<Reactor>() != null) { return false; }
            if (!Settings.Leftovers) { return IsSpare(i); }
            if (i.GetRootInventoryOwner() is Character holder)
            {
                if (bot != null ? holder != bot : !Config.IsManagedBot(holder)) { return false; }
                // 2.21.0 (D4): a rod inside gear the bot wears powers it (Enhanced Immersion's suits take reactorfuel).
                if (Fixes && InWornGear(i, holder)) { return false; }
            }
            else if (!AtHome(i.Submarine)) { return false; }
            return i.ConditionPercentage > Settings.MinLeft;
        }

        private static bool AnySpare() => Item.ItemList.Any(i => Loadable(i, null));

        /// <summary>The rod sits in something <paramref name="holder"/> wears (head, inner or outer clothes), at any depth.</summary>
        private static bool InWornGear(Item rod, Character holder)
        {
            if (holder.Inventory == null) { return false; }
            for (var c = rod.Container; c != null; c = c.Container)
            {
                if (holder.Inventory.IsInLimbSlot(c, InvSlotType.OuterClothes) || holder.Inventory.IsInLimbSlot(c, InvSlotType.InnerClothes) ||
                    holder.Inventory.IsInLimbSlot(c, InvSlotType.Head)) { return true; }
            }
            return false;
        }

        /// <summary>The sub's rods with fuel left, as leftovers (below "fresh") and new ones (for the status line).</summary>
        private static (int Left, int Fresh) CountPool()
        {
            int left = 0, fresh = 0;
            foreach (var i in Item.ItemList)
            {
                if (!Loadable(i, null) || RodPlace(i) != HomePlace.Sub) { continue; }
                if (i.ConditionPercentage < Settings.Fresh) { left++; } else { fresh++; }
            }
            return (left, fresh);
        }

        /// <summary>The due part of the plan: how much is burning, what is needed, whether a rod must go in and how (no rod chosen yet).</summary>
        private static FuelPlan MakePlan(Watch watch)
        {
            var container = watch.Container;
            var plan = new FuelPlan { Reactor = watch.Item, Live = LiveRods(container).ToList(), Needed = Needed(watch) };
            plan.Weakest = plan.Live.OrderBy(i => i.ConditionPercentage).FirstOrDefault();
            plan.Total = plan.Live.Sum(i => Heat(container, i));
            plan.Rate = RateFor(watch, Math.Max(plan.Live.Count, 1));
            plan.Burn = BurnOf(watch, Math.Max(plan.Live.Count, 1));
            if (Settings.BurnDown)
            {
                // The weakest is running out and what lasts doesn't carry the load (an empty reactor too). Rods that all last
                // but fall short of a peak are no refuel (2.20.6 didn't add for that either).
                plan.Due = plan.Weakest == null ||
                    (!Lasts(plan.Weakest, plan.Burn) && LastingHeat(container, plan.Live, plan.Burn) < plan.Needed);
                plan.AddWhyNot = plan.Weakest == null ? "反應爐是空的" : AddWhyNot(watch);
                plan.Add = plan.AddWhyNot == null;
                plan.Worn = plan.Add ? null : plan.Weakest;
                plan.Rest = LastingHeat(container, plan.Live.Where(r => r != plan.Worn), plan.Burn);
            }
            else
            {
                float eta = plan.Weakest != null && watch.Rate > 0f ? plan.Weakest.ConditionPercentage / watch.Rate : float.PositiveInfinity;
                plan.Due = plan.Weakest == null || plan.Weakest.ConditionPercentage <= Settings.Low || eta <= Settings.Lead;
                plan.AddWhyNot = "burndown 關閉";
                plan.Worn = plan.Weakest;
                plan.Rest = plan.Weakest == null ? 0f : plan.Total - Heat(container, plan.Weakest);
            }
            return plan;
        }

        /// <summary>
        /// The rod to load (<paramref name="bot"/>: one it may take; null: any, for the smoke check), also filling the plan's
        /// choice, counts and whether it covers. Manual control: like for like only (nobody readjusts the sliders).
        /// <paramref name="considered"/> gets every rod it chose among.
        /// </summary>
        private static Item ChooseRod(Watch watch, Character bot, FuelPlan plan, List<Item> considered = null)
        {
            var container = watch.Container;
            float wornHeat = plan.Worn == null ? 0f : Heat(container, plan.Worn);
            var own = new List<Item>();
            var station = new List<Item>();
            foreach (var item in Item.ItemList)
            {
                if (!Loadable(item, bot) || !container.CanBeContained(item)) { continue; }
                if (badSpares.TryGetValue(item, out double until) && Timing.TotalTime < until) { continue; }
                // 2.21.0: a rod a warden keeps for a reactor is that reactor's warden's (it may choose it again).
                if (StagedFor(item) is Item reactorOf && !(plan.Warden && reactorOf == watch.Item)) { continue; }
                if (bot != null && (!item.IsInteractable(bot) || Armory.IsLocked(item, bot))) { continue; }
                if (!watch.Reactor.AutoTemp && wornHeat > 0f && Math.Abs(Heat(container, item) - wornHeat) > wornHeat * LikeForLike) { continue; }
                (Settings.Leftovers && RodPlace(item) == HomePlace.Station ? station : own).Add(item);
            }
            considered?.AddRange(own);
            plan.Leftovers = own.Count(i => i.ConditionPercentage < Settings.Fresh);
            plan.News = own.Count - plan.Leftovers;
            plan.Choice = Best(watch, plan, own, bot);
            plan.FromStation = false;
            if (plan.Choice == null && station.Count > 0 &&
                HomeScope.MayDraw(HomePlace.Station, HomePlace.Sub, DrawNeed.Critical, station.Count, HomeScope.Settings.ReserveFuel, consumerHasUsable: own.Count > 0))
            {
                considered?.AddRange(station);
                plan.Choice = Best(watch, plan, station, bot);
                plan.FromStation = plan.Choice != null;
            }
            return plan.Choice;
        }

        /// <summary>
        /// The best of <paramref name="list"/>: of those that keep the load for the lead time with the rest, the ones worth
        /// the trip (<see cref="Useful"/>: a leftover that barely outlasts the lead made the refuel due again within seconds,
        /// a top-priority trip every couple of minutes; small leftovers are left to the burn-up in peace, else kept as the last resort), and of
        /// those the most used in peace (a rod's heat doesn't depend on its wear), the fullest in a fight or damage control
        /// (the next trip as far away as possible); if none is worth the trip, the fullest that lasts. Without the balance
        /// (or on manual control) the heat closest to what it was comes first. If none keeps the load, the one with the most
        /// fuel. Among equals the nearest.
        /// </summary>
        private static Item Best(Watch watch, FuelPlan plan, List<Item> list, Character bot)
        {
            plan.Covers = plan.Useful = plan.Fullest = false;
            if (list.Count == 0) { return null; }
            var container = watch.Container;
            var at = bot?.WorldPosition ?? watch.Item.WorldPosition;
            if (!Settings.Leftovers) { return list.OrderBy(i => OldScore(watch, plan, i)).First(); }
            bool heatFirst = !Settings.Balance || !watch.Reactor.AutoTemp;
            // 2.21.0: a warden stays by the reactor, so a leftover only has to outlast the staging round trip (the chain).
            bool chain = plan.Warden && Settings.Chain;
            var covering = list.Where(i => (chain && i.ConditionPercentage < Settings.Fresh ? plan.Burn.Outlasts(i, plan.StageSeconds) : Lasts(i, plan.Burn)) &&
                plan.Rest + Heat(container, i) >= plan.Needed).ToList();
            if (covering.Count > 0)
            {
                plan.Covers = true;
                var useful = covering.Where(i => chain && i.ConditionPercentage < Settings.Fresh || Useful(i, plan.Burn)).ToList();
                plan.Useful = useful.Count > 0;
                plan.Fullest = !plan.Useful || WorldState.InCombat || DamageControl.Active;
                return (plan.Useful ? useful : covering)
                    .OrderBy(i => heatFirst ? HeatMiss(plan, Heat(container, i), plan.Worn == null ? 0f : Heat(container, plan.Worn)) : 0f)
                    .ThenBy(i => plan.Fullest ? -i.ConditionPercentage : i.ConditionPercentage).ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, at)).First();
            }
            // Nothing holds the load that long: the most fuel, to hold out as long as possible.
            return list.OrderByDescending(i => Lasts(i, plan.Burn) ? 1 : 0).ThenByDescending(i => Heat(container, i))
                .ThenByDescending(i => i.ConditionPercentage).ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, at)).First();
        }

        /// <summary>How far the total after the change misses what it should be: what it was (or what the load needs, if more); too little counts three times.</summary>
        private static float HeatMiss(FuelPlan plan, float heat, float wornHeat)
        {
            float target = plan.Total > 0f && plan.Total <= plan.Needed * 1.25f ? Math.Max(plan.Total, plan.Needed) : plan.Needed;
            float after = plan.Total - wornHeat + heat;
            return after < target ? 3f * (target - after) : after - target;
        }

        /// <summary>2.20.6's score: the total closest to the target, then the nearest to the reactor, then the most used.</summary>
        private static float OldScore(Watch watch, FuelPlan plan, Item item)
        {
            float wornHeat = plan.Worn == null ? 0f : Heat(watch.Container, plan.Worn);
            return HeatMiss(plan, Heat(watch.Container, item), wornHeat) + Vector2.Distance(item.WorldPosition, watch.Item.WorldPosition) / 10000f + item.ConditionPercentage / 200f;
        }

        /// <summary>"鈾燃料棒（剩 14%，先用剩的；船上剩的 6 根、新的 4 根）": the choice and why, for the log.</summary>
        private static string ChoiceText(FuelPlan plan)
        {
            var rod = plan.Choice;
            if (rod == null) { return "（沒有）"; }
            if (!Settings.Leftovers) { return $"{rod.Name}（{rod.ConditionPercentage:0}%）"; }
            string counts = $"船上剩的 {plan.Leftovers} 根、新的 {plan.News} 根";
            string station = plan.FromStation ? "，哨站的（船上沒有能用的）" : "";
            if (!plan.Covers) { return $"{rod.Name}（{rod.ConditionPercentage:0}%，沒有一根撐得住 {Settings.Lead:0} 秒，先用燃料最多的{station}；{counts}）"; }
            if (!plan.Useful) { return $"{rod.Name}（{rod.ConditionPercentage:0}%，沒有一根撐得到 {UsefulSeconds:0} 秒，先用撐得最久的，很快又要再換{station}；{counts}）"; }
            if (plan.Fullest) { return $"{rod.Name}（{rod.ConditionPercentage:0}%，戰鬥或搶修中先用最滿的，下一趟越晚越好{station}；{counts}）"; }
            if (rod.ConditionPercentage < Settings.Fresh) { return $"{rod.Name}（剩 {rod.ConditionPercentage:0}%，先用剩的、撐得到 {UsefulSeconds:0} 秒{station}；{counts}）"; }
            string why = plan.Leftovers > 0 ? $"剩的都撐不到 {UsefulSeconds:0} 秒，不值得專程換（平時多放一根燒完，不然留到沒有更好的再用）" : "沒有剩的";
            return $"{rod.Name}（{rod.ConditionPercentage:0}%，{why}{station}；{counts}）";
        }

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
    }
}
