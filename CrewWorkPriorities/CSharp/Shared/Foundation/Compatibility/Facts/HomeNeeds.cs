// 2.26.2 (docs/design/2.23-STATION.md §7): what a home station needs by the content that adds it. Its adapter fills it in
// (Integrations/HomeAndHarbor); the balance of stocks only asks here. Empty: nobody eats, no crate belongs to a module, no
// workstation asks for gear, and nobody knows how long the station was alone.
using Barotrauma;
using System;
using System.Collections.Generic;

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
        /// <summary>The tags of what the station's people eat.</summary>
        private static readonly HashSet<Identifier> foodTags = new HashSet<Identifier>();
        /// <summary>What modules cost, once read.</summary>
        private static HashSet<Identifier> costs;
        /// <summary>Each prefab's crate answer once worked out.</summary>
        private static readonly Dictionary<ItemPrefab, bool> crates = new Dictionary<ItemPrefab, bool>();
        /// <summary>The crate tag (vanilla's).</summary>
        private static readonly Identifier CrateTag = "crate".ToIdentifier();

        /// <summary>Declares everything at once (the adapter, once per load).</summary>
        internal static void Declare(Func<IEnumerable<Identifier>> moduleCosts, Func<int?> stepsAlone, string gear, params string[] foods)
        {
            Clear();
            readCosts = moduleCosts;
            readSteps = stepsAlone;
            gearAttribute = gear;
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

        /// <summary>The workstation needs a <paramref name="tag"/> lying in the station (its definition says so).</summary>
        internal static bool AsksFor(ItemPrefab workstation, Identifier tag)
        {
            var root = string.IsNullOrEmpty(gearAttribute) ? null : workstation?.ConfigElement;
            if (root == null) { return false; }
            foreach (var element in root.Elements())
            {
                foreach (string asked in element.GetAttributeString(gearAttribute, "").Split(';')) { if (asked.Trim().ToIdentifier() == tag) { return true; } }
            }
            return false;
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
            gearAttribute = null;
            costs = null;
            foodTags.Clear();
            crates.Clear();
        }
    }
}
