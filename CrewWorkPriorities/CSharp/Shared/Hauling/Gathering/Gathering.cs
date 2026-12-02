using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What sticks to the rock out there, and how it comes off.
    /// Minerals require cutting equipment in the hands: cut loose, then picked up. Plants require nothing, and vanilla's
    /// tools only work on what requires one: a cutter burns on them forever, they are picked by hand (a second or so).
    /// Some only look like minerals (monsters in disguise, targets for a drill station): they never come off.
    /// </summary>
    internal static class Gathering
    {
        internal static Module Register() => new Module("採集") { Reset = Reset };

        internal enum Way { None, Hand, Tool }

        /// <summary>Takes longer than this: not meant to come off at all ("infinity", 999).</summary>
        private const float MaxTime = 60f;
        private static readonly Dictionary<ItemPrefab, Way> ways = new Dictionary<ItemPrefab, Way>();

        public static void Reset()
        {
            ways.Clear();
            Cutters.Reset();
        }

        /// <summary>The same for every item of a kind: read once.</summary>
        internal static Way WayOf(Item item)
        {
            if (item?.GetComponent<LevelResource>() is not LevelResource resource) { return Way.None; }
            if (ways.TryGetValue(item.Prefab, out var known)) { return known; }
            var way = Way.None;
            if (!resource.RequiredItems.Any())
            {
                if (item.GetComponent<Holdable>() is Holdable holdable && holdable.PickingTime <= MaxTime) { way = Way.Hand; }
            }
            else if (resource.DeattachDuration <= MaxTime && resource.RequiredItems.TryGetValue(RelatedItem.RelationType.Equipped, out var tools) &&
                tools.Any(t => t.Identifiers.Any(id => id == Cutters.Tag || ItemPrefab.Prefabs.Any(p => p.Identifier == id && p.Tags.Contains(Cutters.Tag)))))
            {
                way = Way.Tool;
            }
            return ways[item.Prefab] = way;
        }

        internal static bool ByHand(Item item) => WayOf(item) == Way.Hand;
    }
}
