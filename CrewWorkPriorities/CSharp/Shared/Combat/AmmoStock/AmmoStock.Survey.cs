using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What turret ammunition is aboard, and where.</summary>
    internal static partial class AmmoStock
    {
        internal static bool IsBox(Item item) => item.HasTag(AmmoBoxTag);

        /// <summary>A cargo move yields to an active stock job or a box already claimed for a loader.</summary>
        internal static bool CanReshelve(Item item) =>
            job?.Item != item && (job?.Objective is not AIObjectiveStockMove move || move.Item != item) &&
            (job?.Objective is not AIObjectiveMergeAmmo merge || (merge.Source != item && merge.Target != item)) && Free(item);
        private static bool Combinable(Item item) => item.GetComponent<Holdable>()?.CanBeCombined == true;
        /// <summary>In a turret loader: one of ours we track, or any other (a turret without periscope, a shuttle's).</summary>
        private static bool InLoader(Item item) => item.Container != null && (loaderItems.Contains(item.Container) || item.Container.HasTag(AmmoSourceTag));
        private static bool Cooling(Item item) => cooldown.ContainsKey(item);

        private static void Survey(List<Gunnery.Gun> guns, double now)
        {
            var missing = kinds.ToDictionary(k => k.Key, k => k.Missing);
            kinds.Clear();
            loaderItems.Clear();
            empties.Clear();
            foreach (var g in guns)
            {
                foreach (var loader in TurretAmmo.Loaders(g.Item))
                {
                    if (!loaderItems.Add(loader.Item)) { continue; }
                    var key = loader.Item.Prefab.Identifier;
                    var kind = kinds.FirstOrDefault(k => k.Key == key);
                    if (kind == null)
                    {
                        kind = new Kind { Key = key, Name = g.Item.Name, Containable = loader.ContainableItemIdentifiers };
                        // Only loaders for ammo boxes (not railgun shells, depth charges).
                        if (!takesBoxes.TryGetValue(key, out bool boxes))
                        {
                            var probe = kind;
                            takesBoxes[key] = boxes = ItemPrefab.Prefabs.Any(p => p.Tags.Contains(AmmoBoxTag) && probe.Takes(p));
                        }
                        if (!boxes) { continue; }
                        kind.Missing = missing.TryGetValue(key, out var m) ? m : null;
                        kinds.Add(kind);
                    }
                    kind.Loaders.Add(loader);
                    kind.Slots += loader.Capacity;
                }
            }
            foreach (var item in Item.ItemList)
            {
                // Cargo-mission ammo is delivered, not used: not counted, merged or loaded.
                if (item.Removed || HomeScope.NotOurs(item) || !IsBox(item)) { continue; }
                var root = item.GetRootInventoryOwner();
                // In a player's or a stranger's hands: not ours to count or move.
                if (root is Character holder && (!holder.IsBot || holder.IsDead || !holder.OnOurTeam())) { continue; }
                if (!WorldState.IsCrewSub(item.Submarine ?? root?.Submarine)) { continue; }
                bool loaded = InLoader(item);
                if (item.Condition <= 0f)
                {
                    if (!loaded) { empties.Add(item); }
                    continue;
                }
                foreach (var kind in kinds)
                {
                    if (!kind.Takes(item)) { continue; }
                    // In a loader of a turret we don't track: neither ours to count as loaded nor a spare to take.
                    if (loaded)
                    {
                        if (kind.Loaders.Any(l => l.Item == item.Container)) { kind.Loaded.Add(item); }
                    }
                    else { kind.Stored.Add(item); }
                }
            }
            foreach (var kind in kinds)
            {
                kind.LoadedShare = kind.Loaded.Sum(b => Math.Min(b.ConditionPercentage, 100f)) / 100f;
                kind.StoredShare = kind.Stored.Where(b => !PreciousRounds.Saved(kind.Loaders[0], b.Prefab)).Sum(b => Math.Min(b.ConditionPercentage, 100f)) / 100f;
                kind.Partial = kind.Stored.Count(b => !b.IsFullCondition);
            }
            foreach (var item in seen.Keys.Where(i => i.Removed).ToList()) { seen.Remove(item); }
            made.RemoveWhere(i => i.Removed || !Fabrication.InFabricator(i));
            waiting.RemoveWhere(i => i.Removed || !Fabrication.InFabricator(i));
        }

        /// <summary>
        /// A box the bots may take: not cooling down from a failed job, not in someone's hands, not locked away, not
        /// marked for deconstruction, not in a fabricator (unless <paramref name="fromFabricator"/>), not reserved by a board swap
        /// (2.22.2 review fix: the keeper's top-ups and merges took the box a swap's grant had reserved).
        /// </summary>
        private static bool Free(Item item, Character bot = null, bool fromFabricator = false)
        {
            if (item.Removed || Cooling(item) || (item.Container != null && Cooling(item.Container)) || Item.DeconstructItems.Contains(item)) { return false; }
            if (picked.ContainsValue(item) || BulkHaul.Claims(item)) { return false; } // 2.23.0: nor a haul's
            if (!fromFabricator && Fabrication.InFabricator(item)) { return false; }
            var root = item.GetRootInventoryOwner();
            if (root is Character holder && holder != bot) { return false; }
            return bot == null || !Armory.IsLocked(item, bot);
        }

        /// <summary>
        /// A spare for a loader: a free box, or (2.26.0) one we made or left in the machine for want of a place (one of the last round
        /// too), unless the keeper is fetching that one.
        /// </summary>
        internal static bool Fetchable(Item box, Character bot = null) =>
            Free(box, bot, fromFabricator: (made.Contains(box) || waiting.Contains(box)) && job?.Item != box);

        /// <summary>
        /// A box of this kind waits in a machine for a place (2.26.0): no more of them for now. The output has one slot, so the next batch
        /// would have the waiting box taken out, with nowhere to go.
        /// </summary>
        private static bool AwaitsPlace(Kind kind)
        {
            foreach (var box in waiting) { if (kind.Takes(box)) { return true; } }
            return false;
        }

        /// <summary>Lying around since at least <see cref="LooseGrace"/> s.</summary>
        private static bool Settled(Item item, double now)
        {
            if (!seen.TryGetValue(item, out double since))
            {
                seen[item] = now;
                return false;
            }
            return now - since >= LooseGrace;
        }
    }
}
