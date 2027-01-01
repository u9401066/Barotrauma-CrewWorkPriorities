#if CLIENT
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Compare the base effect on the protected limbs. Never promote an AI-weighted value to a damage stat.</summary>
    internal static partial class GearCompare
    {
        private static InvSlotType WearSlot(ItemPrefab prefab)
        {
            var wearable = Outfit.WearableElement(prefab);
            if (wearable == null) { return InvSlotType.None; }
            var slot = InvSlotType.None;
            foreach (var name in wearable.GetAttributeString("slots", "").Split(','))
            {
                if (!Enum.TryParse(name.Trim(), true, out InvSlotType part)) { return InvSlotType.None; }
                if (part is InvSlotType.Any or InvSlotType.LeftHand or InvSlotType.RightHand) { continue; }
                if (part is not (InvSlotType.Head or InvSlotType.Headset or InvSlotType.InnerClothes or InvSlotType.OuterClothes or InvSlotType.Bag) ||
                    (slot != InvSlotType.None && slot != part)) { return InvSlotType.None; }
                slot = part;
            }
            return slot;
        }

        /// <summary>Sprite limbs follow Wearable's default of Head. Unknown limbs cannot establish a comparison.</summary>
        private static HashSet<LimbType> CoveredLimbs(ItemPrefab prefab)
        {
            var wearable = Outfit.WearableElement(prefab);
            if (wearable == null) { return null; }
            var limbs = new HashSet<LimbType>();
            foreach (var sprite in wearable.GetChildElements("sprite"))
            {
                if (sprite.GetAttribute("texture") == null ||
                    !Enum.TryParse(sprite.GetAttributeString("limb", "Head"), true, out LimbType limb) ||
                    !(Outfit.LimbShare(limb) > 0f)) { return null; }
                limbs.Add(limb);
            }
            return limbs.Count == 0 ? null : limbs;
        }

        /// <summary>Only identical sets qualify. Even two items both labelled "limbs" may protect different arms.</summary>
        internal static bool SameProtection(ItemPrefab a, ItemPrefab b) =>
            a != null && b != null && CoveredLimbs(a) is HashSet<LimbType> left &&
            CoveredLimbs(b) is HashSet<LimbType> right && left.SetEquals(right);

        /// <summary>Compact location label only. Never used for determining whether two sets are equivalent.</summary>
        internal static string Region(ItemPrefab prefab)
        {
            var limbs = CoveredLimbs(prefab);
            if (limbs == null) { return null; }
            bool head = false, torso = false, arms = false, legs = false;
            foreach (var limb in limbs)
            {
                switch (limb)
                {
                    case LimbType.Head: head = true; break;
                    case LimbType.Torso or LimbType.Waist: torso = true; break;
                    case LimbType.LeftHand or LimbType.RightHand or LimbType.LeftForearm or LimbType.RightForearm or
                        LimbType.LeftArm or LimbType.RightArm: arms = true; break;
                    case LimbType.LeftThigh or LimbType.RightThigh or LimbType.LeftLeg or LimbType.RightLeg or
                        LimbType.LeftFoot or LimbType.RightFoot: legs = true; break;
                    default: return null;
                }
            }
            if (torso && arms && legs) { return head ? "body" : "outfit"; }
            if (!head && !torso && (arms || legs)) { return "limbs"; }
            if (arms || legs || head == torso) { return null; }
            return head ? "head" : "torso";
        }

        private static void ReadWearStats(ItemPrefab prefab, ContentXElement wearable, List<Stat> output)
        {
            float depth = FixedDepth(prefab.ConfigElement, wearable);
            if (depth > 0f) { MeasureStat(output, "pressure", depth, "m"); }
            // Static modifiers belong to the clothing. The wearer's own skills and talents are separate.
            var bonuses = new Dictionary<string, float>(StringComparer.Ordinal);
            foreach (var skill in wearable.GetChildElements("SkillModifier"))
            {
                string id = skill.GetAttributeString("skillidentifier", "").Trim().ToLowerInvariant();
                if (id is "helm" or "electrical" or "mechanical" or "medical" or "weapons")
                {
                    bonuses[id] = bonuses.GetValueOrDefault(id) + AttributeNumber(skill, "skillvalue");
                }
            }
            foreach (var stat in wearable.GetChildElements("StatValue"))
            {
                string id = stat.GetAttributeString("stattype", "").Trim().ToLowerInvariant() switch
                {
                    "helmskillbonus" => "helm",
                    "electricalskillbonus" => "electrical",
                    "mechanicalskillbonus" => "mechanical",
                    "medicalskillbonus" => "medical",
                    "weaponsskillbonus" => "weapons",
                    "walkingspeed" => "walk",
                    "swimmingspeed" => "swim",
                    "movementspeed" => "move",
                    "propulsionspeed" => "propel",
                    "repairspeed" => "workbonus",
                    _ => null
                };
                if (id != null) { bonuses[id] = bonuses.GetValueOrDefault(id) + AttributeNumber(stat, "value"); }
            }
            // A missing static modifier on a known wearable contributes zero. An unreadable value stays unknown.
            foreach (string id in new[] { "helm", "electrical", "mechanical", "medical", "weapons" })
            {
                MeasureStat(output, id, bonuses.GetValueOrDefault(id));
            }
            foreach (string id in new[] { "walk", "swim", "move", "propel", "workbonus" })
            {
                MeasureStat(output, id, bonuses.GetValueOrDefault(id) * 100f, "%");
            }
            if (CoveredLimbs(prefab) == null ||
                wearable.GetChildElements("DamageModifier").Any(m => m.GetChildElement("Conditional") != null)) { return; }
            var table = Outfit.ModifiersOf(prefab);
            if (table.Coverage <= 0f) { return; }
            Protection("gunshot", "gunshotwound");
            Protection("bite", "bitewounds");
            Protection("blunt", "blunttrauma");
            Protection("laceration", "lacerations");
            Protection("burn", "burn");
            Protection("bleeding", "bleeding");
            Protection("explosion", "explosiondamage");

            void Protection(string key, string affliction)
            {
                var id = affliction.ToIdentifier();
                if (!AfflictionPrefab.Prefabs.TryGet(id, out var wound)) { return; }
                float multiplier = 1f;
                foreach (var modifier in table.Modifiers)
                {
                    if (!modifier.MatchesAffliction(id, wound.AfflictionType)) { continue; }
                    // Partial arcs depend on impact direction. A probability modifier changes the chance, not severity.
                    if (!(modifier.ArmorSector.Y - modifier.ArmorSector.X >= 360f)) { return; }
                    multiplier *= modifier.DamageMultiplier;
                }
                // An understood wearable without a matching modifier has zero base mitigation.
                // Pair keeps this zero only if the other column has a non-zero measurement.
                MeasureStat(output, key, 100f * (1f - multiplier), "%");
            }
        }

        /// <summary>Only an unconditional, constant OnWearing value applies regardless of fuel, power and other effects.</summary>
        private static float FixedDepth(ContentXElement root, ContentXElement wearable)
        {
            float depth = 0f;
            foreach (var effect in root.GetChildElements("StatusEffect").Concat(wearable.GetChildElements("StatusEffect")))
            {
                if (effect.GetAttribute("pressureprotection") == null ||
                    !effect.GetAttributeString("type", "").Equals("OnWearing", StringComparison.OrdinalIgnoreCase)) { continue; }
                if (!effect.GetAttributeBool("setvalue", false) || !effect.GetAttributeBool("disabledeltatime", false) ||
                    !effect.GetAttributeString("target", "").Split(',').Any(t => t.Trim().Equals("Character", StringComparison.OrdinalIgnoreCase)) ||
                    effect.GetChildElement("Conditional") != null || effect.GetChildElement("RequiredItem") != null ||
                    effect.GetChildElement("RequiredItems") != null) { return 0f; }
                float value = AttributeNumber(effect, "pressureprotection");
                if (!(value > 0f) || (depth != 0f && depth != value)) { return 0f; }
                depth = value;
            }
            return depth;
        }
    }
}
#endif
