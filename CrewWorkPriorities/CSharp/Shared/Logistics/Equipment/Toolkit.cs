using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 維修工具 (hand tools for repairs). What speeds a repair up is the kind of tool in the hands (vanilla's
    /// "addedrepairspeedmultiplier": the repair pack 20 %, the heavy wrench 40 %), not its quality: vanilla reads the
    /// quality of the machine there. So faster kinds are preferred, and for whoever needs both a wrench and a
    /// screwdriver one tool that is both comes first: the two single ones go back into a cabinet and free their places.
    /// (Welding and cutting use the tool component and the matching quality stat.)
    /// </summary>
    internal static class Toolkit
    {
        internal static Module Register() => new Module("維修工具") { Sections = new[] { new SettingsSection("Toolkit", Settings.Load) } };

        /// <summary>&lt;Toolkit&gt;: faster repair tools, and one that replaces two.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;

            public static void Load(SectionReader r) => Enabled = r.Bool("enabled", true);
        }

        private static readonly Identifier[] Kinds = new[] { "wrenchitem", "screwdriveritem" }.Select(s => s.ToIdentifier()).ToArray();
        /// <summary>Saving a slot is worth more than the difference between any two tools' speed.</summary>
        private const float SavesSlot = 0.5f;

        internal static bool Is(Item item) => item != null && Kinds.Any(item.HasTag);

        internal static bool IsFor(GearEntry entry) => Settings.Enabled && entry is CarryEntry && entry.Items.Any(Kinds.Contains);

        private static float Speed(Item item) => item.Prefab.AddedRepairSpeedMultiplier;

        /// <summary>Added to an item's score among its like (below the steps between the items a list names).</summary>
        internal static float Extra(Character bot, ItemPrefab item)
        {
            if (!Settings.Enabled || !Kinds.Any(item.Tags.Contains)) { return 0f; }
            return Math.Clamp(item.AddedRepairSpeedMultiplier, 0f, 1f) + (bot != null && Needed(bot, item) > 1 ? SavesSlot : 0f);
        }

        /// <summary>How many of the kinds of tool it's meant to carry this one is.</summary>
        private static int Needed(Character bot, ItemPrefab item)
        {
            var profile = Config.GetProfile(bot);
            return profile == null ? 0 : Kinds.Count(kind => item.Tags.Contains(kind) && Loadout.CarryFor(bot, profile).Any(e => e.Items.Contains(kind)));
        }

        /// <summary>Something already kept does all this one does, at least as fast.</summary>
        internal static bool Replaced(Item item, IEnumerable<Item> kept) =>
            Settings.Enabled && Is(item) && kept.Any(k => k != item && k.Prefab != item.Prefab && Kinds.All(kind => !item.HasTag(kind) || k.HasTag(kind)) && Speed(k) >= Speed(item));
    }
}
