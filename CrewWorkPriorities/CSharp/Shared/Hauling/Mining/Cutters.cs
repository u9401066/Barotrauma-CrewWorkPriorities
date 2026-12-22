using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Cutting tools, the modded ones included: what a tool runs on is read from the tool itself (a plasma cutter takes
    /// oxygen, an ion cutter or a mining drill batteries), never assumed.
    /// </summary>
    internal static class Cutters
    {
        internal static readonly Identifier Tag = "cuttingequipment".ToIdentifier();
        private static readonly Identifier Weapon = "weapon".ToIdentifier();
        private static readonly Identifier MobileContainer = "mobilecontainer".ToIdentifier();
        private static readonly Identifier Battery = "mobilebattery".ToIdentifier();
        /// <summary>Welding fuel in a cutter explodes.</summary>
        private static readonly Identifier WeldingFuel = "weldingtoolfuel".ToIdentifier();
        private static readonly Identifier[] Explosive = new[] { "weldingtoolfuel", "weldingfueltank", "incendiumfueltank" }.Select(s => s.ToIdentifier()).ToArray();
        /// <summary>A drill barely scratches a hull.</summary>
        private const float HullCutting = -0.3f;
        private const float FuelLeft = 10f;
        private const int MaxSpares = 3;
        private const double AboardTime = 5.0;

        private static readonly Dictionary<ItemPrefab, float> drains = new Dictionary<ItemPrefab, float>();
        private static readonly Dictionary<ItemPrefab, (bool Found, double Until)> aboard = new Dictionary<ItemPrefab, (bool, double)>();

        internal static void Reset()
        {
            drains.Clear();
            aboard.Clear();
        }

        /// <summary>
        /// Gets minerals off the rock and fits into a slot. Not weapons that count as cutting equipment (flamers), nor
        /// rigs worn on the back and held in both hands (they'd take the place of the bag).
        /// </summary>
        internal static bool Is(Item item) =>
            item != null && !item.Removed && item.Condition > 0f && item.HasTag(Tag) && !item.HasTag(Weapon) && item.AllowedSlots.Contains(InvSlotType.Any) &&
            item.GetComponent<RepairTool>() is RepairTool tool && tool.StructureFixAmount < 0f && tool.HitItems && tool.DeattachSpeed > 0f;

        internal static bool CutsHull(Item item) => Is(item) && item.GetComponent<RepairTool>().StructureFixAmount <= HullCutting;

        private static List<RelatedItem> Needs(Item tool) =>
            tool.GetComponent<RepairTool>() is RepairTool t && t.RequiredItems.TryGetValue(RelatedItem.RelationType.Contained, out var list) && list.Count > 0 ? list : null;

        private static bool Explodes(Item item) => Explosive.Any(item.HasTag);

        /// <summary>Something the tool runs on, with something left in it.</summary>
        internal static bool IsFuel(Item tool, Item item) =>
            item != null && !item.Removed && item.Condition > 0f && !Explodes(item) && Needs(tool) is List<RelatedItem> needs && needs.Any(n => n.MatchesItem(item));

        /// <summary>Ready to cut (a tool that needs no fuel always is).</summary>
        internal static bool Ready(Item tool)
        {
            if (!Is(tool)) { return false; }
            var inside = tool.OwnInventory?.AllItems.ToList() ?? new List<Item>();
            return !inside.Any(Explodes) && (Needs(tool) == null || inside.Any(i => IsFuel(tool, i)));
        }

        /// <summary>The identifiers and tags of its fuel (for vanilla's objectives).</summary>
        internal static ImmutableHashSet<Identifier> FuelIds(Item tool) =>
            Needs(tool)?.SelectMany(n => n.Identifiers).Where(id => id != WeldingFuel && !Explosive.Contains(id)).ToImmutableHashSet() ?? ImmutableHashSet<Identifier>.Empty;

        internal static string FuelName(Item tool)
        {
            var ids = FuelIds(tool);
            if (ids.Contains(Tags.OxygenSource)) { return "氧氣瓶"; }
            if (ids.Contains(Battery)) { return "電池"; }
            return ItemPrefab.Prefabs.FirstOrDefault(p => ids.Contains(p.Identifier) || ids.Any(id => p.Tags.Contains(id)))?.Name.Value ?? "燃料";
        }

        /// <summary>Why it can't be used, in words.</summary>
        internal static string NotReady(Item tool) => $"{tool.Name} 沒有能用的{FuelName(tool)}";

        internal static float Speed(Item tool) =>
            tool.GetComponent<RepairTool>() is RepairTool t ? t.DeattachSpeed * (1f + tool.GetQualityModifier(Quality.StatType.RepairToolDeattachTimeMultiplier)) : 0f;

        /// <summary>Condition its fuel loses per second of cutting (0: unknown or none).</summary>
        private static float Drain(Item tool)
        {
            if (drains.TryGetValue(tool.Prefab, out float known)) { return known; }
            float drain = 0f;
            foreach (var e in tool.Prefab.ConfigElement?.Element.Descendants() ?? Enumerable.Empty<System.Xml.Linq.XElement>())
            {
                string Value(string name) => e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
                if (!e.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase) || e.Parent?.Name.LocalName.Equals("RepairTool", StringComparison.OrdinalIgnoreCase) != true ||
                    Value("type")?.Equals("OnUse", StringComparison.OrdinalIgnoreCase) != true || Value("setvalue") == "true" ||
                    (Value("target") ?? Value("targettype"))?.Contains("Contained", StringComparison.OrdinalIgnoreCase) != true) { continue; }
                if (float.TryParse(Value("condition"), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v < 0f) { drain = Math.Max(drain, -v); }
            }
            return drains[tool.Prefab] = drain;
        }

        /// <summary>How many full ones to take along besides the one inside, to cut <paramref name="seconds"/> worth of minerals.</summary>
        internal static int Spares(Item tool, float seconds)
        {
            float drain = Drain(tool);
            if (drain <= 0f || Needs(tool) == null) { return 0; }
            // Half as much again for aiming.
            float each = 100f / drain;
            return Math.Clamp((int)Math.Ceiling(seconds * 1.5f / Math.Max(Speed(tool), 0.1f) / each) - 1, 0, MaxSpares);
        }

        /// <summary>Carried loose or in a bag, not in gear or another tool.</summary>
        internal static IEnumerable<Item> CarriedFuel(Character bot, Item tool) =>
            bot.Inventory?.FindAllItems(i => IsFuel(tool, i) && i.ConditionPercentage >= FuelLeft && (i.Container == null || i.Container.HasTag(MobileContainer)), recursive: true)
                ?? Enumerable.Empty<Item>();

        /// <summary>
        /// Fuel aboard to fetch for it, on a shelf or the floor: never out of gear, another tool or someone's inventory.
        /// (Vanilla's "contain item" takes any tank the bot has, the one in the suit it wears included.)
        /// </summary>
        internal static bool IsFuelSource(Character bot, Item tool, Item item, float min) =>
            IsFuel(tool, item) && item.ConditionPercentage >= min && item.GetRootInventoryOwner() is not Character && Loadout.IsRestockSource(item, bot) &&
            !Precious.IsPrecious(item) && (item.Container == null || item.Container.GetComponent<Pickable>() == null);

        /// <summary>The spare <see cref="Reload"/> would put in (null: none; the last oxygen tank stays for breathing with <paramref name="keepOne"/>).</summary>
        private static Item Fresh(Character bot, Item tool, bool keepOne)
        {
            var spares = CarriedFuel(bot, tool).OrderByDescending(i => i.ConditionPercentage).ToList();
            if (spares.Count == 0) { return null; }
            // The fullest tank is for breathing, too.
            bool breathes = keepOne && bot.NeedsAir && spares[0].HasTag(Tags.OxygenSource);
            return !breathes ? spares[0] : spares.Count == 1 ? null : spares[^1];
        }

        /// <summary>It carries a cutter that cuts now, or one it can reload from what it carries.</summary>
        internal static bool CanCut(Character bot) =>
            Carried(bot, ready: true) != null || (Carried(bot, ready: false) is Item empty && Fresh(bot, empty, keepOne: true) != null);

        /// <summary>
        /// Swaps in a spare it carries (loose or in a bag). Out there the last spare oxygen tank stays for breathing
        /// (<paramref name="keepOne"/>; aboard there's another one to be had). Null: there is none.
        /// </summary>
        internal static string Reload(Character bot, Item tool, bool keepOne = true)
        {
            if (!Is(tool) || tool.GetComponent<ItemContainer>()?.Inventory is not ItemInventory inventory) { return null; }
            if (Fresh(bot, tool, keepOne) is not Item fresh) { return null; }
            foreach (var old in inventory.AllItems.ToList())
            {
                if (!bot.Inventory.TryPutItem(old, bot, new[] { InvSlotType.Any }) && !Pockets.TryPack(bot, old)) { return null; }
            }
            return inventory.TryPutItem(fresh, bot) ? $"{tool.Name} 換上{FuelName(tool)}（{fresh.ConditionPercentage:0}%）" : null;
        }

        /// <summary>Fuel for it lies aboard where the bot can take it, or the bot carries some.</summary>
        internal static bool FuelAboard(Character bot, Item tool)
        {
            if (Needs(tool) == null || CarriedFuel(bot, tool).Any()) { return true; }
            double now = Timing.TotalTime;
            if (aboard.TryGetValue(tool.Prefab, out var cached) && now < cached.Until) { return cached.Found; }
            bool found = Item.ItemList.Any(i => IsFuelSource(bot, tool, i, FuelLeft * 2f));
            aboard[tool.Prefab] = (found, now + AboardTime);
            return found;
        }

        /// <summary>How good a choice it is: ready, or with fuel to be had, then how fast it cuts. 0: no use.</summary>
        internal static float Score(Character bot, Item tool) =>
            !Is(tool) ? 0f : Ready(tool) ? 2f * Speed(tool) : FuelAboard(bot, tool) ? Speed(tool) : 0f;

        /// <summary>The best one it carries; with <paramref name="ready"/> only one that cuts right now.</summary>
        internal static Item Carried(Character bot, bool ready) =>
            bot?.Inventory?.FindAllItems(i => ready ? Ready(i) : Is(i), recursive: true).OrderByDescending(i => Score(bot, i)).FirstOrDefault();

        /// <summary>One aboard it may take, worth taking.</summary>
        internal static bool IsSource(Character bot, Item item) =>
            Is(item) && Loadout.IsRestockSource(item, bot) && item.GetRootInventoryOwner() is not Character && !Precious.IsPrecious(item) && Score(bot, item) > 0f;
    }
}
