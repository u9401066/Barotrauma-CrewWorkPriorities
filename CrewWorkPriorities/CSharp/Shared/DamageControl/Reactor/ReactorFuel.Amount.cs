using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>How much fuel is in there, and how much is needed.</summary>
    internal static partial class ReactorFuel
    {
        internal static IEnumerable<Item> Rods(ItemContainer container) => container.Inventory.AllItems.Where(i => i.HasTag(FuelTag));

        /// <summary>Rods that still burn (a spent one adds nothing).</summary>
        internal static IEnumerable<Item> LiveRods(ItemContainer container) => Rods(container).Where(i => i.Condition > 0f);

        /// <summary>The fuel all live rods add together (what the reactor shows as available fuel).</summary>
        internal static float Total(ItemContainer container) => LiveRods(container).Sum(i => Heat(container, i));

        /// <summary>
        /// The fuel this rod adds in this reactor: what the reactor's container sets for it ("AvailableFuel" of the matching
        /// Containable), plus what a custom rod sets itself. Read from the loaded data, so modded rods and reactors count.
        /// </summary>
        internal static float Heat(ItemContainer container, Item rod)
        {
            var key = (container.Item.Prefab as ItemPrefab, rod.Prefab as ItemPrefab);
            if (heats.TryGetValue(key, out float known)) { return known; }
            float heat = 0f;
            try
            {
                var rules = new List<RelatedItem>();
                if (container.ContainableItems != null) { rules.AddRange(container.ContainableItems); }
                if (container.AllSubContainableItems != null) { rules.AddRange(container.AllSubContainableItems); }
                foreach (var rule in rules.Distinct().Where(x => x != null && x.MatchesItem(rod)))
                {
                    heat += rule.StatusEffects.Sum(FuelOf);
                }
                if (rod.statusEffectLists != null && rod.statusEffectLists.TryGetValue(ActionType.OnContained, out var own))
                {
                    heat += own.Sum(FuelOf);
                }
            }
            catch (Exception e) { ModLog.Error("ReactorFuel.Heat", e); }
            if (heat <= 0f) { heat = DefaultHeat; }
            heats[key] = heat;
            return heat;
        }

        private static float FuelOf(StatusEffect effect)
        {
            if (effect == null) { return 0f; }
            float sum = 0f;
            foreach (var (name, value) in effect.PropertyEffects)
            {
                if (name != AvailableFuelProperty || value == null) { continue; }
                try { sum += Convert.ToSingle(value, CultureInfo.InvariantCulture); }
                catch (Exception) { }
            }
            return sum;
        }

        /// <summary>
        /// The least fuel that carries this load (% of the reactor's full output): the heat has to cover the turbine plus a
        /// working temperature of 50, and fission stops at the fuel level, so F x F / 50 >= load + 50. One uranium rod (80)
        /// carries about 78 %, a thorium rod (100) everything.
        /// </summary>
        internal static float NeededFuel(float load) => MathF.Sqrt(50f * (MathHelper.Clamp(load, 0f, 100f) + 50f));

        private static float Needed(Watch watch) => NeededFuel(watch.Peak + LoadMargin);
    }
}
