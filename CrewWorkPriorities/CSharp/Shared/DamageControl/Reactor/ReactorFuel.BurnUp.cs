using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Leftover rods burnt up (2.20.7, &lt;ReactorFuel burnup&gt;): the pile aboard is worked off in peace. While a reactor
    /// on automatic control has a free slot, its rods carry the load and none of them is an extra already, a bot with
    /// nothing better to do puts the most used leftover in next to them (from a cabinet, the floor, or its own pockets):
    /// the balance (<see cref="BalancePrefix"/>) lowers the fission rate in the same frame, so the heat stays, every rod
    /// burns a little slower, and the leftover burns to 0. One extra at a time, until none are left. A burnt-out rod in a
    /// reactor is taken out by such a chore too (&lt;ReactorFuel putaway&gt;). Never on manual control (like for like only
    /// there), under signal control, while hot, in a fight or damage control, where the rods don't burn (docked at an NPC
    /// outpost), nor again soon after the surplus was taken out for overheating.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>A chore's rank: above recharging and tidying, below every real job.</summary>
        internal const float BurnUpPriority = 23f;
        private const double BurnUpEvery = 15.0;
        /// <summary>No burn-up in a reactor for this long after its surplus was taken out (it would only come out again).</summary>
        private const double AfterRelieve = 600.0;
        /// <summary>A leftover a burn-up failed with is passed over this long.</summary>
        private const double BurnRetry = 300.0;

        private static readonly Dictionary<Item, double> burnTried = new Dictionary<Item, double>();
        private static readonly Dictionary<Item, double> relievedAt = new Dictionary<Item, double>();
        private static readonly Dictionary<Item, double> nextBurnUp = new Dictionary<Item, double>();

        private static void ResetBurnUp()
        {
            burnTried.Clear();
            relievedAt.Clear();
            nextBurnUp.Clear();
        }

        /// <summary>
        /// A leftover rod: with &lt;ReactorFuel leftovers&gt;, one a reactor may be fed from (loose at home or in one of our
        /// bots' pockets, fuel left) with less than "fresh" left; otherwise 2.20.6/phase A's: loose aboard, above its recycle
        /// line and below what a swap loads.
        /// </summary>
        internal static bool IsLeftover(Item i)
        {
            if (Settings.Leftovers) { return Loadable(i, null) && i.ConditionPercentage < Settings.Fresh; }
            return !i.Removed && !i.Illegitimate && i.HasTag(FuelTag) && i.ConditionPercentage > SpentAt(i.Prefab) && i.ConditionPercentage < Math.Min(Settings.Fresh, UseUpFrom) &&
                WorldState.IsCrewSub(i.Submarine) && i.Container?.GetComponent<Reactor>() == null && i.GetRootInventoryOwner() is not Character;
        }

        /// <summary>
        /// A leftover may go into this reactor now (on plain values): the setting, automatic control with the balance on
        /// and no signal control, its rods carrying the load with no extra among them yet, a free slot, the rods burning,
        /// not hot, and not just relieved.
        /// </summary>
        internal static bool BurnUpWanted(bool enabled, bool autoTemp, bool balance, bool signals, bool restCarries, bool extraAlready, bool freeSlot, bool burning, bool hot, bool recentlyRelieved) =>
            enabled && autoTemp && balance && !signals && restCarries && !extraAlready && freeSlot && burning && !hot && !recentlyRelieved;

        /// <summary>For the smoke check and the log: why this reactor takes no leftover now (null: it may).</summary>
        internal static string BurnUpWhyNot(Item reactorItem, Item rod)
        {
            if (reactorItem?.GetComponent<Reactor>() is not Reactor reactor || reactorItem.GetComponent<ItemContainer>() is not ItemContainer container) { return "不是反應爐"; }
            watches.TryGetValue(reactorItem, out var watch);
            var rods = LiveRods(container).ToList();
            float needed = watch != null ? Needed(watch) : NeededNow(reactor);
            var burn = watch != null ? BurnOf(watch, Math.Max(rods.Count, 1)) : new RodBurn(0f, 0f, false);
            // The rods carry the load for the lead time (2.20.7, burndown), or just now (2.20.6).
            float carry = Settings.BurnDown ? LastingHeat(container, rods, burn) : rods.Sum(i => Heat(container, i));
            // Burning: 2.20.7's measured rate, or (2.21.0 fixes) vanilla's own condition read now.
            bool burning = watch != null && (Fixes ? Burning(watch) : watch.Rate > 0f);
            bool extra = Settings.Leftovers && Surplus(container, needed).Count > 0;
            bool relieved = relievedAt.TryGetValue(reactorItem, out double at) && Timing.TotalTime - at < AfterRelieve;
            bool free = rod != null && container.CanBeContained(rod) && (Settings.Leftovers ? Room(container) : container.Inventory.CanBePut(rod));
            bool operated = OperatedByBot(reactorItem);
            if (BurnUpWanted(Settings.BurnUp, reactor.AutoTemp, Settings.Balance, reactor.CurrentlyControlledBySignals || operated, rods.Count > 0 && carry >= needed, extra, free,
                burning, reactor.Temperature > CoolAbove, relieved)) { return null; }
            return !Settings.BurnUp ? "burnup 關閉" : !reactor.AutoTemp ? "手動控制（只一換一）" : !Settings.Balance ? "balance 關閉" : reactor.CurrentlyControlledBySignals ? "訊號控制中"
                : operated ? "有人在操作反應爐（原版會把多的拿掉）"
                : rods.Count == 0 || carry < needed ? $"燃料量 {carry:0} 撐不住負載 {needed:0}" : extra ? "已經多放了一根在燒" : !free ? "沒有空槽" : !burning ? "燃料棒沒在燒"
                : reactor.Temperature > CoolAbove ? $"溫度 {reactor.Temperature:0} 偏高" : "剛拿掉過多的燃料棒";
        }

        /// <summary>
        /// From <see cref="Check"/> when no swap is due, every <see cref="BurnUpEvery"/> seconds in peace: a leftover rod goes
        /// into this reactor (the most used first, by the bot carrying it or a free one), else a burnt-out rod comes out.
        /// </summary>
        private static void TryChores(Submarine mainSub, Watch watch, double now)
        {
            if ((!Settings.BurnUp && !Settings.PutAway) || WorldState.InCombat || DamageControl.Active || PlayerHere(watch.Item)) { return; }
            // 2.21.0: a reactor a warden holds gets no rod job (the warden swaps; the burnt-out rod comes out with its swap).
            if (WardenHolds(watch.Item)) { return; }
            if (nextBurnUp.TryGetValue(watch.Item, out double next) && now < next) { return; }
            nextBurnUp[watch.Item] = now + BurnUpEvery;
            if (Settings.BurnUp && TryBurnUp(mainSub, watch, now)) { return; }
            TryClear(mainSub, watch, now);
        }

        private static bool TryBurnUp(Submarine mainSub, Watch watch, double now)
        {
            var leftovers = Item.ItemList.Where(i => IsLeftover(i) && watch.Container.CanBeContained(i) && (!Settings.Leftovers || RodPlace(i) == HomePlace.Sub) &&
                    !(burnTried.TryGetValue(i, out double until) && now < until) && !IsStaged(i))
                .OrderBy(i => Settings.Leftovers ? i.ConditionPercentage : 0f).ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, watch.Item.WorldPosition)).ToList();
            if (leftovers.Count == 0 || BurnUpWhyNot(watch.Item, leftovers[0]) != null) { return false; }
            foreach (var rod in leftovers.Take(4))
            {
                // A leftover in a bot's pocket goes in by that bot, if it is free; nobody takes it out of another's.
                var bot = rod.GetRootInventoryOwner() is Character holder
                    ? (MayHelp(mainSub, watch, holder, BurnUpPriority) ? holder : null)
                    : PickBot(mainSub, watch, rod, BurnUpPriority);
                if (bot == null || !rod.IsInteractable(bot) || Armory.IsLocked(rod, bot)) { continue; }
                burnTried[rod] = now + BurnRetry;
                var (left, fresh) = CountPool();
                float total = Total(watch.Container);
                Start(watch, bot, RodJob.BurnUp, rod, null, null, now,
                    $"燃料棒（{total:0}）撐得住負載 → {bot.Name} 把剩 {rod.ConditionPercentage:0}% 的 {rod.Name}{(rod.GetRootInventoryOwner() == bot ? "（身上的）" : "")} 加進去燒完" +
                    $"（先用最少的；{left} 根剩的待用完、新的 {fresh} 根；自動控制會調低分裂率，發熱不變）");
                return true;
            }
            return false;
        }

        /// <summary>A burnt-out rod in the reactor comes out by a free bot (2.20.7, &lt;ReactorFuel putaway&gt;): it goes to the empties.</summary>
        private static void TryClear(Submarine mainSub, Watch watch, double now)
        {
            if (!Settings.PutAway) { return; }
            var dead = Rods(watch.Container).Where(i => i.Condition <= 0f).ToList();
            if (dead.Count == 0) { return; }
            var bot = PickBot(mainSub, watch, dead[0], BurnUpPriority);
            if (bot == null) { return; }
            Start(watch, bot, RodJob.Clear, null, null, null, now,
                $"裡面有 {dead.Count} 根燒完的 {string.Join("、", dead.Select(r => r.Name).Distinct())}（0%）→ {bot.Name} 去拿出來交給回收");
        }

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

        /// <summary>The surplus was taken out of this reactor now (no leftover goes in for a while).</summary>
        private static void NoteRelieved(Item reactorItem, double now) => relievedAt[reactorItem] = now;
    }
}
