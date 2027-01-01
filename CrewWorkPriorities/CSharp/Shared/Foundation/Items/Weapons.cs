using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Recognises weapons by their components instead of a fixed id list, so variants and modded
    /// guns work out of the box. Ammo comes from the weapon's "Contained" requirement; when a mod
    /// doesn't declare one, it is inferred from the magazine slot while skipping attachments.
    /// </summary>
    internal static partial class Weapons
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
            definitions = null;
            prefabOf.Clear();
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

        /// <summary>
        /// 2.26.2: the one answer to "does it fit": the kinds a bot carries, fetches and counts for this weapon (<see cref="WeaponReader.FeedOf"/>).
        /// </summary>
        public static bool IsAmmoFor(Item item, WeaponInfo info) => item != null && info != null && info.Rounds.Contains(item.Prefab);

        /// <summary>
        /// It carries a tag the weapon asks for (a cartridge of its magazines too): what it belongs with, for the catalog and the
        /// cabinets, and whether something is in the gun at all.
        /// </summary>
        public static bool TaggedFor(ItemPrefab prefab, WeaponInfo info) =>
            prefab != null && info != null && info.Ammo.Length > 0 && Matches(prefab, info.Ammo) && !Matches(prefab, info.AmmoExcluded);

        private static bool Matches(ItemPrefab prefab, Identifier[] ids) =>
            ids.Any(id => prefab.Identifier == id || prefab.Tags.Contains(id));

        /// <summary>
        /// Ammo that still shoots: a spent magazine keeps its ammo tag (it waits to be recycled), so tags alone count
        /// empty magazines as ammo.
        /// </summary>
        public static bool IsUsableAmmoFor(Item item, WeaponInfo info)
        {
            if (item == null || item.Removed || item.Condition <= 0f || !IsAmmoFor(item, info) || InsideAmmo(item, info)) { return false; }
            // A magazine with a projectile slot needs a live projectile (vanilla keeps a single template in the slot).
            // Leave opaque resources and shells carrying a payload to their own rules.
            if (!info.Magazines.Contains(item.Prefab)) { return true; }
            if (item.OwnInventory == null) { return false; }
            foreach (var child in item.OwnInventory.AllItems)
            {
                if (child != null && !child.Removed && child.Condition > 0f && child.GetComponent<Projectile>() != null) { return true; }
            }
            return false;
        }

        /// <summary>
        /// A round inside a magazine is part of that magazine, not a spare of its own (some mods tag both alike: four magazines
        /// counted as five). 2.26.2: whichever gun the magazine is for.
        /// </summary>
        public static bool InsideAmmo(Item item, WeaponInfo info) => item.Container is Item parent && (IsAmmoFor(parent, info) || ItemCatalog.Of(parent)?.AmmoFor.Count > 0);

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
                // The weapon's own requirements, and of them only what fits it (in play a bot "restocked" a 9 mm round that the EK
                // handgun's slot doesn't take; 2.26.2: judged round by round, and never a cartridge of its magazines).
                var feed = WeaponReader.FeedOf(root, Definitions);
                if (feed.Ids.Length > 0)
                {
                    info.Ammo = feed.Ids.Select(s => s.ToIdentifier()).ToArray();
                    info.AmmoExcluded = feed.Excluded.Select(s => s.ToIdentifier()).ToArray();
                    info.AmmoSource = "需求";
                    foreach (var round in feed.Rounds) { info.Rounds.Add(prefabOf[round]); }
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

            if (info.Rounds.Count == 0 && info.Ammo.Length > 0) { info.Rounds.UnionWith(ItemPrefab.Prefabs.Where(p => TaggedFor(p, info))); }

            if (info.Ranged)
            {
                foreach (var round in info.Rounds)
                {
                    if (round.ConfigElement?.Element is XElement element && WeaponReader.HoldsProjectiles(element, Definitions)) { info.Magazines.Add(round); }
                }
            }

            if (forced == false) { info.Excluded = "設定排除"; }
            else if (forced == true) { info.Excluded = null; }
            else if (Children(root, "Throwable").Any()) { info.Excluded = "投擲物"; }
            else if (info.Combat < MinCombat) { info.Excluded = $"戰鬥值{info.Combat:0}<{MinCombat:0}"; }
            info.IsWeapon = info.Excluded == null;
            SetTier(info, root, rules.LastOrDefault(r => r.Tier.HasValue)?.Tier);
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

        private static IEnumerable<XElement> Children(XElement e, string name) => WeaponReader.Children(e, name);

        private static float Float(XElement e, string name) => WeaponReader.Float(e, name);

        /// <summary>The items a RequiredItem/Containable lists (<see cref="WeaponReader.RelatedIds"/>).</summary>
        internal static IEnumerable<Identifier> RelatedIds(XElement e) => WeaponReader.RelatedIds(e).Select(s => s.ToIdentifier());
    }
}
