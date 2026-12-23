// 2.26.0: the test for a spare round, taken out of TurretAmmo.Spare so that PreciousRounds asks the same one.
using Barotrauma;
using System.Collections.Immutable;

namespace CrewWorkPriorities
{
    /// <summary>What counts as a spare round aboard.</summary>
    internal static partial class TurretAmmo
    {
        /// <summary>A fight is on, as of the last look at the guns (<see cref="Update"/>, every 2 s).</summary>
        internal static bool Fighting => combat;

        /// <summary>
        /// Ammunition a loader that takes <paramref name="ids"/> could get: something left in it, ours, aboard our subs, not in a turret's
        /// loader already nor in a player's or a stranger's hands.
        /// </summary>
        internal static bool IsSpare(Item it, ImmutableHashSet<Identifier> ids)
        {
            if (it.Removed || it.Condition <= 0f || HomeScope.NotOurs(it) || !it.HasIdentifierOrTags(ids)) { return false; }
            if (it.Container is Item parent && (loaders.Contains(parent) || parent.HasTag(AmmoSource) || parent.HasTag(DepthChargeSource))) { return false; }
            var root = it.GetRootInventoryOwner();
            if (root is Character holder && (!holder.IsBot || holder.IsDead || !Sides.IsCrew(holder))) { return false; }
            return WorldState.IsCrewSub(it.Submarine ?? root?.Submarine);
        }
    }
}
