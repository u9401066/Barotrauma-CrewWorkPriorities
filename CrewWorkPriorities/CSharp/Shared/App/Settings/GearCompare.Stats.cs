#if CLIENT
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>Read the local player's hands and wearable slot. Never inspect other inventories or start a catalog build.</summary>
    internal static partial class GearCompare
    {
        private static ItemFacts CatalogEntry(ItemPrefab prefab) => ItemCatalog.Count > 0 ? ItemCatalog.Of(prefab) : null;

        private static float AttributeNumber(ContentXElement node, string key, float fallback = float.NaN)
        {
            string raw = node?.GetAttribute(key)?.Value;
            if (raw == null) { return fallback; }
            return float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : float.NaN;
        }

        private static void MeasureStat(List<Stat> output, string key, float value, string unit = "", int better = 1)
        {
            if (float.IsFinite(value)) { output.Add(new Stat(key, value, unit, better)); }
        }

        [Flags]
        private enum HandUse { None = 0, Wrench = 1, Driver = 2, Weld = 4, Cut = 8, Gun = 16, Melee = 32 }

        /// <summary>A wrench may also be a melee weapon. Match its maintenance role first.</summary>
        private static HandUse UsedFor(ItemPrefab prefab)
        {
            var use = HandUse.None;
            if (prefab.Tags.Contains("wrenchitem".ToIdentifier())) { use |= HandUse.Wrench; }
            if (prefab.Tags.Contains("screwdriveritem".ToIdentifier())) { use |= HandUse.Driver; }
            if (use != HandUse.None) { return use; }
            var facts = CatalogEntry(prefab);
            if (facts?.HullWork > 0f) { return HandUse.Weld; }
            if (facts?.HullWork < 0f) { return HandUse.Cut; }
            var weapon = facts?.Weapon;
            if (weapon?.IsWeapon != true || weapon.Tier == WeaponTier.Special) { return HandUse.None; }
            return weapon.Ranged ? HandUse.Gun : HandUse.Melee;
        }

        /// <summary>Prefer an identical item when dual wielding. A slung rifle cannot stand in for a backpack.</summary>
        internal static Item Equipped(ItemPrefab candidate, Character who)
        {
            if (candidate == null || who == null || who.Removed || who.Inventory == null) { return null; }
            var use = UsedFor(candidate);
            var slot = WearSlot(candidate);
            Item held = null;
            foreach (var item in who.HeldItems)
            {
                if (item == null || item.Removed) { continue; }
                if (item.Prefab == candidate && (slot == InvSlotType.None || CatalogEntry(candidate)?.Weapon?.WeaponLike == true)) { return item; }
                if (held == null && (use & UsedFor(item.Prefab)) != HandUse.None) { held = item; }
            }
            if (slot == InvSlotType.None) { return held; }
            var worn = who.Inventory.GetItemInLimbSlot(slot);
            if (worn == null || worn.Removed || WearSlot(worn.Prefab) != slot) { return held; }
            if (worn.Prefab == candidate) { return worn; }
            if (CatalogEntry(candidate)?.Diving != CatalogEntry(worn.Prefab)?.Diving) { return held; }
            if (use != HandUse.None) { return held ?? ((use & UsedFor(worn.Prefab)) != HandUse.None ? worn : null); }
            if (CatalogEntry(candidate)?.Weapon?.WeaponLike == true || CatalogEntry(worn.Prefab)?.Weapon?.WeaponLike == true) { return null; }
            return worn;
        }

        /// <summary>All measurements are base values. A known quality is a separate row, never applied to only one column.</summary>
        internal static void Describe(ItemPrefab prefab, int? quality, List<Stat> output)
        {
            if (prefab == null || output == null) { return; }
            int before = output.Count;
            var root = prefab.ConfigElement;
            var facts = CatalogEntry(prefab);
            if (quality is int level && level >= 0 && root?.GetChildElement("Quality") != null)
            {
                MeasureStat(output, "quality", level, better: 0);
            }
            var wearable = Outfit.WearableElement(prefab);
            if (wearable != null) { ReadWearStats(prefab, wearable, output); }
            bool handTool = (UsedFor(prefab) & (HandUse.Wrench | HandUse.Driver)) != HandUse.None;
            if (handTool || prefab.AddedRepairSpeedMultiplier != 0f)
            {
                MeasureStat(output, "repair", prefab.AddedRepairSpeedMultiplier * 100f, "%");
            }
            if (facts?.HullWork > 0f || facts?.HullWork < 0f)
            {
                MeasureStat(output, facts.HullWork > 0f ? "weld" : "cut", Math.Abs(facts.HullWork), "/s");
            }
            if (facts?.BeamRange > 0f) { MeasureStat(output, "reach", facts.BeamRange, "px"); }
            if (!handTool && facts?.Weapon?.Traits is WeaponTraits t && (t.Ranged || t.Melee))
            {
                ReadWeaponStats(root, t, output);
            }
            else if (facts?.Diving != true && root?.GetChildElement("RepairTool") == null &&
                root?.GetChildElement("ItemContainer") is ContentXElement container)
            {
                float slots = AttributeNumber(container, "capacity");
                foreach (var sub in container.GetChildElements("SubContainer")) { slots += AttributeNumber(sub, "capacity"); }
                if (slots > 0f && slots == MathF.Truncate(slots)) { MeasureStat(output, "slots", slots); }
            }
            int stack = prefab.MaxStackSizeCharacterInventory > 0 ? prefab.MaxStackSizeCharacterInventory : prefab.MaxStackSize;
            if (stack > 1 || output.FindIndex(before, v => v.Value != 0f || !Bonus(v.Key)) < 0)
            {
                MeasureStat(output, "stack", Math.Max(stack, 1));
            }
        }

        /// <summary>Read declared base firing stats. Hit, stun and DPS from the AI's usual round are estimates.</summary>
        private static void ReadWeaponStats(ContentXElement root, WeaponTraits t, List<Stat> output)
        {
            var component = root?.GetChildElement(t.Ranged ? "RangedWeapon" : "MeleeWeapon");
            if (component == null) { return; }
            if (t.Hands > 0) { MeasureStat(output, "hands", t.Hands, better: -1); }
            float reload = AttributeNumber(component, "reload");
            if (reload > 0f) { MeasureStat(output, "interval", reload, "s", -1); }
            if (!t.Ranged) { return; }
            // Defaults are the serialized RangedWeapon values. Penetration here excludes projectile penetration.
            MeasureStat(output, "power", 100f * AttributeNumber(component, "weapondamagemodifier", 1f), "%");
            MeasureStat(output, "pierce", 100f * AttributeNumber(component, "penetration", 0f), "%");
            MeasureStat(output, "spread", AttributeNumber(component, "spread", 0f), "°", -1);
            float count = AttributeNumber(component, "projectilecount", 1f);
            if (count > 0f && count == MathF.Truncate(count)) { MeasureStat(output, "projectiles", count, better: 0); }
        }
    }
}
#endif
