using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What a bot has on it, and which of its things need filling.</summary>
    internal static partial class Loadout
    {
        private static readonly Identifier MedicalTag = "medical".ToIdentifier();
        private static Dictionary<(GearEntry entry, Identifier tool), Identifier[]> fillCache => Mine.fillCache;
        private static Dictionary<GearEntry, bool> medicalCache => Mine.medicalCache;
        private static ref int cacheVersion => ref Mine.cacheVersion;

        /// <summary>A carried item list made of medicine (bandages, morphine…).</summary>
        internal static bool IsMedical(GearEntry entry)
        {
            if (entry is not CarryEntry) { return false; }
            if (!medicalCache.TryGetValue(entry, out bool medical))
            {
                // A health scanner is a tool, not medicine: not rushed during damage control (HealthScanner: below the blood work).
                medical = entry.ByTreatment || entry.Items.Any(id => ItemPrefab.Prefabs.Any(p => (p.Identifier == id || p.Tags.Contains(id)) && p.Tags.Contains(MedicalTag) && !HealthScanner.IsScanner(p)));
                medicalCache[entry] = medical;
            }
            return medical;
        }

        // ---------- Loadout ----------

        public static int CountCarried(Character character, GearEntry entry) =>
            character.Inventory?.FindAllItems(entry.Matches, recursive: true).Count ?? 0;

        public static Item WornItem(Character character, WearEntry entry) =>
            character.Inventory?.GetItemInLimbSlot(entry.Slot);

        /// <summary>
        /// The bot wears what the entry asks for: a listed item, or (2.21.1) one Outfit put on in its place that protects at
        /// least as well (<see cref="Outfit.Covers"/>: the guard's heavy vest for its body armour). 2.21.3: a slot the combat
        /// loadout holds (a live record) is done whatever is in it, replace="true" entries too (SPEC C4, IB10).
        /// </summary>
        internal static bool WearDone(Character character, WearEntry entry, Item worn) =>
            (character != null && CombatGear.Holds(character, entry.Slot)) || (worn != null && (entry.Matches(worn) || Outfit.Covers(entry, worn, character)));

        /// <summary>已穿 worn / 缺 missing / 佔用 slot taken by something else / 潛水裝 left alone.</summary>
        public static string DescribeWear(Character character, WearEntry entry)
        {
            string slot = entry.Slot.ToString().ToLowerInvariant();
            var worn = WornItem(character, entry);
            if (WearDone(character, entry, worn)) { return $"{slot}已穿"; }
            if (!WorldState.Holds(entry.When)) { return $"{slot}(不適用)"; }
            if (worn == null) { return $"{slot}缺"; }
            return DivingGear.IsDivingGear(worn) ? $"{slot}(潛水裝)" : $"{slot}(佔用:{worn.Name})";
        }

        /// <summary>Remaining consumable, never tool condition. A negative value means the profile has no applicable refill.</summary>
        internal static float LoadedPercent(GearEntry entry, Item tool) => LoadedPercent(entry, tool, out _);

        private static float LoadedPercent(GearEntry entry, Item tool, out ItemContainer container)
        {
            container = tool?.GetComponent<ItemContainer>();
            if (entry.Fill.Length == 0 || container?.Inventory == null || CompatibleFills(entry, container).Length == 0) { return -1f; }
            float level = 0f;
            foreach (var item in container.Inventory.AllItems)
            {
                if (WrongTank(tool, item)) { return 0f; }
                if (entry.IsFill(item) && ToolInput(tool, item.Prefab) && container.ShouldBeContained(item, out _)) { level = Math.Max(level, item.ConditionPercentage); }
            }
            return level;
        }

        internal static bool NeedsFill(GearEntry entry, Item tool, out ItemContainer container)
        {
            float level = LoadedPercent(entry, tool, out container);
            return level >= 0f && level <= entry.FillMin;
        }

        /// <summary>The fill ids/tags this particular tool can actually hold (e.g. fuel for a welder, batteries for an electric one).</summary>
        private static Identifier[] CompatibleFills(GearEntry entry, ItemContainer container)
        {
            var key = (entry, container.Item.Prefab.Identifier);
            if (!fillCache.TryGetValue(key, out var fills))
            {
                fills = entry.Fill
                    .Where(id => ItemPrefab.Prefabs.Any(p => (p.Identifier == id || p.Tags.Contains(id)) && container.CanBeContained(p) && ToolInput(container.Item, p)))
                    .ToArray();
                fillCache[key] = fills;
            }
            return fills;
        }

        private static float Measure(Character character, GearEntry entry, bool fill)
        {
            if (fill)
            {
                return character.Inventory.FindAllItems(entry.Matches, recursive: true).Count(tool => !NeedsFill(entry, tool, out _));
            }
            if (entry is WearEntry wear)
            {
                var worn = WornItem(character, wear);
                return WearDone(character, wear, worn) ? 1f : 0f;
            }
            return CountCarried(character, entry);
        }
    }
}
