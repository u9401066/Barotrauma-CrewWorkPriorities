// What the test harness reads and sets in Exploration's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class Hazards
    {
        internal static void TestSource(Item item, float radius, float perSecond)
        {
            if (radius <= 0f) { testSources.Remove(item); knownSources.Remove(item); }
            else { testSources[item] = new SourceKind { Radius = radius, PerSecond = perSecond, Affliction = Radiation, What = AfflictionPrefab.Prefabs.TryGet(Radiation, out var p) ? p.Name.Value : "輻射病" }; }
            nextSourceList = 0.0;
        }

        internal static bool TestKnown(Item item) => knownSources.Contains(item);

        /// <summary>Dev harness: the hazards known right now.</summary>
        internal static string TestList(Character c) => string.Join("、", hazards.Select(h => $"{h.Reason}{(h.Hull != null ? $"@{Storage.HullName(h.Hull)}" : $" {h.Radius / 100f:0} 公尺")}{(c != null && h.For != null && !h.For(c) ? "（對他無害）" : "")}"));
    }

    internal static partial class Travel
    {
        /// <summary>When vanilla's pathfinder was last asked for this bot and what it said (the smoke check reads it).</summary>
        internal static bool VanillaHasWay(Character bot) => bot != null && chases.TryGetValue(bot, out var s) && s.VanillaWay;
    }
}
