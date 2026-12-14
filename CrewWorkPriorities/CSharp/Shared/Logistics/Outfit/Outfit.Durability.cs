// 2.21.3 C (SPEC v2 4.3; package R3): condition in the combat ratings. V5: vanilla armour's damage modifiers ignore the item's
// condition (Limb.AddDamage reads WearingItems' DamageModifiers as they are), and hits don't wear armour down.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3: condition, honestly. In vanilla it changes nothing about protection (V5), so <see cref="Condition"/> is 1 and
    /// condition only breaks ties in the combat score; a (mod) prefab whose OnWearing/OnDamaged effects act only above or
    /// below some condition (<see cref="ConditionDependent"/>) has its protection scaled by the condition fraction (under
    /// &lt;GearFixes rating&gt;). Armour at or below &lt;GearFixes brokenat&gt;% is never a combat pick (<see cref="Broken"/>); one
    /// below 25 % is reported once when it comes off (<see cref="ReportWornOut"/>). No repair errand (D4).
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>&lt;GearFixes brokenat&gt;'s default (B's number; the fighters' picks use it until B passes the setting).</summary>
        internal const float BrokenAtDefault = 5f;
        /// <summary>Below this condition (%) a worn-out armour is reported when it comes off.</summary>
        internal const float WornOutPercent = 25f;
        private static readonly Identifier ConditionProperty = "condition".ToIdentifier();
        private static readonly Identifier ConditionPercentProperty = "conditionpercentage".ToIdentifier();
        /// <summary>Prefabs looked at this round: does protection depend on condition, and how.</summary>
        private static readonly Dictionary<Identifier, string> conditionDependent = new Dictionary<Identifier, string>();
        /// <summary>The status effects per prefab this round (a live item's, else the definition through vanilla's loader).</summary>
        private static readonly Dictionary<Identifier, List<StatusEffect>> prefabEffects = new Dictionary<Identifier, List<StatusEffect>>();
        /// <summary>Armour already reported worn out this round.</summary>
        private static readonly HashSet<Item> wornOutNoted = new HashSet<Item>();

        /// <summary>A new round (see <see cref="RatingRound"/>).</summary>
        private static void ResetDurability()
        {
            conditionDependent.Clear();
            prefabEffects.Clear();
            wornOutNoted.Clear();
        }

        /// <summary>Condition as a fraction 0..1 of the item's maximum (no maximum: 1).</summary>
        internal static float ConditionFraction(Item item) =>
            item == null || !(item.MaxCondition > 0f) ? 1f : Math.Clamp(item.Condition / item.MaxCondition, 0f, 1f);

        /// <summary>
        /// How much of its protection the item gives now (C 4.3): 1 in vanilla (V5) and with rating off; the condition fraction
        /// for a prefab whose protection depends on condition.
        /// </summary>
        internal static float Condition(Item item)
        {
            if (item == null || !Fixes.Rating.On) { return 1f; }
            return ConditionDependent(item.Prefab, item, out _) ? ConditionFraction(item) : 1f;
        }

        /// <summary>Condition at or below <paramref name="brokenAt"/> %: never a combat pick (IC3).</summary>
        internal static bool Broken(Item item, float brokenAt) => item != null && item.MaxCondition > 0f && item.ConditionPercentage <= brokenAt;

        /// <summary>
        /// The prefab's protection depends on its condition (C 4.3, listed by S-WR): an OnWearing or OnDamaged effect with a
        /// Condition (or ConditionPercentage) conditional that gives or heals an affliction or sets a property other than
        /// condition itself. <paramref name="how"/> names the effect. Looked at once per prefab and round.
        /// </summary>
        internal static bool ConditionDependent(ItemPrefab prefab, Item instance, out string how)
        {
            how = null;
            if (prefab == null) { return false; }
            RatingRound();
            if (conditionDependent.TryGetValue(prefab.Identifier, out how)) { return how != null; }
            foreach (var se in EffectsOf(prefab, instance))
            {
                if (se == null || (se.Type != ActionType.OnWearing && se.Type != ActionType.OnDamaged)) { continue; }
                var pc = se.propertyConditionals?.FirstOrDefault(c => c.Type == PropertyConditional.ConditionType.PropertyValueOrAffliction &&
                    (c.AttributeName == ConditionProperty || c.AttributeName == ConditionPercentProperty));
                if (pc == null) { continue; }
                bool gives = se.Afflictions.Any(a => a?.Prefab != null && a.Strength != 0f);
                bool heals = se.ReduceAffliction.Count > 0;
                bool sets = false;
                foreach (var (name, _) in se.PropertyEffects) { sets |= name != ConditionProperty && name != ConditionPercentProperty; }
                if (!gives && !heals && !sets) { continue; }
                how = $"{se.Type} 效果只在耐久 {pc.AttributeValue} 時{(gives ? "給病症" : heals ? "治療" : "改屬性")}";
                break;
            }
            conditionDependent[prefab.Identifier] = how;
            return how != null;
        }

        /// <summary>
        /// "&lt;item&gt; 耐久 n%（≤ brokenat 才不挑；不會自動修）" for armour below <see cref="WornOutPercent"/> (null: not worn out).
        /// 2.21.3 review: no promise of another pick: the condition only breaks ties, and nothing repairs it (D4).
        /// </summary>
        internal static string WornOutText(Item armour) =>
            armour == null || !(armour.MaxCondition > 0f) || armour.ConditionPercentage >= WornOutPercent ? null :
                $"{armour.Name} 耐久 {armour.ConditionPercentage:0}%（≤ {Fixes.GearBrokenAt.Value:0}% 才不挑；不會自動修，要手動修）";

        /// <summary>
        /// When a combat armour comes off (B's restore): a worn-out one is logged ([CWP 裝備]) and counted ("耐久低") once per
        /// item and round. No repair errand (D4: vanilla's repair AI doesn't go for loose wearables).
        /// </summary>
        internal static void ReportWornOut(Character bot, Item armour)
        {
            string text = WornOutText(armour);
            if (text == null || wornOutNoted.Count > 256 || !wornOutNoted.Add(armour)) { return; }
            Audit.Count(GearMechanism, "耐久低");
            DebugConsole.NewMessage($"[CWP 裝備] {bot?.Name ?? "?"}：{text}（機制：{GearMechanism}）", Color.Orange);
        }

        /// <summary>
        /// The prefab's status effects as the game loads them: a live item's (the item's own and every component's), else the
        /// definition's (&lt;StatusEffect&gt; under the item and under each component) through vanilla's StatusEffect.Load.
        /// </summary>
        internal static List<StatusEffect> EffectsOf(ItemPrefab prefab, Item instance)
        {
            RatingRound();
            if (prefab == null) { return new List<StatusEffect>(); }
            if (prefabEffects.TryGetValue(prefab.Identifier, out var known)) { return known; }
            var list = new List<StatusEffect>();
            if (instance != null && !instance.Removed && instance.Prefab == prefab)
            {
                if (instance.statusEffectLists != null) { list.AddRange(instance.statusEffectLists.Values.SelectMany(v => v)); }
                foreach (var c in instance.Components.Where(c => c.statusEffectLists != null)) { list.AddRange(c.statusEffectLists.Values.SelectMany(v => v)); }
            }
            else if (prefab.ConfigElement != null)
            {
                var elements = prefab.ConfigElement.Elements().Concat(prefab.ConfigElement.Elements().SelectMany(c => c.Elements()));
                foreach (var se in elements.Where(e => e.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase)))
                {
                    try { list.Add(StatusEffect.Load(se, $"CWP wearcheck {prefab.Identifier}")); }
                    catch (Exception) { /* a definition vanilla can't load does nothing in play either */ }
                }
            }
            if (prefabEffects.Count > 2048) { prefabEffects.Clear(); }
            return prefabEffects[prefab.Identifier] = list;
        }

        /// <summary>
        /// For a prefab with no live item (the S-WR sweep): why nobody would wear it (Outfit's own effect rules: a harmful
        /// affliction, locked hands) and its indoor speed change (its &lt;StatValue&gt; walking/movement speed and an always-on
        /// speed multiplier), read from its &lt;Wearable&gt; and item-level OnWearing effects.
        /// </summary>
        internal static (string Blocked, float Walk) PrefabWear(ItemPrefab prefab)
        {
            var info = new WearInfo();
            var wearable = WearableElement(prefab);
            if (prefab?.ConfigElement == null || wearable == null) { return (null, 0f); }
            var own = prefab.ConfigElement.Elements().Concat(wearable.Elements())
                .Where(e => e.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase));
            foreach (var element in own)
            {
                StatusEffect se;
                try { se = StatusEffect.Load(element, $"CWP wearcheck {prefab.Identifier}"); }
                catch (Exception) { continue; }
                if (se != null && se.Type == ActionType.OnWearing && (se.TargetTypes & OnWearer) != 0) { ReadEffect(info, se); }
            }
            foreach (var stat in wearable.Elements().Where(e => e.Name.LocalName.Equals("StatValue", StringComparison.OrdinalIgnoreCase)))
            {
                if (Enum.TryParse(stat.GetAttributeString("stattype", ""), true, out StatTypes type) && type is StatTypes.WalkingSpeed or StatTypes.MovementSpeed)
                {
                    info.Walk += stat.GetAttributeFloat("value", 0f);
                }
            }
            return (info.Blocked, info.Walk);
        }

        /// <summary>The combat measure of a live item for the sweep: slot, everyday-weighted protection, speed, cursed reason.</summary>
        internal static (InvSlotType Slot, float Protection, float Walk, string Blocked) CombatWear(Item item)
        {
            if (item == null) { return (InvSlotType.None, 0f, 0f, null); }
            var info = CombatInfo(item);
            return (info.Slot, info.Protection, info.Walk, info.Blocked);
        }
    }
}
