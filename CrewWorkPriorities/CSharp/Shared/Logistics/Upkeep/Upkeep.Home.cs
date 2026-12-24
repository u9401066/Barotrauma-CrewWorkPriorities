using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.1 (母港自主): the home upkeep's part in the home loop. Read-only counters for the home backlog (the overhauls
    /// left) and the docked summary (overhauls finished), and for Harbor's Spares jobs whether the station is restocked at
    /// all and what the sub keeps of a spare before the station gets any.
    /// </summary>
    internal static partial class Upkeep
    {
        /// <summary>Overhaul targets the last scan found (0 when not docked, off, or home isn't quiet).</summary>
        private static ref int overhaulTargets => ref Mine.overhaulTargets;

        /// <summary>The home backlog: devices below the overhaul line someone could start on, plus the overhauls under way.</summary>
        internal static int OverhaulLeft => overhaulTargets + overhauls.Count;

        /// <summary>Overhauls finished this round (the docked summary counts the stay's from its mark at docking).</summary>
        internal static int Overhauled => overhauled;

        /// <summary>The station's spares are kept up from the sub's (&lt;Upkeep restock&gt;, with the home upkeep on).</summary>
        internal static bool Restocks => Settings.Enabled && Settings.Restock;

        /// <summary>What the sub keeps of this spare's kind before the station gets any: its readiness list, plus the medic's share of a medical ingredient.</summary>
        internal static int SubKeepOf(Item sample) =>
            sample == null ? 0 : SubKeep(Readiness.SubKeeps(sample), MedicalIngredient(sample.Prefab), Settings.MedKeep);

        /// <summary>What the recipes said, per item (<see cref="MedicalIngredient"/>).</summary>
        private static Dictionary<ItemPrefab, bool> ingredient => Mine.ingredient;

        /// <summary>A fuel that a medical recipe also takes (ethanol): the medic's share stays aboard. Read from the loaded recipes, any mod's.</summary>
        private static bool MedicalIngredient(ItemPrefab prefab)
        {
            if (prefab == null) { return false; }
            if (ingredient.TryGetValue(prefab, out bool known)) { return known; }
            bool used = ItemPrefab.Prefabs.Any(p => MedicalCrafting.Medicine(p) && p.FabricationRecipes.Values.Any(r => r.RequiredItems.Any(ri => ri.ItemPrefabs.Contains(prefab))));
            ingredient[prefab] = used;
            return used;
        }
    }
}
