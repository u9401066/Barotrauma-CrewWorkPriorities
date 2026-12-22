// 2.22.10.2 K1 (SPEC-2.22.10.2 K1, the scope proposal's WP-A): whether and how many, and why not. Replaces RescueGate.Reachable's
// and ReachableCount's own walks (MayTake), ReachableOrAcross(Count)'s over the dock, RescueGate.ItemGate (the reason per copy)
// and BuddyAid.FetchFilter's ownership walk. Has is asked under the hot path (RescueGate.AllowsCached → Verdict → Usable): one
// walk over the prefab's index, stopping at the first copy that passes, no LINQ and no allocation beyond the index.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.10.2 K1: has one, how many, every copy with its reason, and the filter for vanilla's own search.</summary>
    internal static partial class SupplySource
    {
        /// <summary>
        /// One is carried by the user (or the taker), or one passes: on the side of the dock where it is used, and over the dock
        /// only when the ask fetches by name with crossing allowed (<see cref="Frame.CountCross"/>). Next to a source of harm only as
        /// a last resort: for "is there one" that is the same as "only when no safe one" (a safe one answers first).
        /// </summary>
        private static bool HasOne(Identifier id, in SupplyAsk ask)
        {
            var f = Resolve(ask);
            if (f.User == null && f.Taker == null) { return false; }
            if (CarriedCount(f.User, id, 1) > 0 || (f.Taker != f.User && CarriedCount(f.Taker, id, 1) > 0)) { return true; }
            var copies = Copies(id);
            for (int i = 0; i < copies.Count; i++)
            {
                var item = copies[i];
                if (item.GetRootInventoryOwner() is Character) { continue; }
                if (SupplyRules.Judge(Facts(item, f, f.CountCross, false, false, f.LastResort, false, false, out _, out _)) == SupplyMiss.None) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The user's own (when <paramref name="carried"/>) plus the copies that pass: on the side the consumer's own only while it
        /// has one usable there (2.22.10.1's ReachableCount); over the dock (counted by name) the consumer's own only while it has
        /// one at home, carried included (ReachableOrAcrossCount). By harm only as a last resort and only with no safe copy.
        /// </summary>
        private static int CountOf(Identifier id, in SupplyAsk ask, bool carried)
        {
            var f = Resolve(ask);
            if (f.User == null && f.Taker == null) { return 0; }
            int n = carried ? CarriedCount(f.User, id) : 0;
            var copies = Copies(id);
            bool ownSide = false, ownHome = n > 0, safe = false;
            for (int i = 0; i < copies.Count; i++)
            {
                var item = copies[i];
                if (item.GetRootInventoryOwner() is Character) { continue; }
                if (SupplyRules.Judge(Facts(item, f, f.CountCross, false, false, false, false, false, out bool across, out bool own)) != SupplyMiss.None) { continue; }
                safe = true;
                if (own && !across) { ownSide = true; }
                if (own) { ownHome = true; }
            }
            bool hazardOk = f.LastResort && !safe;
            for (int i = 0; i < copies.Count; i++)
            {
                var item = copies[i];
                if (item.GetRootInventoryOwner() is Character) { continue; }
                if (SupplyRules.Judge(Facts(item, f, f.CountCross, ownSide, ownHome, hazardOk, false, false, out _, out _)) == SupplyMiss.None) { n++; }
            }
            return n;
        }

        /// <summary>
        /// Every copy at home or on one of ours (a pocket on a sub that is not ours counts only when one of ours carries it) with
        /// its first gate, nearest first: the user's and the taker's own pockets pass; harm is no gate for a life-critical ask;
        /// another errand's claim is one.
        /// </summary>
        private static int ExplainAll(Identifier id, in SupplyAsk ask, List<(Item Item, SupplyMiss Why)> into)
        {
            into?.Clear();
            if (into == null) { return 0; }
            var f = Resolve(ask);
            var copies = Copies(id);
            for (int i = 0; i < copies.Count; i++)
            {
                var item = copies[i];
                var root = item.GetRootInventoryOwner();
                if (HomeScope.PlaceOf(item.Submarine ?? root?.Submarine) == HomePlace.Away && !(root is Character c && Patients.IsCrew(c))) { continue; }
                var why = root != null && (root == f.User || root == f.Taker) ? SupplyMiss.None
                    : SupplyRules.Judge(Facts(item, f, f.CountCross, false, false, f.LastResort, true, false, out _, out _));
                into.Add((item, why));
            }
            var anchor = f.Anchor;
            into.Sort((a, b) => Vector2.DistanceSquared(a.Item.WorldPosition, anchor).CompareTo(Vector2.DistanceSquared(b.Item.WorldPosition, anchor)));
            return into.Count;
        }

        /// <summary>
        /// 2.22.10.2 recheck 3 (r3a-3): the gate a copy of <see cref="Explain"/> stops at for <paramref name="ask"/> with another
        /// errand's claim left out (the same facts otherwise): a claimed copy the ask could never take once the claim lapses
        /// (the other side, the station's, a reserve) answers that, not Claimed.
        /// </summary>
        internal static SupplyMiss JudgeUnclaimed(Item item, in SupplyAsk ask)
        {
            if (item == null || item.Removed) { return SupplyMiss.Broken; }
            var f = Resolve(ask);
            return SupplyRules.Judge(Facts(item, f, f.CountCross, false, false, f.LastResort, false, false, out _, out _));
        }

        /// <summary>
        /// A filter for vanilla's own search (an AIObjectiveGetItem's ItemFilter, buddy aid's gear): <paramref name="what"/> and in
        /// nobody's pocket and passing for <paramref name="ask"/>; the consumer's own only while it has one usable on that side;
        /// next to a source of harm only while no safe copy passes at all (a last resort: buddy aid brings air to someone who
        /// can't breathe, and 2.22.10.1's gear search had no harm test). Both looked up once, here: the filter runs for every
        /// item the search looks at.
        /// </summary>
        internal static Func<Item, bool> Filter(Func<Item, bool> what, SupplyAsk ask)
        {
            if (what == null) { return _ => false; }
            var f = Resolve(ask);
            bool own = false, safe = false;
            var world = ItemScan.World;
            for (int i = 0; i < world.Count && !own; i++)
            {
                var item = world[i];
                if (item.Removed || !what(item) || item.GetRootInventoryOwner() is Character) { continue; }
                if (SupplyRules.Judge(Facts(item, f, false, false, false, false, false, false, out bool across, out bool mine)) != SupplyMiss.None) { continue; }
                safe = true;
                own = mine && !across;
            }
            bool hazardOk = f.LastResort || !safe;
            return i => !i.Removed && what(i) && i.GetRootInventoryOwner() is not Character &&
                SupplyRules.Judge(Facts(i, f, false, own, own, hazardOk, false, false, out _, out _)) == SupplyMiss.None;
        }
    }
}
