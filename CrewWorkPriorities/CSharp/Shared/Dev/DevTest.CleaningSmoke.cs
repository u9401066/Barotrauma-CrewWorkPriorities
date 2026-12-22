// 2.23.0 K3. Called by the group "哨站" (DevTest.HarborSmoke.cs): the seam to the other mod's vents on this round's real items,
// read-only; the vents come from vanilla's own component, not from the reader under test.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The live check's part of the group "哨站" about dirt and vent nests (2.23.0).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// "哨站：通風口的蟲巢讀得到": with content that declares an infestation rule, every air vent (vanilla's Vent component,
        /// tagged vent) of the sub and our joined station answers the nest reader; without it none does. No vent: nothing to check.
        /// </summary>
        private static void VentReader()
        {
            var ventTag = "vent".ToIdentifier();
            int seen = 0;
            var wrong = new List<string>();
            foreach (var item in ItemScan.World)
            {
                if (item.Removed || !item.HasTag(ventTag) || item.GetComponent<Vent>() == null || !HomeScope.IsHome(item.Submarine)) { continue; }
                seen++;
                if (VentFacts.Read(item) != null != (VentFacts.Rule != null)) { wrong.Add($"{item.Name}（{item.ID}）"); }
            }
            if (seen == 0) { return; }
            Check("哨站：通風口的蟲巢讀得到（沒有會長蟲巢的內容時都不讀）", wrong.Count == 0, $"{wrong.Count}/{seen} 個不對：{Few(wrong)}");
        }
    }
}
