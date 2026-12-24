// 2.26.2 (docs/design/2.23-STATION.md §7, Ref R271): what the DLC's station needs, for HomeNeeds. Facts read from its content and its
// server assembly, names and numbers only, nothing referenced or copied:
// - OutpostModulePrefabs.xml: a module's <ResourceCost item="…"> (the crates "constructionmaterials" and "computersystems", and plain
//   items); its files are of the content type PurchasableOutpostModulesFile, other mods' too. The device catalog's costs count as well;
// - Resources.xml, resource "food": raw plants and fish 1 unit, basic and cooked food 2, a third of the population eaten per world
//   step, only while nobody visits;
// - Workstations.xml: ItemsRequiredForResourceGeneration="plasmacutter;deepdiving": the miner, the fisher and the diver bring
//   nothing in while no such thing lies in the outpost;
// - ItemExtensions.xml: a machine's <ProducedResource> with a negative amount ("ethanol" -1 on the ethanol generator, "reactorfuel" -0.2 on
//   a reactor) is what a world step without a visit takes from it; no machine loses oxygen;
// - PersistentOutpostData.WorldStepsSinceLastVisit: set when the outpost is loaded.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>2.26.2: the station's needs as <see cref="HomeNeeds"/> facts.</summary>
    internal sealed partial class HomeAndHarbor
    {
        /// <summary>The content type of the module files, and a cost's element.</summary>
        private const string ModuleFile = "PurchasableOutpostModulesFile", CostElement = "ResourceCost";
        /// <summary>The station's saved state, the reader of a location's, and the steps in it.</summary>
        private const string DataType = "HomeAndHarbor.PersistentOutpostData", DataReader = "GetPersistentOutpostData", StepsProperty = "WorldStepsSinceLastVisit";
        /// <summary>The location type of an outpost the players own.</summary>
        private static readonly Identifier PlayerOutpost = "playeroutpost".ToIdentifier();

        /// <summary>Declares the needs (with the DLC enabled).</summary>
        private static void DeclareNeeds() => HomeNeeds.Declare(ModuleCosts, StepsAlone, "ItemsRequiredForResourceGeneration", "ProducedResource",
            "rawplantitem", "rawfishitem", "basicfooditem", "cookedplantitem", "cookedfishitem");

        /// <summary>What modules and catalog devices cost: identifiers or tags.</summary>
        private static IEnumerable<Identifier> ModuleCosts()
        {
            foreach (var offer in HomeCatalog.Offers) { foreach (var (what, _) in offer.Materials) { yield return what; } }
            foreach (var file in ContentPackageManager.EnabledPackages.All.SelectMany(p => p.Files).Where(f => f.GetType().Name == ModuleFile))
            {
                var root = XMLExtensions.TryLoadXml(file.Path)?.Root;
                if (root == null) { continue; }
                foreach (var cost in root.Descendants().Where(e => e.Name.LocalName.Equals(CostElement, StringComparison.OrdinalIgnoreCase)))
                {
                    foreach (var what in cost.GetAttributeIdentifierArray("item", Array.Empty<Identifier>())) { yield return what; }
                }
            }
        }

        /// <summary>World steps between the last visit to the players' outpost and this one (null: not at one, or the DLC's member changed).</summary>
        private static int? StepsAlone()
        {
            var map = GameMain.GameSession?.Campaign?.Map;
            var here = map?.CurrentLocation?.Type?.Identifier == PlayerOutpost ? map.CurrentLocation : map?.SelectedLocation?.Type?.Identifier == PlayerOutpost ? map.SelectedLocation : null;
            if (here == null) { return null; }
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(DataType)).LastOrDefault(t => t != null);
            var data = type?.GetMethod(DataReader, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(Location) }, null)?.Invoke(null, new object[] { here });
            return data != null && type.GetProperty(StepsProperty)?.GetValue(data) is int steps ? steps : null;
        }
    }
}
