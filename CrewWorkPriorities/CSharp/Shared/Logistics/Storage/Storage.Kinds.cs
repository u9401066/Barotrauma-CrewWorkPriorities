using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Which kind of stock an item is (the storage plan's key), the zone of each kind, and their names.</summary>
    internal static partial class Storage
    {
        private static readonly Dictionary<ItemPrefab, StoreKind> itemKinds = new Dictionary<ItemPrefab, StoreKind>();
        private static readonly string[] KindIds =
            { "medicine", "medicaldevice", "diving", "reactorfuel", "battery", "weapon", "ammo", "explosive", "tool", "weldingfuel", "material", "salvage", "food", "parts", "other" };
        private static readonly string[] KindNames =
            { "藥品", "醫療器材", "潛水與氧氣", "反應爐燃料", "電池", "手持武器", "手持彈藥", "炸藥", "工具", "焊接燃料", "原料", "打撈戰利品", "食物與植物", "零件", "其他" };
        private static readonly Identifier[] ExplosiveTags = new[] { "explosive", "handgrenade", "nuclearexplosive" }.Select(t => t.ToIdentifier()).ToArray();
        /// <summary>Components that make an item something to use, not just loot to take apart.</summary>
        private static readonly string[] UseComponents =
            { "Holdable", "Wearable", "ItemContainer", "MeleeWeapon", "RangedWeapon", "Throwable", "Powered", "LightComponent", "Projectile", "Pickable" };

        /// <summary>The kind's name in the crew's words (logs, cwp_storage).</summary>
        internal static string KindName(StoreKind kind) => KindNames[(int)kind];

        /// <summary>
        /// The kind's name for one item in the [CWP 收納] lines. FIXPLAN-1218 S7-5 (&lt;StockFixes storage&gt;, B6): turret ammo
        /// (a kind of its own in the ammo keeper, stored with the hand ammo) is "砲彈", not "手持彈藥"; off: the kind's name.
        /// </summary>
        internal static string KindLabel(ItemPrefab prefab) =>
            RoomOn && prefab != null && ItemCatalog.Of(prefab)?.TurretAmmo == true ? "砲彈" : KindName(KindOf(prefab));

        /// <summary>The kind's id for the console (cwp_storage home &lt;id&gt; …) and its cabinet tag.</summary>
        internal static string KindId(StoreKind kind) => KindIds[(int)kind];

        /// <summary>A kind by its id or its Chinese name (the override command).</summary>
        internal static bool TryParseKind(string text, out StoreKind kind)
        {
            kind = StoreKind.Other;
            if (string.IsNullOrWhiteSpace(text)) { return false; }
            for (int i = 0; i < KindIds.Length; i++)
            {
                if (string.Equals(KindIds[i], text.Trim(), StringComparison.OrdinalIgnoreCase) || KindNames[i] == text.Trim())
                {
                    kind = (StoreKind)i;
                    return true;
                }
            }
            return false;
        }

        /// <summary>What kind of stock a prefab is (cached per prefab; any mod).</summary>
        internal static StoreKind KindOf(ItemPrefab prefab)
        {
            if (prefab == null) { return StoreKind.Other; }
            if (!itemKinds.TryGetValue(prefab, out var kind))
            {
                kind = ClassifyKind(prefab);
                itemKinds[prefab] = kind;
            }
            return kind;
        }

        /// <summary>
        /// By what the item is for, on top of its zone (<see cref="ZoneOf"/>): explosives apart from guns (a grenade is a
        /// weapon by its category), medicine apart from the medkits and tools of the medbay, fuel rods and battery cells
        /// apart from the other electrical parts, and the wreck loot that is only good for the deconstructor.
        /// </summary>
        private static StoreKind ClassifyKind(ItemPrefab prefab)
        {
            var facts = ItemCatalog.Of(prefab);
            var zone = ZoneOf(prefab);
            if (facts?.TurretAmmo == true) { return StoreKind.Ammo; }
            if (ExplosiveTags.Any(prefab.Tags.Contains)) { return StoreKind.Explosive; }
            switch (zone)
            {
                case Zone.Medical: return facts?.IsMedicine == true && !facts.Container ? StoreKind.Medicine : StoreKind.MedicalDevice;
                case Zone.Airlock: return StoreKind.Diving;
                case Zone.Armory: return facts?.Weapon?.IsWeapon == true ? StoreKind.Weapon : StoreKind.Ammo;
            }
            if (prefab.Tags.Contains(ReactorFuelTag)) { return StoreKind.ReactorFuel; }
            if (facts?.Battery == true) { return StoreKind.Battery; }
            if (facts?.WeldingFuel == true) { return StoreKind.WeldingFuel; }
            if (facts != null && facts.ToolTags.Count > 0) { return StoreKind.Tool; }
            if (IsFood(prefab)) { return StoreKind.Food; }
            if (prefab.Category.HasFlag(MapEntityCategory.Material)) { return StoreKind.Material; }
            if (IsSalvage(prefab)) { return StoreKind.Salvage; }
            return zone switch
            {
                Zone.Engineering => StoreKind.Parts,
                Zone.Workshop => StoreKind.Material,
                _ => StoreKind.Other
            };
        }

        /// <summary>Food, seeds and plants by their tags (not the pet food tags vanilla puts on steel and other materials).</summary>
        private static bool IsFood(ItemPrefab prefab) => prefab.Tags.Any(t =>
        {
            string s = t.Value;
            if (s.StartsWith("petfood", StringComparison.OrdinalIgnoreCase) || s.Contains("planter", StringComparison.OrdinalIgnoreCase)) { return false; }
            return s.Contains("food", StringComparison.OrdinalIgnoreCase) || s.Contains("seed", StringComparison.OrdinalIgnoreCase) ||
                s.Contains("plantitem", StringComparison.OrdinalIgnoreCase) || s.Equals("plant", StringComparison.OrdinalIgnoreCase);
        });

        /// <summary>
        /// Loot good only for taking apart: alien artifacts, or something with a deconstruct result and nothing to use it
        /// for (no holdable, wearable, container, weapon, light...): wreck parts and monster skins of other mods.
        /// </summary>
        private static bool IsSalvage(ItemPrefab prefab)
        {
            if (prefab.Category.HasFlag(MapEntityCategory.Alien) || prefab.Tags.Any(t => t.Value.Contains("artifact", StringComparison.OrdinalIgnoreCase))) { return true; }
            if (prefab.DeconstructItems.IsDefaultOrEmpty) { return false; }
            var root = prefab.ConfigElement?.Element;
            if (root == null) { return false; }
            // Pickable alone is every item: it only counts when nothing else is there either.
            var used = root.Elements().Select(e => e.Name.LocalName).Where(n => UseComponents.Any(c => c.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
            return used.All(n => n.Equals("Pickable", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Where a kind of stock lives aboard: the zone its main cabinet is looked for in.</summary>
        internal static Zone KindZone(StoreKind kind) => kind switch
        {
            StoreKind.Medicine or StoreKind.MedicalDevice => Zone.Medical,
            StoreKind.Diving => Zone.Airlock,
            StoreKind.ReactorFuel or StoreKind.Battery or StoreKind.Parts => Zone.Engineering,
            StoreKind.Weapon or StoreKind.Ammo or StoreKind.Explosive => Zone.Armory,
            StoreKind.Tool or StoreKind.WeldingFuel or StoreKind.Material or StoreKind.Salvage => Zone.Workshop,
            _ => Zone.Cargo
        };

        /// <summary>The zone an item's home is in (its kind's zone).</summary>
        internal static Zone HomeZone(ItemPrefab prefab) => KindZone(KindOf(prefab));
    }
}
