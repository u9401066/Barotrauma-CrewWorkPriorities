// 2.26.2 (docs/design/2.23-STATION.md §7): what a home station needs by the content that adds it. Its adapter fills it in
// (Integrations/HomeAndHarbor); the balance of stocks only asks here. Empty: nobody eats, no crate belongs to a module, no
// workstation asks for gear, and nobody knows how long the station was alone.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What feeds the station's people, what its modules are built from, what its workstations ask for, and how long it was alone.</summary>
    internal static class HomeNeeds
    {
        /// <summary>The adapter's reader of the module costs (identifiers or tags).</summary>
        private static Func<IEnumerable<Identifier>> readCosts;
        /// <summary>The adapter's answer: world steps since the last visit (null: unknown).</summary>
        private static Func<int?> readSteps;
        /// <summary>The attribute of a workstation's element that lists what must be in the station for it.</summary>
        private static string gearAttribute;
        /// <summary>The element of a machine's definition that says what a world step makes of it, or takes (a negative amount).</summary>
        private static string usesElement;
        /// <summary>Each prefab's use per step once worked out.</summary>
        private static readonly Dictionary<ItemPrefab, float> alone = new Dictionary<ItemPrefab, float>();
        /// <summary>The tags of what the station's people eat.</summary>
        private static readonly HashSet<Identifier> foodTags = new HashSet<Identifier>();
        /// <summary>What modules cost, once read.</summary>
        private static HashSet<Identifier> costs;
        /// <summary>Each prefab's crate answer once worked out.</summary>
        private static readonly Dictionary<ItemPrefab, bool> crates = new Dictionary<ItemPrefab, bool>();
        /// <summary>The crate tag (vanilla's).</summary>
        private static readonly Identifier CrateTag = "crate".ToIdentifier();

        /// <summary>Declares everything at once (the adapter, once per load).</summary>
        internal static void Declare(Func<IEnumerable<Identifier>> moduleCosts, Func<int?> stepsAlone, string gear, string uses, params string[] foods)
        {
            Clear();
            readCosts = moduleCosts;
            readSteps = stepsAlone;
            gearAttribute = gear;
            usesElement = uses;
            foreach (string tag in foods) { foodTags.Add(tag.ToIdentifier()); }
        }

        /// <summary>The station's people eat it.</summary>
        internal static bool Feeds(ItemPrefab prefab)
        {
            if (prefab == null || foodTags.Count == 0) { return false; }
            foreach (var tag in foodTags) { if (prefab.Tags.Contains(tag)) { return true; } }
            return false;
        }

        /// <summary>A crate a new module (or device) of the station is built from: named by a cost, by identifier or tag, and carried as a crate.</summary>
        internal static bool IsModuleCrate(ItemPrefab prefab)
        {
            if (prefab == null || readCosts == null || !prefab.Tags.Contains(CrateTag)) { return false; }
            if (crates.TryGetValue(prefab, out bool crate)) { return crate; }
            if (costs == null)
            {
                costs = new HashSet<Identifier>();
                try { costs.UnionWith(readCosts()); }
                catch (Exception e) { ModLog.Error("HomeNeeds.IsModuleCrate", e); }
            }
            crate = costs.Contains(prefab.Identifier);
            foreach (var tag in prefab.Tags) { crate |= tag != CrateTag && costs.Contains(tag); }
            return crates[prefab] = crate;
        }

        /// <summary>What must lie in the station for this workstation to work, by identifier or tag (its definition says so).</summary>
        internal static IEnumerable<Identifier> AsksFor(ItemPrefab workstation)
        {
            var root = string.IsNullOrEmpty(gearAttribute) ? null : workstation?.ConfigElement;
            if (root == null) { yield break; }
            foreach (var element in root.Elements())
            {
                foreach (string asked in element.GetAttributeString(gearAttribute, "").Split(';')) { if (asked.Trim().Length > 0) { yield return asked.Trim().ToIdentifier(); } }
            }
        }

        /// <summary>
        /// 2.27.0: units a machine uses up in a world step while nobody visits the station, by its own definition and what content packages
        /// add to it (vanilla's item extensions); 0: none.
        /// </summary>
        internal static float UsesAlone(ItemPrefab machine)
        {
            if (machine == null || string.IsNullOrEmpty(usesElement)) { return 0f; }
            if (alone.TryGetValue(machine, out float known)) { return known; }
            float units = 0f;
            void Add(ContentXElement element)
            {
                if (element.Name.LocalName.Equals(usesElement, StringComparison.OrdinalIgnoreCase)) { units += Math.Max(0f, -element.GetAttributeFloat("amount", 0f)); }
                foreach (var inside in element.Elements()) { Add(inside); }
            }
            if (machine.ConfigElement != null) { Add(machine.ConfigElement); }
            foreach (var element in ItemExtensionPrefab.GetComponentElements(machine.Identifier, machine.Tags.OrderBy(t => t.Value))) { Add(element); }
            return alone[machine] = units;
        }

        /// <summary>World steps the station was alone before this visit (null: unknown).</summary>
        internal static int? StepsAlone()
        {
            try { return readSteps?.Invoke(); }
            catch (Exception e)
            {
                ModLog.Error("HomeNeeds.StepsAlone", e);
                readSteps = null;
                return null;
            }
        }

        /// <summary>Forgets every declaration and every cached answer.</summary>
        internal static void Clear()
        {
            readCosts = null;
            readSteps = null;
            gearAttribute = usesElement = null;
            alone.Clear();
            costs = null;
            foodTags.Clear();
            crates.Clear();
        }
    }
}
