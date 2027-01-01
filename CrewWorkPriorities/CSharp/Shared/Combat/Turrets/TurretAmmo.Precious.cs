// 2.26.0: the test for a spare round, taken out of TurretAmmo.Spare so that PreciousRounds asks the same one.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Immutable;

namespace CrewWorkPriorities
{
    /// <summary>What counts as a spare round aboard.</summary>
    internal static partial class TurretAmmo
    {
        /// <summary>A fight is on, as of the last look at the guns (<see cref="Update"/>, every 2 s).</summary>
        internal static bool Fighting => combat;

        /// <summary>Two guns can share a loader. Even a player's second dry gun cannot start a second trip to it.</summary>
        private static bool RunningTo(Item loader)
        {
            foreach (var entry in turretJobs.Values)
            {
                if (entry.Job.State is Run run && run.Loader.Item == loader) { return true; }
            }
            return false;
        }

        /// <summary>The peace keeper and a runner must never both replace a box. The board can ask between two surveys.</summary>
        internal static bool HeldForRun(Item loader)
        {
            if (loader == null || !loaders.Contains(loader)) { return false; }
            if (RunningTo(loader)) { return true; }
            if (!Dispatching) { return false; }
            if (pending != null && states.TryGetValue(pending.Item, out var state) && state.Loader?.Item == loader) { return true; }
            // The keeper polls more often than the gunner. Keep the post's claim over a brief lapse in contact.
            // The alert holds this hand-off only. A fresh contact is still required to spend a better round.
            // At battle stations a depleted loader can become visible to stock before the next gunnery survey.
            // Protect a spent rack for the posted runner even when no threat has yet been sighted.
            bool alerted = Gunnery.BossActive || IncidentBook.Open(IncidentKind.EnemyVessel);
            if (!alerted && !Mine.preparing) { return false; }
            foreach (var gun in Gunnery.Guns)
            {
                if (!gun.Item.linkedTo.Contains(loader) || !Gunnery.SupplyPost(gun) ||
                    !states.TryGetValue(gun.Item, out var s) || GameClock.Now < s.NoRunnerUntil) { continue; }
                if (alerted) { return true; }
                if (gun.Item.Condition <= 0f || loader.GetComponent<ItemContainer>() is not ItemContainer rack) { continue; }
                bool spent = true;
                foreach (var box in rack.Inventory.AllItems)
                {
                    if (box.ConditionPercentage >= Gunnery.Settings.LowAmmo) { spent = false; break; }
                }
                if (spent) { return true; }
            }
            return false;
        }

        /// <summary>Only the actual inventory insertion attributes the refill to the runner. A satisfied objective may be somebody else's work.</summary>
        internal static void LoadedBy(ItemContainer loader, Item round, Character by)
        {
            if (by == null || loader?.Item == null || !loaders.Contains(loader.Item) || round.ParentInventory != loader.Inventory) { return; }
            foreach (var entry in turretJobs.Values)
            {
                if (entry.Job.State is Run run && run.Bot == by && run.Loader == loader &&
                    run.Objective.TargetSlot is int slot && loader.Inventory.GetItemAt(slot) == round) { run.Delivered = true; }
            }
        }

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
