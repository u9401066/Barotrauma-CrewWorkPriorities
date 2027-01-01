using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What is aboard: how much of it the others need, what ran out, and whether there is any left to fetch.</summary>
    internal static partial class Loadout
    {
        private const double StockInterval = 10.0;
        private const double ShortNoteInterval = 300.0;

        private sealed class Stock
        {
            public double Until;
            public int Free;
            public int Lacking;
            public bool Short;
            public double Noted = double.NegativeInfinity;
        }

        private static Dictionary<CarryEntry, Stock> stocks => Mine.stocks;

        /// <summary>
        /// Supplies running short: with no more of an item left aboard than crewmates who have none, a bot that already
        /// carries one doesn't take more (the medic's spare bandages wait), so the last ones go round one each.
        /// </summary>
        private static bool LeaveForOthers(CarryEntry entry, double now)
        {
            if (!stocks.TryGetValue(entry, out var stock))
            {
                stock = new Stock();
                stocks[entry] = stock;
            }
            if (now >= stock.Until) { CountStock(entry, stock, now); }
            return stock.Short;
        }

        private static void CountStock(CarryEntry entry, Stock stock, double now)
        {
            long started = Perf.Begin();
            stock.Until = now + StockInterval + Spread(entry);
            stock.Free = 0;
            foreach (var item in Scan(entry, fill: false))
            {
                if (!entry.Matches(item) || HomeScope.NotOurs(item)) { continue; }
                var root = item.GetRootInventoryOwner();
                if (root is Character || !(WorldState.IsCrewSub(item.Submarine ?? root?.Submarine) || StationGives(item))) { continue; }
                stock.Free++;
            }
            Perf.End(PStock, started);
            stock.Lacking = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || Config.GetProfile(c) is not Profile profile) { continue; }
                if (CarryFor(c, profile).Any(e => WorldState.Holds(e.When) && e.SameNeed(entry) && CountCarried(c, e) == 0))
                {
                    stock.Lacking++;
                }
            }
            bool wasShort = stock.Short;
            stock.Short = stock.Lacking > 0 && stock.Free <= stock.Lacking;
            if (!stock.Short || wasShort || now < stock.Noted + ShortNoteInterval) { return; }
            stock.Noted = now;
            string left = stock.Free == 0 ? "船上已經沒有了（請補貨）" : $"船上只剩 {stock.Free} 件";
            Log.Problem(LogArea.Other, $"[CWP] 物資吃緊：{entry.Key} {left}，{stock.Lacking} 人還沒有 → 已有的人先不多拿", Color.Orange);
        }

        private const double SupplyInterval = 15.0;
        private const double AbsentNoteInterval = 600.0;

        private sealed class Supply
        {
            public double Until;
            /// <summary>One lies somewhere the crew may take it from.</summary>
            public bool Any;
            /// <summary>One lies aboard the sub (else <see cref="Any"/> is our station's, 2.26.2).</summary>
            public bool OnSub;
            public double Noted = double.NegativeInfinity;
        }

        private static Dictionary<(GearEntry entry, bool fill, Identifier tool), Supply> supplies => Mine.supplies;

        /// <summary>A "none aboard" answer older than this is stale: nobody went looking since (they got one another way).</summary>
        private const double MissingStaleAfter = 120.0;

        /// <summary>
        /// What a loadout asked for and is still nowhere aboard (for the readiness check): looked for within the last
        /// couple of minutes, still none spare right now, and some managed bot still lacks it. A bot that took its body
        /// armour off for a diving suit used to leave "no body armour aboard" on the list for the rest of the round.
        /// </summary>
        internal static List<string> MissingSupplies() => MissingSupplyKinds().Select(k => k.Label).Distinct().ToList();

        /// <summary>
        /// <see cref="MissingSupplies"/> with what counts as one of each (the kind, wherever it lies): the station's
        /// readiness line says which of them our own station holds (2.20.6).
        /// </summary>
        internal static List<(string Label, Func<Item, bool> Matches)> MissingSupplyKinds()
        {
            double now = GameClock.Now;
            var result = new List<(string, Func<Item, bool>)>();
            foreach (var pair in supplies)
            {
                var (entry, fill, type) = pair.Key;
                if (pair.Value.Any || pair.Value.Until <= 0 || now > pair.Value.Until + MissingStaleAfter) { continue; }
                if (!StillWanted(entry, fill, type, out var slot) || Scan(entry, fill).Any(i => Spare(entry, fill, i, slot))) { continue; }
                result.Add((fill ? Speech.Names(CompatibleFills(entry, slot)) : entry.Label, i => SpareKind(entry, fill, i, slot)));
            }
            return result;
        }

        /// <summary>Some managed bot at home (aboard, or in our station joined to the sub) still lacks this loadout entry (worn, carried or loaded into its tool).</summary>
        private static bool StillWanted(GearEntry entry, bool fill, Identifier type, out ItemContainer slot)
        {
            slot = null;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || !Config.IsManagedBot(c) || !AtHome(c) || c.Inventory == null) { continue; }
                var profile = Config.GetProfile(c);
                if (profile == null || !WorldState.Holds(entry.When)) { continue; }
                if (fill)
                {
                    if (!profile.Carry.Cast<GearEntry>().Concat(profile.Wear).Contains(entry)) { continue; }
                    foreach (var tool in c.Inventory.FindAllItems(entry.Matches, recursive: true))
                    {
                        if (tool.Prefab.Identifier == type && NeedsFill(entry, tool, out slot) && !CarriesFill(c, entry, slot)) { return true; }
                    }
                    continue;
                }
                if (entry is WearEntry wear)
                {
                    if (!profile.Wear.Contains(wear)) { continue; }
                    var worn = WornItem(c, wear);
                    if (!WearDone(c, wear, worn)) { return true; }
                    continue;
                }
                if (entry is CarryEntry carry && CarryFor(c, profile).Contains(carry) && CountCarried(c, carry) < carry.Count) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Something for the entry lies aboard outside anyone's hands (rechecked every 15 s). Otherwise bots don't search
        /// the sub for it, e.g. a gunner's helmet trip every minute on a sub that carries none. 2.26.2: what our station gives counts
        /// too; for <paramref name="who"/> only if that bot may go for it.
        /// </summary>
        internal static bool Aboard(GearEntry entry, bool fill, double now, Character who = null, ItemContainer slot = null)
        {
            // A fuel welder and an electric one may share a profile. The fuel aboard says nothing about battery stock.
            var key = (entry, fill, slot?.Item.Prefab.Identifier ?? default);
            if (!supplies.TryGetValue(key, out var supply))
            {
                supply = new Supply();
                supplies[key] = supply;
            }
            if (now >= supply.Until)
            {
                long started = Perf.Begin();
                supply.Until = now + SupplyInterval + Spread(entry);
                supply.OnSub = Scan(entry, fill).Any(i => Spare(entry, fill, i, slot));
                supply.Any = supply.OnSub || (HomeScope.Supplying && Scan(entry, fill).Any(i => SpareKind(entry, fill, i, slot) && StationGives(i)));
                Perf.End(PAboard, started);
            }
            if (!supply.Any && now >= supply.Noted + AbsentNoteInterval)
            {
                supply.Noted = now;
                string what = fill ? string.Join("/", CompatibleFills(entry, slot))
                    : entry is WearEntry w ? $"{w.Slot.ToString().ToLowerInvariant()}：{string.Join(",", entry.Items)}" : entry.Key;
                Log.Problem(LogArea.Other, $"[CWP] 船上沒有可用的 {what}（沒人拿著的）→ 先不去找，船上有了會自動拿", Color.Orange);
                Speech.Say(Speech.Anyone(), Talk.Chatter, Topic.Work, $"船上找不到能用的{(fill ? Speech.Names(CompatibleFills(entry, slot)) : entry.Label)}，有機會的話補一些上船。",
                    $"cwpnosupply{entry.Key}{fill}", 1800f, crew: true);
            }
            return supply.OnSub || (supply.Any && (who == null || HomeScope.Supplies(who)));
        }

        /// <summary>The last look (<see cref="Aboard"/>) found one aboard the sub itself.</summary>
        private static bool OnSub(GearEntry entry, bool fill, Item tool) =>
            supplies.TryGetValue((entry, fill, tool?.Prefab.Identifier ?? default), out var supply) && supply.OnSub;

        /// <summary>A spare for the entry aboard: one of its kind (<see cref="SpareKind"/>), outside anyone's hands, on a crew sub.</summary>
        private static bool Spare(GearEntry entry, bool fill, Item item, ItemContainer slot)
        {
            if (!SpareKind(entry, fill, item, slot)) { return false; }
            var root = item.GetRootInventoryOwner();
            return root is not Character && WorldState.IsCrewSub(item.Submarine ?? root?.Submarine);
        }

        /// <summary>The item would do for the entry, wherever it is: the right kind, usable, not illegitimate.</summary>
        private static bool SpareKind(GearEntry entry, bool fill, Item item, ItemContainer slot)
        {
            if (fill) { return FitsFill(item, slot, entry, FillFloor(entry)) && FreeSupply(item); }
            if (!entry.Matches(item) || item.Condition <= 0f || UnsafeLoad(item)) { return false; }
            if (entry is WearEntry wear && (!wear.FitsSlot(item) || Outfit.ReservedBy(item) != null)) { return false; }
            // A precious tool counts only when listed by its identifier.
            if (Precious.IsPrecious(item) && !entry.Items.Contains(item.Prefab.Identifier)) { return false; }
            return !HomeScope.NotOurs(item);
        }
    }
}
