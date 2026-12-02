using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Recognises weapons by their components instead of a fixed id list, so variants and modded
    /// guns work out of the box. Ammo comes from the weapon's "Contained" requirement; when a mod
    /// doesn't declare one, it is inferred from the magazine slot while skipping attachments.
    /// </summary>
    internal static class Weapons
    {
        /// <summary>A tag shared by more prefabs than this is too generic to be an ammo type.</summary>
        private const int MaxAmmoTagMatches = 24;

        /// <summary>Weapons below this combat value aren't handed out (&lt;Armory mincombat&gt;).</summary>
        internal static float MinCombat = 30f;
        /// <summary>Manual mapping for weapons the automatic recognition gets wrong, mostly modded ones (&lt;Weapon&gt;).</summary>
        internal static List<WeaponRule> Rules = new List<WeaponRule>();

        private static readonly Dictionary<ItemPrefab, WeaponInfo> cache = new Dictionary<ItemPrefab, WeaponInfo>();
        private static readonly Dictionary<Identifier, bool> ammoLike = new Dictionary<Identifier, bool>();

        public static void Reset()
        {
            cache.Clear();
            ammoLike.Clear();
        }

        public static WeaponInfo Get(ItemPrefab prefab)
        {
            if (prefab == null) { return null; }
            if (!cache.TryGetValue(prefab, out var info))
            {
                info = Classify(prefab);
                cache[prefab] = info;
            }
            return info;
        }

        public static WeaponInfo Get(Item item) => item == null ? null : Get(item.Prefab);

        public static bool IsWeapon(Item item) => item != null && Get(item.Prefab)?.IsWeapon == true;

        public static IEnumerable<WeaponInfo> All() => ItemPrefab.Prefabs.Select(Get).Where(i => i != null && i.WeaponLike);

        public static bool IsAmmoFor(Item item, WeaponInfo info) =>
            info != null && info.Ammo.Length > 0 && item.HasIdentifierOrTags(info.Ammo) &&
            !(info.AmmoExcluded.Length > 0 && item.HasIdentifierOrTags(info.AmmoExcluded));

        /// <summary>Same test on a prefab (identifier or tag), for catalog and storage decisions.</summary>
        public static bool IsAmmoFor(ItemPrefab prefab, WeaponInfo info) =>
            prefab != null && info != null && info.Ammo.Length > 0 && Matches(prefab, info.Ammo) && !Matches(prefab, info.AmmoExcluded);

        private static bool Matches(ItemPrefab prefab, Identifier[] ids) =>
            ids.Any(id => prefab.Identifier == id || prefab.Tags.Contains(id));

        /// <summary>
        /// Ammo that still shoots: a spent magazine keeps its ammo tag (it waits to be recycled), so tags alone count
        /// empty magazines as ammo.
        /// </summary>
        public static bool IsUsableAmmoFor(Item item, WeaponInfo info) => item.Condition > 0f && IsAmmoFor(item, info) && !InsideAmmo(item, info);

        /// <summary>
        /// A round inside a magazine of the same gun is part of that magazine, not a spare of its own (some mods tag
        /// both alike: four magazines counted as five).
        /// </summary>
        public static bool InsideAmmo(Item item, WeaponInfo info) => item.Container is Item parent && IsAmmoFor(parent, info);

        /// <summary>
        /// How much of a full stack this is, as far as shooting goes: a magazine by its rounds left (condition),
        /// over the stack size a character carries (2 magazines, a handful of shells).
        /// </summary>
        public static float AmmoUnits(Item item)
        {
            int stack = item.Prefab.MaxStackSizeCharacterInventory > 0 ? item.Prefab.MaxStackSizeCharacterInventory : item.Prefab.MaxStackSize;
            return Math.Min(item.ConditionPercentage, 100f) / 100f / Math.Max(1, stack);
        }

        private static WeaponInfo Classify(ItemPrefab prefab)
        {
            var info = new WeaponInfo { Prefab = prefab };
            XElement root = prefab.ConfigElement?.Element;
            if (root == null) { return info; }

            var rules = Rules.Where(r => r.Matches(prefab)).ToList();
            bool? forced = rules.LastOrDefault(r => r.Include.HasValue)?.Include;
            var components = Children(root, "RangedWeapon").Concat(Children(root, "MeleeWeapon")).ToList();
            if (components.Count == 0 && forced != true) { return info; }

            info.WeaponLike = true;
            info.Ranged = Children(root, "RangedWeapon").Any();
            info.Combat = components.Select(c => Float(c, "combatpriority")).DefaultIfEmpty(0f).Max();
            // Melee ranks by what it actually does (damage per hit and per second); guns by vanilla's combat value.
            float melee = info.Ranged ? 0f : ItemCatalog.MeleeRank(root, info.Combat);
            info.Score = rules.LastOrDefault(r => r.Score.HasValue)?.Score ?? (melee > 0f ? melee : info.Combat);

            var ammoRule = rules.LastOrDefault(r => r.Ammo != null);
            if (ammoRule != null)
            {
                info.Ammo = ammoRule.Ammo;
                info.AmmoSource = "設定";
            }
            else
            {
                // The weapon's own requirements only: one inside a status effect is for that effect (a battery, a muzzle part).
                var requirements = components
                    .SelectMany(c => c.Elements())
                    .Where(e => (Is(e, "RequiredItems") || Is(e, "RequiredItem")) && string.Equals(Attr(e, "type"), "Contained", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                var required = requirements.SelectMany(RelatedIds).Distinct().ToArray();
                // And only what its magazine slot takes: a gun may list another mod's rounds that never fit (in play a bot
                // "restocked" a 9 mm round that the EK handgun's slot doesn't take). If none would be left, the list stays.
                var slot = Children(root, "ItemContainer").SelectMany(c => Children(c, "Containable")).SelectMany(RelatedIds).Distinct().ToArray();
                if (slot.Length > 0)
                {
                    var fitting = required.Where(id => ItemPrefab.Prefabs.Any(p => (p.Identifier == id || p.Tags.Contains(id)) && Matches(p, slot))).ToArray();
                    if (fitting.Length > 0) { required = fitting; }
                }
                if (required.Length > 0)
                {
                    info.Ammo = required;
                    info.AmmoExcluded = requirements.SelectMany(ExcludedIds).Distinct().ToArray();
                    info.AmmoSource = "需求";
                }
                else if (info.Ranged)
                {
                    // The magazine slot only: a SubContainer is for attachments (flashlight, scope), never ammo.
                    var guessed = Children(root, "ItemContainer")
                        .SelectMany(c => Children(c, "Containable"))
                        .SelectMany(RelatedIds)
                        .Distinct().Where(LooksLikeAmmo).ToArray();
                    if (guessed.Length > 0)
                    {
                        info.Ammo = guessed;
                        info.AmmoSource = "推測";
                    }
                }
            }

            if (forced == false) { info.Excluded = "設定排除"; }
            else if (forced == true) { info.Excluded = null; }
            else if (Children(root, "Throwable").Any()) { info.Excluded = "投擲物"; }
            else if (info.Combat < MinCombat) { info.Excluded = $"戰鬥值{info.Combat:0}<{MinCombat:0}"; }
            info.IsWeapon = info.Excluded == null;
            return info;
        }

        /// <summary>Magazines, rounds, shells, cells: not flashlights, scopes or other attachments.</summary>
        private static bool LooksLikeAmmo(Identifier id)
        {
            if (ammoLike.TryGetValue(id, out bool cached)) { return cached; }
            var matches = ItemPrefab.Prefabs.Where(p => p.Identifier == id || p.Tags.Contains(id)).Take(MaxAmmoTagMatches + 1).ToList();
            // Anything sharing the id/tag that is a lamp makes it an attachment slot (a gun's "flashlight" mount).
            bool result = matches.Count > 0 && matches.Count <= MaxAmmoTagMatches &&
                !matches.Any(p => p.ConfigElement?.Element is XElement x && Children(x, "LightComponent").Any()) && matches.Any(p =>
            {
                var x = p.ConfigElement?.Element;
                if (x == null) { return false; }
                return Children(x, "Projectile").Any() ||
                    Children(x, "ItemContainer").Any() ||
                    p.Identifier.Value.IndexOf("ammo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    p.Tags.Any(t => t.Value.IndexOf("ammo", StringComparison.OrdinalIgnoreCase) >= 0);
            });
            ammoLike[id] = result;
            return result;
        }

        private static IEnumerable<XElement> Children(XElement e, string name) => e.Elements().Where(c => Is(c, name));

        private static bool Is(XElement e, string name) => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

        private static string Attr(XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

        private static float Float(XElement e, string name) =>
            float.TryParse(Attr(e, name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;

        /// <summary>
        /// The items a RequiredItem/Containable lists, read the way vanilla's RelatedItem does: the first attribute present
        /// of items, item, identifiers, tags, identifier, tag (Enhanced Armaments and others use tags=).
        /// </summary>
        internal static IEnumerable<Identifier> RelatedIds(XElement e) => Ids(FirstAttr(e, "items", "item", "identifiers", "tags", "identifier", "tag"));

        private static IEnumerable<Identifier> ExcludedIds(XElement e) =>
            Ids(FirstAttr(e, "excludeditems", "excludeditem", "excludedidentifiers", "excludedtags", "excludedidentifier", "excludedtag"));

        private static string FirstAttr(XElement e, params string[] names)
        {
            foreach (var name in names)
            {
                if (Attr(e, name) is string value) { return value; }
            }
            return null;
        }

        private static IEnumerable<Identifier> Ids(string text) =>
            (text ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim()).Where(s => s.Length > 0).Select(s => s.ToIdentifier());
    }
}
