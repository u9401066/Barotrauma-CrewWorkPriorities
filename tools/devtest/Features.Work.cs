// What the test harness reads and sets in Work's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class Fabrication
    {
        /// <summary>
        /// Another planner's batch or salvage run has this item on its list (2.20.7: the empties' recycling reserves its
        /// materials the same way): a bot's live <see cref="AIObjectiveFabricate"/> with it among its ingredients, or an
        /// <see cref="AIObjectiveSalvage"/> taking it to the deconstructor.
        /// </summary>
        internal static bool Claimed(Item item) => item != null && ClaimedItems().Contains(item);

        /// <summary>Claim the exact ingredient between two pickup ticks. Never run the child or register the batch.</summary>
        internal static bool YieldsToDelivery(Character bot, Item item, WorkKey key)
        {
            if (!(bot?.AIController is HumanAIController ai) || item == null || item.GetRootInventoryOwner() is Character ||
                SupplySource.Claimed(item, out _) || !Usable(item, bot)) { return false; }
            var fab = Fabricators().FirstOrDefault(f => f.fabricatedItem == null && f.InputContainer.Inventory != item.ParentInventory &&
                f.fabricationRecipes.Count > 0);
            if (fab == null) { return false; }
            var before = item.ParentInventory;
            var job = new AIObjectiveFabricate(bot, ai.ObjectiveManager, fab, fab.fabricationRecipes.Values.First(), new List<Item> { item });
            job.TryComplete(0.1f);
            if (!(job.CurrentSubObjective is AIObjectiveGetItem) || !SupplySource.Claim(item, key)) { return false; }
            try
            {
                if (job.CheckObjectiveState() || job.CurrentSubObjective != null) { return false; }
                job.TryComplete(0.1f);
                return job.Abandon && !job.Started && !job.SubObjectives.Any() && item.ParentInventory == before &&
                    SupplySource.Claimed(item, out var owner) && owner.Equals(key);
            }
            finally { SupplySource.Unclaim(item, key); }
        }
    }
}
