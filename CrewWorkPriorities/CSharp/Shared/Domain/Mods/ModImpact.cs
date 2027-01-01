using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Compare two package snapshots. A suggested CWP feature is a place to check, never a verdict.</summary>
    internal static class ModImpact
    {
        /// <summary>Group by kind and identifier. Preserve the source order and multiplicity of overrides within each group.</summary>
        internal static IEnumerable<string> Compare(XElement before, XElement after)
        {
            var oldRows = Entries(before);
            var newRows = Entries(after);
            var keys = oldRows.Select(g => g.Key).Union(newRows.Select(g => g.Key))
                .OrderBy(k => k.Kind, StringComparer.Ordinal).ThenBy(k => k.Id, StringComparer.Ordinal);
            foreach (var key in keys)
            {
                var older = oldRows[key].ToArray();
                var newer = newRows[key].ToArray();
                var changes = Changes(older, newer);
                if (changes.Count == 0) { continue; }
                string label = key.Kind == "item" ? "物品/item" : "病症/affliction";
                var checks = Checks(key.Kind, older, newer);
                yield return $"{label} {Clean(key.Id)} | {string.Join(" · ", changes)} | 可能影響/may affect {string.Join(", ", checks)}";
            }
        }

        private static ILookup<(string Kind, string Id), XElement> Entries(XElement package) =>
            (package?.Elements("Entry") ?? Enumerable.Empty<XElement>())
                .Where(e => Field(e, "kind") is "item" or "affliction" && Field(e, "id").Length > 0)
                .ToLookup(e => (Field(e, "kind"), Field(e, "id")));

        // Tags and components are already canonical comma-separated sets in the snapshot format.
        private static string Field(XElement entry, string name) => ((string)entry.Attribute(name) ?? "").Trim();

        private static string Clean(string value) =>
            value.IndexOfAny(new[] { '\n', '\r', '\t', '|' }) < 0 ? value :
                value.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Replace('|', '/');

        private static IEnumerable<string> Tokens(IEnumerable<XElement> rows, string name) =>
            rows.SelectMany(e => Field(e, name).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        /// <summary>Compare the effective sequence too. The last override can change even if the set stays identical.</summary>
        private static bool Different(XElement[] older, XElement[] newer, string name)
        {
            if (older.Length == newer.Length)
            {
                for (int i = 0; i < older.Length; i++)
                {
                    if (Field(older[i], name) != Field(newer[i], name)) { return true; }
                }
                return false;
            }
            // An extra identical override already has a count note. Do not claim its shared properties changed.
            return !new HashSet<string>(older.Select(e => Field(e, name)), StringComparer.Ordinal)
                .SetEquals(newer.Select(e => Field(e, name)));
        }

        private static List<string> Changes(XElement[] older, XElement[] newer)
        {
            var changes = new List<string>();
            bool replaced = older.Length > 0 && newer.Length > 0;
            if (older.Length == 0) { changes.Add("新增/added"); }
            else if (newer.Length == 0) { changes.Add("移除/removed"); }
            if (older.Length != newer.Length && Math.Max(older.Length, newer.Length) > 1)
            {
                changes.Add($"定義/definitions {older.Length}→{newer.Length}");
            }
            SetChange("tags", "標籤/tags");
            SetChange("components", "元件/components");
            DigestChange("parts", "屬性/parts");
            DigestChange("recipes", "配方/recipes");
            DigestChange("medical", "醫療效果/medical");
            DigestChange("storage", "收納偏好/preferred container");
            return changes;

            void SetChange(string name, string label)
            {
                if (!Different(older, newer, name)) { return; }
                var left = new HashSet<string>(Tokens(older, name), StringComparer.Ordinal);
                var right = new HashSet<string>(Tokens(newer, name), StringComparer.Ordinal);
                if (left.Count + right.Count == 0) { return; }
                string diff = Sample("+", right.Except(left)) + Sample("-", left.Except(right));
                changes.Add(label + (diff.Length > 0 ? diff : " 覆寫/override"));
            }

            void DigestChange(string name, string label)
            {
                if (replaced && Different(older, newer, name)) { changes.Add(label); }
                else if (!replaced && older.Concat(newer).Any(e => Field(e, name).Length > 0) && name != "parts")
                {
                    changes.Add(label);
                }
            }
        }

        /// <summary>Bound long equipment tag lists without hiding how many other tokens changed.</summary>
        private static string Sample(string sign, IEnumerable<string> values)
        {
            var tokens = values.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            if (tokens.Length == 0) { return ""; }
            string few = string.Join(",", tokens.Take(3).Select(t => t.Length > 26 ? Clean(t.Substring(0, 25)) + "…" : Clean(t)));
            return " " + sign + few + (tokens.Length > 3 ? $"…({tokens.Length})" : "");
        }

        /// <summary>Use both sides so losing an ability still points at its former consumers. Never guess from the item id.</summary>
        private static IEnumerable<string> Checks(string kind, XElement[] older, XElement[] newer)
        {
            if (kind == "affliction")
            {
                yield return "醫療/MedicalKnowledge";
                yield break;
            }
            bool addedOrRemoved = older.Length == 0 || newer.Length == 0;
            var all = older.Concat(newer);
            bool medical = all.Any(e => Field(e, "medical").Length > 0);
            bool recipes = all.Any(e => Field(e, "recipes").Length > 0);
            bool general = addedOrRemoved || older.Length != newer.Length || Different(older, newer, "tags") ||
                Different(older, newer, "components") || Different(older, newer, "parts");
            if (medical && (general || Different(older, newer, "medical"))) { yield return "醫療/MedicalKnowledge"; }
            bool craftingChanged = recipes && (addedOrRemoved || Different(older, newer, "recipes"));
            if (craftingChanged) { yield return "製造拆解/Fabrication"; }
            bool preference = all.Any(e => Field(e, "storage").Length > 0) && Different(older, newer, "storage");
            if (preference) { yield return "收納/Storage"; }
            if (!general) { yield break; }

            var traits = new HashSet<string>(Tokens(all, "components"), StringComparer.Ordinal);
            traits.UnionWith(Tokens(all, "tags"));
            bool Has(params string[] names) => traits.Overlaps(names);
            bool wiring = Has("connectionpanel", "powertransfer", "powered", "powercontainer", "relaycomponent",
                "powerdistributor", "junctionbox", "wire", "wireitem");
            bool gun = Has("weapon", "rangedweapon", "meleeweapon", "projectile", "gun", "pistol", "rifle", "firearm");
            bool turret = Has("turret", "turretammo", "turretammobox", "turretammosource", "ammobox", "ammosource",
                "coilgunammo", "railgunammo", "railgunshell", "chaingunammo", "flakcannonammo", "pulseammo", "loader",
                "depthchargeammo", "autocannonammo", "extendedcoilgunammo", "extammobox");
            bool ammo = Has("ammo", "ammunition", "magazine", "ammoclip", "bullet", "shotgunshell", "handheldammo", "pistolammoitem");
            bool diving = Has("diving", "deepdiving", "divinggear", "divingsuit", "heavydivinggear", "divingmask", "oxygensource", "oxygentank");
            bool tool = Has("repairtool", "weldingtool", "weldingequipment", "cuttingequipment", "plasmacutter", "wrenchitem", "screwdriveritem");
            bool wear = Has("wearable", "armor", "clothing", "helmet", "bag", "backpack");
            bool medicine = Has("medical", "medicine", "medicalitem", "bandage", "syringe", "medicaltool");
            bool storage = Has("itemcontainer", "container", "locker", "crate", "bag", "backpack", "storage", "mobilecontainer", "toolbelt", "toolbox");
            bool fuel = Has("reactor", "fuelrod", "reactorfuel");
            bool craft = Has("fabricator", "deconstructor", "medicalfabricator");
            bool support = Has("weldingfuel", "weldingtoolfuel", "weldingfueltank", "weldingfuelitem", "fireextinguisher", "repairable");
            if (wiring) { yield return "接線/PowerWiring"; }
            if (gun || ammo) { yield return "武器/Armory"; }
            if (turret) { yield return "砲塔補彈/TurretAmmo"; }
            if (ammo && !turret) { yield return "隨身補彈/Loadout"; }
            if (diving) { yield return "潛水裝/DivingGear"; }
            if (tool) { yield return "工具/Loadout"; }
            if (wear || tool || gun) { yield return "裝備比較/GearCompare"; }
            if (medicine && !medical) { yield return "醫療/MedicalKnowledge"; }
            if (storage && !preference) { yield return "收納/Storage"; }
            if (fuel) { yield return "反應爐/ReactorFuel"; }
            if (craft && !craftingChanged) { yield return "製造拆解/Fabrication"; }
            if (support || turret || tool || medicine) { yield return "協作派工/Teamwork"; }
            if (!(wiring || gun || turret || ammo || diving || tool || wear || medicine || storage || preference || fuel || craft || support || medical))
            {
                yield return "物品辨識/ItemCatalog";
            }
        }
    }
}
