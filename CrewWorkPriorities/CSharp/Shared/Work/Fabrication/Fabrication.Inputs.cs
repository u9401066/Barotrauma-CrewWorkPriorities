using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A single authorized batch keeps its actual inputs through the game's last refresh.</summary>
    internal static partial class Fabrication
    {
        private sealed class BatchInputs
        {
            public Character Maker;
            public FabricationRecipe Recipe;
            public Item[] Parts;
        }

        internal static bool CanBindInputs() => Modules.Patched("製造管理") &&
            Modules.All.Any(m => m.Name == "製造管理" && m.Failed == 0);

        /// <summary>Keep the order Gather used. Two pieces of the same metal must be two distinct objects.</summary>
        internal static bool ExactSet(FabricationRecipe recipe, IReadOnlyList<Item> parts, Inventory input)
        {
            int slot = 0;
            foreach (var requirement in recipe.RequiredItems)
            {
                for (int n = 0; n < requirement.Amount; n++)
                {
                    if (slot >= parts.Count) { return false; }
                    var item = parts[slot];
                    if (item == null || item.Removed || item.ParentInventory != input || !requirement.MatchesItem(item) ||
                        !requirement.IsConditionSuitable(item.ConditionPercentage)) { return false; }
                    for (int j = 0; j < slot; j++) { if (parts[j] == item) { return false; } }
                    slot++;
                }
            }
            return slot > 0 && slot == parts.Count;
        }

        internal static bool BindInputs(Fabricator fab, FabricationRecipe recipe, Character bot, List<Item> items)
        {
            if (!Config.IsAuthority || fab.fabricatedItem != null || !ExactSet(recipe, items, fab.InputContainer.Inventory)) { return false; }
            Mine.inputs[fab] = new BatchInputs { Maker = bot, Recipe = recipe, Parts = items.ToArray() };
            return true;
        }

        private static BatchInputs BatchOf(Fabricator fab)
        {
            if (!Config.IsAuthority || !Mine.inputs.TryGetValue(fab, out var batch)) { return null; }
            if (fab.user == batch.Maker && fab.fabricatedItem == batch.Recipe) { return batch; }
            Mine.inputs.Remove(fab);
            return null;
        }

        /// <summary>Vanilla refreshes the machine on start, update and completion. An incomplete set must fail CanBeFabricated.</summary>
        internal static void LimitInputs(Fabricator __instance)
        {
            var batch = BatchOf(__instance);
            if (batch == null) { return; }
            var pool = __instance.availableIngredients;
            if (!ExactSet(batch.Recipe, batch.Parts, __instance.InputContainer.Inventory))
            {
                pool.Clear();
                return;
            }
            foreach (var part in batch.Parts)
            {
                if (!pool.TryGetValue(part.Prefab.Identifier, out var same) || !same.Contains(part)) { pool.Clear(); return; }
            }
            foreach (var group in pool.Values) { group.RemoveAll(item => !batch.Parts.Contains(item)); }
        }

        /// <summary>Vanilla sorts by price. A dual-use metal chosen twice can draw an extra part from a linked cabinet.</summary>
        internal static void OrderedInputs(Fabricator __instance, ref IEnumerable<Item> __result)
        {
            var batch = BatchOf(__instance);
            if (batch != null) { __result = batch.Parts; }
        }

        internal static void EndInputs(Fabricator __instance)
        {
            if (Config.IsAuthority) { Mine.inputs.Remove(__instance); }
        }
    }
}
