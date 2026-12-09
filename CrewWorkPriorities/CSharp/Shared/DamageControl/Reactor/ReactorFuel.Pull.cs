using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// When a worn rod comes out (2.20.7). The swap is still sent at &lt;ReactorFuel low&gt; or when the rod would run out
    /// within &lt;ReactorFuel lead&gt; seconds, and only while the other rods can't carry the load (else it burns to 0 in
    /// place). But last night it came out at 9-13 %: too empty to reload (a spare needs 20 %) and too full for vanilla's
    /// recycle recipe (10 % or less), so every swap left one more dead rod in a cabinet or a pocket. Now the bot waits at
    /// the reactor with the new rod until the worn one is down to the recycle line (<see cref="PullAt"/>), unless it would
    /// run out within <see cref="HoldSafety"/> seconds first. The line is read from the rod's own recycle recipe, so a
    /// modded rod uses its own.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>The wait at the reactor never runs closer to the rod's end than this (s): the swap is one frame once there.</summary>
        internal const float HoldSafety = 8f;

        private static readonly Dictionary<ItemPrefab, float> recycleMax = new Dictionary<ItemPrefab, float>();

        /// <summary>
        /// Round start (2.21.1, E-06, &lt;StationFixes contentcache&gt;): the rods' recycle lines are read again from the loaded
        /// content (a mod changed in the main menu without a restart is seen). Off: kept for the process, 2.21.0.
        /// </summary>
        private static void ResetContent()
        {
            // Qualified: ReactorFuel has a member of its own called Fixes.
            if (CrewWorkPriorities.Fixes.ContentCache.On) { recycleMax.Clear(); }
        }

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

        /// <summary>A worn rod comes out at this (%) or less: the recycle line, never above &lt;ReactorFuel low&gt;.</summary>
        internal static float PullAt(ItemPrefab rod) => Math.Min(Settings.Low, SpentAt(rod));

        /// <summary>
        /// The bot at the reactor waits with the swap: the worn rod is still above the line it should come out at, and it
        /// would last longer than <paramref name="safety"/> seconds (the caller asks only while a burn is measured, so the
        /// wait always ends).
        /// </summary>
        internal static bool HoldsPull(float condition, float pullAt, float secondsLeft, float safety) => condition > pullAt && secondsLeft > safety;

        /// <summary>
        /// Why the bot at this reactor doesn't swap yet (null: now): waiting for the worn rod to burn down to the recycle
        /// line. Only a swap with a worn rod still burning, and only with &lt;ReactorFuel wait&gt;.
        /// </summary>
        private static string HoldReason(Watch watch, Item worn)
        {
            if (!Settings.Wait || worn == null || worn.Removed || worn.Condition <= 0f || !watch.Container.Inventory.Contains(worn)) { return null; }
            // 2.21.0: with a warden on this reactor the swap waits for the swap point at the burn now, in condition points.
            if (Fixes && WardenAt(watch.Item) != null)
            {
                float burn = FuelClock.BurnNow(Exempt(watch.Item) ? 0f : watch.Reactor.FissionRate, Consumption(watch.Reactor));
                return FuelClock.SwapNow(worn.Condition, burn, Settings.LastSwapAt) ? null : $"在旁邊等 {worn.Name} 燒到剩約 {Settings.LastSwapAt:0} 秒再換（剩 {worn.ConditionPercentage:0.#}%）";
            }
            // Not burning, or no burn measured (docked where rods don't burn, a reactor just switched on): nothing to wait for.
            if (watch.Rate <= 0f) { return null; }
            float condition = worn.ConditionPercentage;
            float pullAt = PullAt(worn.Prefab);
            float left = condition / watch.Rate;
            return HoldsPull(condition, pullAt, left, HoldSafety)
                ? $"在旁邊等 {worn.Name} 燒到 {pullAt:0}% 再換（剩 {condition:0}%，約 {left:0} 秒，到那時才回收得了）" : null;
        }

        /// <summary>For the smoke check: the condition a worn rod in this reactor would come out at under the rule (its weakest live rod's line).</summary>
        internal static float PullLineOf(Item reactor)
        {
            var container = reactor?.GetComponent<Barotrauma.Items.Components.ItemContainer>();
            if (container?.Inventory == null) { return float.NaN; }
            var lines = LiveRods(container).Select(r => PullAt(r.Prefab)).ToList();
            return lines.Count == 0 ? float.NaN : lines.Min();
        }
    }
}
