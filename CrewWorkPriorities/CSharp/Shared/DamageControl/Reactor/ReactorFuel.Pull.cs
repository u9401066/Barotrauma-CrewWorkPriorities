using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// When a worn rod comes out. The swap is sent when the rod would run out within &lt;ReactorFuel lead&gt; seconds, and only
    /// while the other rods can't carry the load (else it burns to 0 in place). The bot waits at the reactor with the next one in
    /// hand until the worn one has &lt;ReactorFuel lastswapat&gt; seconds left (2.27.0; from 2.20.7 it came out at the recycle line,
    /// 10 %, unless a warden stood there). What still counts as spent is read from the rod's own recycle recipe, so a modded rod
    /// uses its own.
    /// </summary>
    internal static partial class ReactorFuel
    {
        private static Dictionary<ItemPrefab, float> recycleMax => Mine.recycleMax;

        /// <summary>
        /// The highest condition (%) a recycle recipe takes this rod at: a recipe (any prefab's, any mod's) that requires this
        /// very prefab with usecondition="false" and a maxcondition below 1 (vanilla: fuelrod, maxcondition 0.1 → 10 %).
        /// NaN when there is none.
        /// </summary>
        internal static float RecycleMax(ItemPrefab rod)
        {
            if (rod == null) { return float.NaN; }
            if (recycleMax.TryGetValue(rod, out float known)) { return known; }
            float max = float.NaN;
            try
            {
                foreach (var prefab in ItemPrefab.Prefabs)
                {
                    foreach (var recipe in prefab.FabricationRecipes.Values)
                    {
                        foreach (var required in recipe.RequiredItems)
                        {
                            if (required.UseCondition || required.MaxCondition >= 1f || !required.ItemPrefabs.Contains(rod)) { continue; }
                            float percent = required.MaxCondition * 100f;
                            max = float.IsNaN(max) ? percent : Math.Max(max, percent);
                        }
                    }
                }
            }
            catch (Exception e) { ModLog.Error("ReactorFuel.RecycleMax", e); }
            recycleMax[rod] = max;
            return max;
        }

        /// <summary>A rod at or below this (%) is spent: what its recycle recipe takes, else <see cref="SpentDefault"/>.</summary>
        internal static float SpentAt(ItemPrefab rod)
        {
            float max = RecycleMax(rod);
            return float.IsNaN(max) ? SpentDefault : max;
        }

        /// <summary>
        /// Why the bot at this reactor doesn't swap yet (null: now): the worn rod still has more than &lt;ReactorFuel lastswapat&gt;
        /// seconds at the burn now. Only while it burns, never in danger, and only with &lt;ReactorFuel wait&gt;. Read every frame.
        /// </summary>
        private static string HoldReason(Watch watch, Item worn)
        {
            if (!Settings.Wait || worn == null || worn.Removed || worn.Condition <= 0f || watch.Clock.Danger != null || !watch.Container.Inventory.Contains(worn)) { return null; }
            float burn = FuelClock.BurnNow(Exempt(watch.Item) ? 0f : watch.Reactor.FissionRate, Consumption(watch.Reactor));
            return burn <= 0f || FuelClock.SwapNow(worn.Condition, burn, Settings.LastSwapAt) ? null
                : $"在旁邊等 {worn.Name} 燒到剩約 {Settings.LastSwapAt:0} 秒再換（剩 {worn.ConditionPercentage:0.#}%，約 {worn.Condition / burn:0} 秒）";
        }
    }
}
