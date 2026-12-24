// 2.22.7, from the 12-18 rounds (FIXPLAN-1218 S7-2, S7-7; package F2). Called by the live check's group "哨站"
// (DevTest.HarborSmoke): read-only, only failures print; each compares what the crew chose with vanilla's own container rules.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The live checks of the 12-18 canister fixes (part of the group "哨站").</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// "空罐箱：收得下氧氣瓶" (&lt;StockFixes emptybin&gt;): every empties bin chosen this round takes, by vanilla's own slot
        /// rules (ItemContainer.CanBeContained), an empty oxygen tank of this round's content (12-18: a crate shelf, which takes
        /// only crates, was the bin aboard and at the station). "哨站搬運：不搬進原版會清空的貨箱" (&lt;HomeFixes cleanupcrates&gt;):
        /// no granted station carry goes into a container vanilla's cleanup empties again (tag allowcleanup). Nothing chosen
        /// or carried: nothing to check.
        /// </summary>
        private static void CanisterSmoke()
        {
            if (Fixes.EmptyBinSmall.On)
            {
                var tank = ItemPrefab.Prefabs.FirstOrDefault(p => p.Tags.Contains(Tags.OxygenSource) && p.Tags.Contains("smallitem".ToIdentifier()) &&
                    p.Tags.Contains("refillableoxygensource".ToIdentifier()));
                var bins = Empties.Bins.Where(b => b.Value != null && !b.Value.Removed).ToList();
                if (tank != null && bins.Count > 0)
                {
                    var bad = bins.Where(b => b.Value.GetComponent<ItemContainer>()?.CanBeContained(tank) != true)
                        .Select(b => $"{HomeScope.PlaceName(b.Key)} {b.Value.Name}#{b.Value.ID}").ToList();
                    Check($"空罐箱：收得下 {tank.Name.Value}（{bins.Count} 個）", bad.Count == 0, Few(bad));
                }
            }
            if (Fixes.CleanupCrates.On)
            {
                var carries = Harbor.CarryTargets.ToList();
                if (carries.Count > 0)
                {
                    var bad = carries.Where(c => Storage.EmptiedByCleanup(c.To)).Select(c => $"{c.Label} → {c.To.Name}#{c.To.ID}").ToList();
                    Check($"哨站搬運：不搬進原版會清空的貨箱（{carries.Count} 趟）", bad.Count == 0, Few(bad));
                }
            }
        }
    }
}
