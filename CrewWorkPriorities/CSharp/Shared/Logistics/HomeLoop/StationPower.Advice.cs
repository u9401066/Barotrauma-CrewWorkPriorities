// 2.23.0 K1 (SPEC-2.23.0 §1): what would put the station's power right, in words. What can be bought is read from the content's
// catalogs (HomeCatalog; an adapter fills it): the sources it sells, their price with their materials', their research and
// their limits; the cheapest set that covers the shortage (PowerBook.Cheapest). Without a catalog: the shortage and what could
// be switched off. Advice only: nothing is bought, wired or switched here.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The station power's words: what is the matter, and what fixes it.</summary>
    internal static partial class StationPower
    {
        /// <summary>The most devices named that could be switched off.</summary>
        private const int MostOptional = 2;

        /// <summary>What a catalog source gives, once worked out per prefab (0: no source).</summary>
        private static readonly Dictionary<ItemPrefab, float> outputs = new Dictionary<ItemPrefab, float>();

        /// <summary>What is the matter with <paramref name="s"/>, with its numbers ("" when nothing is).</summary>
        private static string Trouble(PowerSystem s, double now)
        {
            var f = s.Facts;
            string numbers = $"能供 {Kw(f.Running)}、用電 {Kw(f.Load)} kW{(f.Recharge > 1f ? $"（電池充電另外要 {Kw(f.Recharge)}）" : "")}";
            switch (s.Verdict)
            {
                case PowerVerdict.Undersized:
                    string idle = s.Dry.Count > 0 ? $"，{Names(s.Dry)}還沒有燃料" : s.Down.Count > 0 ? $"，{Names(s.Down)}停著" : "";
                    float minutes = PowerBook.BatteryMinutes(f);
                    string battery = f.Stored > 1f && minutes >= 1f ? $"，電池還能撐約 {minutes:0} 分鐘" : "";
                    return $"用電：供電不夠，{numbers}，全部開著也差 {Kw(s.ShortKw)} kW{idle}{battery}";
                case PowerVerdict.NoFuel:
                    var fuel = Refuel.Brief(oxygen: false, now);
                    return $"用電：{Names(s.Dry)}沒有燃料，{numbers}{(fuel.Machines > 0 ? $"，哨站備用{fuel.Name} {fuel.Spares}" : "")}";
                case PowerVerdict.Broken:
                    var down = s.Down[0];
                    return $"用電：{Names(s.Down)}{(down.Condition <= 0f ? "壞了" : down.GetComponent<Reactor>() != null ? "關著" : "有燃料但沒在發電（房間沒有氧氣、泡水，或被關掉）")}，{numbers}";
                case PowerVerdict.Unwired:
                    return s.Cut ? $"用電：{Names(s.Loads.ToList())}那一路沒有接到任何電源，要用電 {Kw(f.Load)} kW" : $"用電：{Names(s.Loose)}沒有接電線，{numbers}";
                case PowerVerdict.RechargeHeavy:
                    return $"用電：設備夠用，加上電池充電就不夠，{numbers}";
                default:
                    return "";
            }
        }

        /// <summary>What fixes it, and who does ("" nothing to add).</summary>
        private static (string Words, HouseBy By) Remedy(PowerSystem s, double now)
        {
            switch (s.Verdict)
            {
                case PowerVerdict.Undersized:
                    return (Buy(s), HouseBy.Player);
                case PowerVerdict.NoFuel:
                    if (s.Dry.All(i => i.GetComponent<Reactor>() != null)) { return ("反應爐要放燃料棒", DamageControl.FuelAboard ? HouseBy.Queued : HouseBy.Player); }
                    var fuel = Refuel.Brief(oxygen: false, now);
                    if (fuel.Hand != null) { return ($"{fuel.Hand.Name} 去換了", HouseBy.Crew); }
                    return fuel.Machines > 0 && fuel.Spare ? ("等著換", HouseBy.Queued) : ($"沒有能換的，買或做{fuel.Name}放進哨站的櫃子", HouseBy.Player);
                case PowerVerdict.Broken:
                    var down = s.Down[0];
                    if (down.Condition > 0f && down.GetComponent<Reactor>() is Reactor reactor)
                    {
                        return ReactorOwner.On && !reactor.LastUserWasPlayer ? ("管反應爐的人會打開", HouseBy.Queued) : ("把反應爐打開", HouseBy.Player);
                    }
                    if (down.Condition > 0f) { return ("去看那個房間的空氣和水，還有它的接線", HouseBy.Player); }
                    var hand = Household.HandAt<AIObjectiveRepairItem>(o => o.Item == down);
                    return hand != null ? ($"{hand.Name} 在修", HouseBy.Crew) : ("等著修", HouseBy.Queued);
                case PowerVerdict.Unwired:
                    return (s.Cut ? "從那一路的接線盒接一條電線到發電機那一路" : "從它的電源接頭接一條電線到最近的接線盒", HouseBy.Player);
                case PowerVerdict.RechargeHeavy:
                    return ($"把電池的充電率調到合計 {Kw(Math.Max(0f, s.Facts.Running - s.Facts.Load))} kW 以下", HouseBy.Player);
                default:
                    return ("", HouseBy.Queued);
            }
        }

        /// <summary>A shortage: the cheapest sources to buy (or the research that keeps them back), then what could be switched off.</summary>
        private static string Buy(PowerSystem s)
        {
            string off = SwitchOff(s);
            var sources = HomeCatalog.Offers.Where(o => OutputOf(o.Item) > 0f).ToList();
            string buy = Cheapest(sources.Where(o => HomeCatalog.Researched(o.Research)).ToList(), s.ShortKw);
            if (buy.Length == 0)
            {
                var later = sources.Where(o => !HomeCatalog.Researched(o.Research)).ToList();
                string next = Cheapest(later, s.ShortKw);
                if (next.Length > 0)
                {
                    var need = later.Where(o => next.Contains(o.Item.Name.Value, StringComparison.Ordinal)).Select(o => HomeCatalog.ResearchName(o.Research)).Distinct();
                    buy = $"要先研究 {string.Join("、", need)}，才能裝 {next}";
                }
            }
            else { buy = $"可以裝 {buy}，從設備目錄買"; }
            if (buy.Length == 0) { return off.Length > 0 ? $"先關掉 {off}" : "要加發電設備"; }
            return off.Length > 0 ? $"{buy}；或先關掉 {off}" : buy;
        }

        /// <summary>The cheapest set of these offers that covers <paramref name="shortKw"/>, in words ("" none does).</summary>
        private static string Cheapest(List<HomeOffer> offers, float shortKw)
        {
            if (offers.Count == 0) { return ""; }
            var counts = PowerBook.Cheapest(offers.Select(o => new PowerOption(OutputOf(o.Item), Price(o), Room(o))).ToList(), shortKw);
            if (counts == null) { return ""; }
            var words = new List<string>();
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] <= 0) { continue; }
                var (offer, n) = (offers[i], counts[i]);
                var parts = new List<string>();
                if (offer.Cost > 0) { parts.Add($"{offer.Cost * n} 馬克"); }
                parts.AddRange(offer.Materials.Where(m => m.Amount > 0).Select(m => $"{MaterialName(m.What)} ×{m.Amount * n}"));
                words.Add($"{offer.Item.Name} ×{n}（{Kw(OutputOf(offer.Item) * n)} kW{(parts.Count > 0 ? $"，{string.Join("、", parts)}" : "")}）");
            }
            return string.Join("、", words);
        }

        /// <summary>Marks for one, its materials at their base price included (APPROX: what is already in stock isn't taken off).</summary>
        private static float Price(HomeOffer offer)
        {
            float price = offer.Cost;
            foreach (var (what, amount) in offer.Materials)
            {
                if (ItemPrefab.Prefabs.TryGet(what, out ItemPrefab item) && item.DefaultPrice != null) { price += item.DefaultPrice.Price * amount; }
            }
            return price;
        }

        /// <summary>How many more of it our station may have (APPROX: a limit per module is taken as room for one module's worth more).</summary>
        private static int Room(HomeOffer offer)
        {
            if (offer.MaxPerOutpost < 0) { return offer.MaxPerModule > 0 ? offer.MaxPerModule : 20; }
            int have = ItemScan.ByPrefab(offer.Item.Identifier).Count(i => !i.Removed && i.Submarine == HomeScope.Station);
            return Math.Max(0, offer.MaxPerOutpost - have);
        }

        /// <summary>A material's name (an item, else the tag as written).</summary>
        private static string MaterialName(Identifier what) => ItemPrefab.Prefabs.TryGet(what, out ItemPrefab item) ? item.Name.Value : what.Value;

        /// <summary>
        /// What one of this prefab gives (kW), from its definition: a reactor's maximum output, or a power container that
        /// doesn't recharge and takes fuel; batteries give nothing of their own.
        /// </summary>
        private static float OutputOf(ItemPrefab prefab)
        {
            if (outputs.TryGetValue(prefab, out float kw)) { return kw; }
            kw = 0f;
            var element = prefab.ConfigElement;
            if (element?.GetChildElement("reactor") is ContentXElement reactor) { kw = reactor.GetAttributeFloat("maxpoweroutput", 0f); }
            else if (element?.GetChildElement("powercontainer") is ContentXElement container && element.GetChildElement("itemcontainer") != null &&
                container.GetAttributeFloat("maxrechargespeed", 10f) <= 0f)
            {
                kw = container.GetAttributeFloat("maxoutput", 0f);
            }
            outputs[prefab] = kw;
            return kw;
        }

        /// <summary>The biggest loads that keep nobody alive: "製作機（300 kW）、培育燈 ×2（1000 kW）" ("" none worth it).</summary>
        private static string SwitchOff(PowerSystem s) =>
            string.Join("、", s.Optional.Where(p => p.Value.Kw >= 20f).OrderByDescending(p => p.Value.Kw).Take(MostOptional)
                .Select(p => $"{p.Key}{(p.Value.Count > 1 ? $" ×{p.Value.Count}" : "")}（{Kw(p.Value.Kw)} kW）"));

        /// <summary>The first item with its room, and how many more.</summary>
        private static string Names(List<Item> items) =>
            items.Count == 0 ? "" : $"{items[0].Name}（{Awareness.RoomName(items[0].CurrentHull)}）{(items.Count > 1 ? $"等 {items.Count} 台" : "")}";

        /// <summary>Whole kW.</summary>
        private static string Kw(float kw) => kw.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
    }
}
