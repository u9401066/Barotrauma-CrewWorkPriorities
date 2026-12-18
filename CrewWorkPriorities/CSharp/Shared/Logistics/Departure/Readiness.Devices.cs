// contract 2.22.5 C0 (SPEC-2.22.5 §3.6 R7, §4.3). Owner after fan-out: K4 (the body: engines, ballast pumps and sonar with
// Item.ConditionPercentage below the Upkeep overhaul threshold; the readiness report and the ready.devices line, once per
// docking). A new part because Readiness.cs is 391 lines. Report only: nothing new picks a bot (the overhaul round repairs).
// Only while <ShipFixes readydevices> is on (K4). C0 body: neutral.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The departure check's devices below the overhaul threshold (2.22.5 R7, design B12).</summary>
    internal static partial class Readiness
    {
        /// <summary>Adds the sub's engines, ballast pumps and sonar below the overhaul threshold to <paramref name="into"/>. C0: none.</summary>
        internal static void LowDevices(List<Item> into)
        {
        }
    }
}
