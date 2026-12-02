using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Loot and minerals, and who has claimed them.</summary>
    internal static partial class Escort
    {
        internal static bool IsLoose(Item item)
        {
            if (item == null || item.Removed || item.ParentInventory != null || item.GetComponent<Pickable>() == null) { return false; }
            var holdable = item.GetComponent<Holdable>();
            return holdable == null || !holdable.Attached;
        }

        internal static bool IsMineral(Item item) => item?.GetComponent<LevelResource>() != null;

        /// <summary>Still on the rock, and something a bot can get off it (cut loose or picked by hand).</summary>
        internal static bool IsAttachedMineral(Item item) =>
            item != null && !item.Removed && item.ParentInventory == null && item.GetComponent<LevelResource>() is LevelResource r && r.Attached &&
            Gathering.WayOf(item) != Gathering.Way.None;

        /// <summary>Loose items near the charge a helper may take: what the charge dropped, minerals cut loose.</summary>
        internal static IEnumerable<Item> LootNear(Character charge, float range, double now)
        {
            float range2 = range * range;
            foreach (var pair in dropped)
            {
                var item = pair.Key;
                if (pair.Value.Charge != charge || !IsLoose(item)) { continue; }
                if (Vector2.DistanceSquared(item.WorldPosition, charge.WorldPosition) > range2) { continue; }
                yield return item;
            }
            foreach (var pair in looseSince)
            {
                var item = pair.Key;
                if (now - pair.Value < LooseDelay || !IsLoose(item) || dropped.ContainsKey(item)) { continue; }
                if (Vector2.DistanceSquared(item.WorldPosition, charge.WorldPosition) > range2) { continue; }
                yield return item;
            }
        }

        /// <summary>Minerals still on the walls near the charge.</summary>
        internal static IEnumerable<Item> MineralsNear(Character charge, float range)
        {
            float range2 = range * range;
            foreach (var item in resources)
            {
                if (!IsAttachedMineral(item)) { continue; }
                if (Vector2.DistanceSquared(item.WorldPosition, charge.WorldPosition) > range2) { continue; }
                yield return item;
            }
        }

        internal static bool ClaimedByOther(Item item, Character bot) =>
            claims.TryGetValue(item, out var by) && by != bot && !by.Removed && !by.IsDead;

        internal static void Claim(Item item, Character bot) { if (item != null) { claims[item] = bot; } }

        internal static void Release(Item item, Character bot)
        {
            if (item != null && claims.TryGetValue(item, out var by) && by == bot) { claims.Remove(item); }
        }
    }
}
