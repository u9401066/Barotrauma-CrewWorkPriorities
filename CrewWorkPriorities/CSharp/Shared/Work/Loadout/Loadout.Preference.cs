using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>One estimate of lasting hull work for pickup, retention, upgrades and production.</summary>
    internal static partial class Loadout
    {
        /// <summary>
        /// Relative to the standard tool at normal quality. Cap the influence of range and unusual
        /// consumption. Unknown draw is neutral. The supply left in an individual tool never enters this score.
        /// </summary>
        internal static float ToolScore(GearEntry entry, ItemPrefab prefab, int quality)
        {
            if (entry.ReferenceWork == 0f || !entry.FitsTool(prefab)) { return 0f; }
            var f = ItemCatalog.Of(prefab);
            float work = f.HullWork / entry.ReferenceWork * Math.Max(0f, 1f + f.HullQuality * quality);
            float reach = Math.Clamp(f.BeamRange / 150f, 0.5f, 1.5f);
            float use = Math.Clamp(f.SupplyDraw - 1f, 0f, 3f);
            return 100f * work * (0.8f + 0.2f * reach) / (1f + 0.1f * use);
        }

        /// <summary>Only an initial fetch rewards a ready unit. A better tool must stand on its own merits.</summary>
        internal static float ReadyScore(GearEntry entry, Item item, Character bot)
        {
            float score = ScoreItem(entry, item, bot);
            if (entry.ReferenceWork == 0f || score <= 0f) { return score; }
            if (UnsafeLoad(item)) { return 0f; }
            float left = LoadedPercent(entry, item);
            return left <= entry.FillMin ? score * 0.1f : score * (1f + left / 1000f);
        }

        internal static bool ReadyUpgrade(GearEntry entry, Item item) =>
            !UnsafeLoad(item) && (entry.ReferenceWork == 0f || LoadedPercent(entry, item) > entry.FillMin);

    }
}
