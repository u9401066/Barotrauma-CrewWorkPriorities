// 2.23.0 K1 (SPEC-2.23.0 §1): what can be bought against a shortage at our station, read from the content's catalogs (HomeCatalog;
// an adapter fills it): the sources it sells, their price with their materials', their research and their limits; the cheapest
// set that covers the shortage (PowerBook.Cheapest). Without a catalog: what could be switched off. Nothing is bought here.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The station power's shopping advice.</summary>
    internal static partial class StationPower
    {
        /// <summary>The most devices named that could be switched off.</summary>
        private const int MostOptional = 2;

        /// <summary>What a catalog source gives, once worked out per prefab (0: no source).</summary>
        private static readonly Dictionary<ItemPrefab, float> outputs = new Dictionary<ItemPrefab, float>();

        /// <summary>A shortage: the cheapest sources to buy (or the research that keeps them back), then what could be switched off.</summary>
        private static Worded Buy(PowerSystem s)
        {
            var off = SwitchOff(s);
            var sources = HomeCatalog.Offers.Where(o => OutputOf(o.Item) > 0f).ToList();
            var set = Cheapest(sources.Where(o => HomeCatalog.Researched(o.Research)).ToList(), s.ShortKw, out _);
            Worded buy = set.IsEmpty ? default : Worded.Line("house.pw.buy", "可以裝 [set]，從設備目錄買", ("set", set));
            if (set.IsEmpty)
            {
                var next = Cheapest(sources.Where(o => !HomeCatalog.Researched(o.Research)).ToList(), s.ShortKw, out var chosen);
                if (!next.IsEmpty)
                {
                    var need = Worded.Join("、", ", ", chosen.Select(o => HomeCatalog.ResearchName(o.Research)).Distinct().Select(n => (Worded)n));
                    buy = Worded.Line("house.pw.research", "要先研究 [research]，才能裝 [set]", ("research", need), ("set", next));
                }
            }
            if (off.IsEmpty) { return buy.IsEmpty ? Worded.Line("house.pw.needmore", "要加發電設備") : buy; }
            var switchOff = Worded.Line("house.pw.off", "先關掉 [off]", ("off", off));
            return buy.IsEmpty ? switchOff : Worded.Line("house.pw.or", "[a]，或[b]", ("a", buy), ("b", switchOff));
        }

        /// <summary>The cheapest set of these offers that covers <paramref name="shortKw"/>, in words (empty: none does), and the offers in it.</summary>
        private static Worded Cheapest(List<HomeOffer> offers, float shortKw, out List<HomeOffer> chosen)
        {
            chosen = new List<HomeOffer>();
            if (offers.Count == 0) { return default; }
            var counts = PowerBook.Cheapest(offers.Select(o => new PowerOption(OutputOf(o.Item), Price(o), Room(o))).ToList(), shortKw);
            if (counts == null) { return default; }
            var words = new List<Worded>();
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] <= 0) { continue; }
                var (offer, n) = (offers[i], counts[i]);
                chosen.Add(offer);
                var price = new List<Worded> { $"{Kw(OutputOf(offer.Item) * n)} kW" };
                if (offer.Cost > 0) { price.Add(Worded.Line("house.pw.marks", "[n] 馬克", ("n", $"{offer.Cost * n}"))); }
                price.AddRange(offer.Materials.Where(m => m.Amount > 0).Select(m => (Worded)$"{MaterialName(m.What)} ×{m.Amount * n}"));
                words.Add(Worded.Line("house.pw.item", "[item] ×[n]（[price]）", ("item", offer.Item.Name.Value), ("n", $"{n}"), ("price", Worded.Join("、", ", ", price))));
            }
            return Worded.Join("、", ", ", words);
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

        /// <summary>The biggest loads that keep nobody alive: "製作機（300 kW）、培育燈 ×2（1000 kW）" (empty: none worth it).</summary>
        private static Worded SwitchOff(PowerSystem s) =>
            Worded.Join("、", ", ", s.Optional.Where(p => p.Value.Kw >= 20f).OrderByDescending(p => p.Value.Kw).Take(MostOptional)
                .Select(p => (Worded)$"{p.Key}{(p.Value.Count > 1 ? $" ×{p.Value.Count}" : "")} ({Kw(p.Value.Kw)} kW)"));
    }
}
