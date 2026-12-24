// 2.25.0 (W1): the weapon's tier (Domain/Gear/WeaponTierRules), read once from its definition with the rounds it takes, or
// set by <Weapon tier="…"> in priorities.xml or in Integrations/<Mod>/integration.xml.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The tier of each weapon (sidearm, heavy, special, melee), why, and whether one still works.</summary>
    internal static partial class Weapons
    {
        /// <summary>The definitions by identifier and tag, made when the first weapon is read (null: not made).</summary>
        private static Dictionary<string, List<XElement>> definitions;
        /// <summary>2.26.2: whose definition each of them is.</summary>
        private static readonly Dictionary<XElement, ItemPrefab> prefabOf = new Dictionary<XElement, ItemPrefab>();

        /// <summary>
        /// The weapon works: not broken, or one whose reload runs its condition to 0 for a moment (Enhanced Armaments: a
        /// magazine that goes in takes 100 % off at once and gives it back 1 to 4 seconds later). Such a gun fires again by
        /// itself. A server puts the crew's magazines in again when a round starts (vanilla's SpawnInventoryItems drops each
        /// item first, which clears OnInsertedEffectsApplied), so their guns read as broken then.
        /// </summary>
        public static bool Works(Item item) => item != null && !item.Removed && (item.Condition > 0f || Get(item)?.DipsOnReload == true);

        /// <summary>A tier's word in the console and the settings (sidearm, heavy, special, melee); null: none of them.</summary>
        public static WeaponTier? ParseTier(string word) => (word ?? "").Trim().ToLowerInvariant() switch
        {
            "sidearm" => WeaponTier.Sidearm,
            "heavy" => WeaponTier.Heavy,
            "special" => WeaponTier.Special,
            "melee" => WeaponTier.Melee,
            _ => null
        };

        /// <summary>The tier in the console's words.</summary>
        public static string TierWord(WeaponTier tier) => tier switch
        {
            WeaponTier.Sidearm => "隨身",
            WeaponTier.Heavy => "重火力",
            WeaponTier.Special => "特殊",
            WeaponTier.Melee => "近戰",
            _ => "無"
        };

        /// <summary>Fills in the tier and what goes with it; <paramref name="ruled"/>: a &lt;Weapon tier&gt; rule's.</summary>
        private static void SetTier(WeaponInfo info, XElement root, WeaponTier? ruled)
        {
            info.DipsOnReload = WeaponReader.DipsOnReload(root);
            info.Traits = WeaponReader.Read(root, Definitions, IsWound);
            // A rule's weapon="true" on an item without a weapon component (a tool, a spear).
            info.Traits.Known |= info.IsWeapon;
            var verdict = WeaponTierRules.Of(info.Traits, info.Combat);
            info.Tier = ruled ?? verdict.Tier;
            info.TierWhy = ruled.HasValue ? "設定" : verdict.Why;
            info.TierDoubt = ruled.HasValue ? 0f : verdict.Doubt;
        }

        /// <summary>The loaded definitions with this identifier or tag.</summary>
        private static IEnumerable<XElement> Definitions(string key)
        {
            if (definitions == null)
            {
                definitions = new Dictionary<string, List<XElement>>(StringComparer.OrdinalIgnoreCase);
                prefabOf.Clear();
                foreach (var prefab in ItemPrefab.Prefabs)
                {
                    if (prefab.ConfigElement?.Element is not XElement x) { continue; }
                    prefabOf[x] = prefab;
                    foreach (string name in prefab.Tags.Select(t => t.Value).Append(prefab.Identifier.Value).Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (!definitions.TryGetValue(name, out var list)) { definitions[name] = list = new List<XElement>(); }
                        list.Add(x);
                    }
                }
            }
            return definitions.TryGetValue(key, out var found) ? found : Enumerable.Empty<XElement>();
        }

        private static readonly Identifier DamageType = "damage".ToIdentifier(), BurnType = "burn".ToIdentifier();

        /// <summary>A wound or a burn, by the affliction's own type.</summary>
        private static bool IsWound(string id) =>
            AfflictionPrefab.Prefabs.TryGet(id.ToIdentifier(), out var a) && (a.AfflictionType == DamageType || a.AfflictionType == BurnType);

        /// <summary>2.26.0: what a round does where it hits, and how far its blast reaches (px; <see cref="WeaponReader.Shot"/>).</summary>
        internal static (float Hit, float Blast) Shot(ItemPrefab round) => round?.ConfigElement?.Element is XElement x ? WeaponReader.Shot(x, IsWound) : default;

        /// <summary>The counts by tier of the weapons that are handed out, with the doubtful ones: the table's first lines.</summary>
        internal static string TierCounts(IReadOnlyCollection<WeaponInfo> all) =>
            string.Join("、", all.Where(w => w.IsWeapon).GroupBy(w => w.Tier).OrderBy(g => g.Key).Select(g => $"{TierWord(g.Key)} {g.Count()}")) +
            $"｜不發 {all.Count(w => !w.IsWeapon)}｜分類沒把握 {all.Count(w => w.IsWeapon && w.TierDoubt >= 0.5f)}";

        /// <summary>One weapon's line of the table: tier, reason and the numbers behind it.</summary>
        internal static string TierLine(WeaponInfo w)
        {
            var t = w.Traits ?? new WeaponTraits();
            var sb = new StringBuilder($"{w.Prefab.Name.Value}[{w.Prefab.Identifier}]（{w.Prefab.ContentPackage?.Name ?? "?"}）{TierWord(w.Tier)}：{w.TierWhy}");
            if (w.TierDoubt >= 0.5f) { sb.Append($"（沒把握 {w.TierDoubt:0.#}）"); }
            sb.Append($"｜{(t.Hands == 0 ? "不在手上" : $"{t.Hands} 手")}{(t.Stows ? "" : "、放不進背包")}、每發 {t.Hit + t.Stun:0.#}、間隔 {t.Reload:0.##} 秒、每秒 {t.Dps:0}");
            if (t.Blast > 0f) { sb.Append($"、爆炸 {t.Blast:0}"); }
            if (t.Wall > 0f) { sb.Append($"、對牆 {t.Wall:0.#}"); }
            sb.Append($"、戰鬥值 {w.Combat:0}");
            if (!w.IsWeapon) { sb.Append($"｜不發：{w.Excluded}"); }
            return sb.ToString();
        }
    }
}
