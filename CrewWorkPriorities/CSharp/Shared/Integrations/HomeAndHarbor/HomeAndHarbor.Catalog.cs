// 2.23.0 K1 (SPEC-2.23.0 §1): the DLC's device catalog, read from the content itself: the ItemCatalog element of the catalog
// items, and the CatalogItem elements of items that put themselves into one (other mods' items too). Whether a research is
// finished is asked of the DLC's research manager by reflection (Ref R210, Ref R211). Nothing is referenced or copied.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K1): Home &amp; Harbor's catalogs as <see cref="HomeCatalog"/> offers.</summary>
    internal sealed partial class HomeAndHarbor
    {
        /// <summary>The catalog component's element, and the element of one offer (in a category of it, or on the item itself).</summary>
        private const string CatalogElement = "ItemCatalog", OfferElement = "CatalogItem";
        /// <summary>The research manager's type.</summary>
        private const string ResearchType = "HomeAndHarbor.ResearchManager";

        /// <summary>The research manager's "is it finished" and "which one is this campaign's" (looked up once; null: not found).</summary>
        private static MethodInfo isFinished, managerOf;
        /// <summary>The research manager's type was looked for.</summary>
        private static bool researchLooked;

        /// <summary>Declares the catalog's reader, the research question and the research names (texts "TechnologyName.&lt;id&gt;").</summary>
        private static void DeclareCatalog() => HomeCatalog.Declare(ReadCatalogs, ResearchDone, ResearchText);

        /// <summary>
        /// Every offer of every catalog item: the categories' own, then the ones items define for a catalog they name (by its
        /// identifier or one of its tags), which replace the catalog's own offer of the same item, as the DLC does.
        /// </summary>
        private static List<HomeOffer> ReadCatalogs()
        {
            var offers = new Dictionary<ItemPrefab, HomeOffer>();
            var catalogs = new List<ItemPrefab>();
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                var catalog = prefab.ConfigElement?.GetChildElement(CatalogElement);
                if (catalog == null) { continue; }
                catalogs.Add(prefab);
                foreach (var category in catalog.Elements())
                {
                    foreach (var element in category.GetChildElements(OfferElement))
                    {
                        if (ItemPrefab.Prefabs.TryGet(element.GetAttributeIdentifier("identifier", Identifier.Empty), out ItemPrefab item)) { offers[item] = OfferOf(item, element); }
                    }
                }
            }
            if (catalogs.Count == 0) { return new List<HomeOffer>(); }
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                if (prefab.ConfigElement == null) { continue; }
                foreach (var element in prefab.ConfigElement.GetChildElements(OfferElement))
                {
                    var into = element.GetAttributeIdentifierArray("catalog", Array.Empty<Identifier>());
                    if (into.Any(id => catalogs.Any(c => c.Identifier == id || c.Tags.Contains(id)))) { offers[prefab] = OfferOf(prefab, element); }
                }
            }
            return offers.Values.OrderBy(o => o.Item.Identifier.Value, StringComparer.Ordinal).ToList();
        }

        /// <summary>One offer element's price, materials, research and limits (the attribute names of the DLC's own file).</summary>
        private static HomeOffer OfferOf(ItemPrefab item, ContentXElement element)
        {
            int perOutpost = element.GetAttributeInt("maxperoutpost", -1);
            var offer = new HomeOffer
            {
                Item = item,
                Cost = element.GetAttributeInt("cost", 0),
                MaxPerOutpost = perOutpost,
                MaxPerModule = element.GetAttributeInt("maxpermodule", perOutpost),
            };
            foreach (var child in element.Elements())
            {
                switch (child.Name.ToString().ToLowerInvariant())
                {
                    case "resourcecost":
                    case "requireditem":
                        foreach (var what in child.GetAttributeIdentifierArray("item", Array.Empty<Identifier>()).Take(1))
                        {
                            offer.Materials.Add((what, child.GetAttributeInt("amount", 0)));
                        }
                        break;
                    case "requiredresearch":
                        offer.Research = child.GetAttributeIdentifier("identifier", Identifier.Empty);
                        break;
                }
            }
            return offer;
        }

        /// <summary>The campaign finished this research; true outside a campaign or when the DLC's manager isn't found (as the DLC answers).</summary>
        private static bool ResearchDone(Identifier research)
        {
            if (!researchLooked)
            {
                researchLooked = true;
                const BindingFlags open = BindingFlags.Public | BindingFlags.NonPublic;
                var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(ResearchType)).FirstOrDefault(t => t != null);
                managerOf = type?.GetMethod("TryGetResearchManagerForCampaign", open | BindingFlags.Static);
                isFinished = type?.GetMethod("IsFinished", open | BindingFlags.Instance, null, new[] { typeof(Identifier) }, null);
                if (managerOf == null || isFinished == null) { Log.Problem(LogArea.Report, "[CWP 整合] Home & Harbor：找不到研究紀錄（版本不同？），哨站用電的購買建議不檢查研究"); }
            }
            var campaign = GameMain.GameSession?.Campaign;
            if (campaign == null || managerOf == null || isFinished == null) { return true; }
            var args = new object[] { campaign, null };
            return managerOf.Invoke(null, args) is not true || args[1] == null || isFinished.Invoke(args[1], new object[] { research }) is true;
        }

        /// <summary>The research's name as the DLC shows it.</summary>
        private static string ResearchText(Identifier research) => TextManager.Get($"TechnologyName.{research}").Fallback(research.Value).Value;
    }
}
