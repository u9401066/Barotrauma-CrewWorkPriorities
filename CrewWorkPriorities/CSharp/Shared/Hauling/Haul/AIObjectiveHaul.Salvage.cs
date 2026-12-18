// 2.22.7 (K3, SPEC-2.22.7 §3.9 S2, D-7.24): the haul as the salvage executor. Built by Haul.ForSalvage (a board job's grant, not
// an order): exactly the items given (no same-kind expansion), items in containers and on wreck corpses taken too (vanilla's
// TakeItem takes from a container or a dead body's inventory, ds_all.cs 65763: TryPutItem out of the parent inventory; the
// reach test is Character.CanInteractWith, which asks CanAccessInventory for a contained item, ds 6514), a fixed priority, no
// order speech or dismissal. A heavy suit is carried in both hands (its Holdable; TakeItem(wear: false)) by a bot that suited up
// first (the haul's SuitUp before it leaves); it is never worn. At home it goes into the given container when it still has
// room, else the zone's (Storage.ContainerFor); a heavy suit whose cabinet's room needs diving gear is put down in a dry room
// instead (the stow's MoveItem would run on a wet path: R-7.2, vanilla abandons it).
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (§3.9): the salvage mode of the haul (an explicit list, not an order).</summary>
    internal sealed partial class AIObjectiveHaul
    {
        /// <summary>A salvage haul (Haul.ForSalvage), not the player's order.</summary>
        internal bool IsSalvage { get; private set; }
        /// <summary>The home the board job chose for the lead item (used for any item while it has room).</summary>
        private ItemContainer salvageHome;
        /// <summary>The salvage haul's priority (the trip's; PriorityRules ranks it by its trip record).</summary>
        private float salvagePriority;

        /// <summary>Starts the salvage mode with exactly <paramref name="items"/> (at most Haul.MaxQueue); false: nothing to haul.</summary>
        internal bool Salvage(IReadOnlyList<Item> items, ItemContainer home, float priority)
        {
            IsSalvage = true;
            salvageHome = home;
            salvagePriority = priority;
            for (int i = 0; i < items.Count && queue.Count < Haul.MaxQueue; i++)
            {
                var item = items[i];
                if (item != null && !item.Removed && !queue.Contains(item)) { queue.Add(item); }
            }
            if (queue.Count == 0) { return false; }
            Haul.Log(character, $"拾回：{queue.Count} 件（{queue[0].Name}{(queue.Count > 1 ? " 等" : "")}，{Where(queue[0])}）→ 搬回船上收好");
            return true;
        }

        /// <summary>A salvage item no longer to fetch: gone, taken by someone else (a living or crew character), or already aboard.</summary>
        private bool SalvageGone(Item item)
        {
            if (item.Removed) { return true; }
            var owner = item.GetRootInventoryOwner();
            if (owner == character) { return false; }
            if (owner is Character c && (!c.IsDead || Sides.IsCrew(c))) { return true; }
            return WorldState.IsCrewSub(item.Submarine);
        }

        /// <summary>A salvage item still to fetch: not gone, not on this bot.</summary>
        private bool SalvageFetchable(Item item) => !SalvageGone(item) && item.GetRootInventoryOwner() != character;

        /// <summary>The item is still to fetch (the order's loose-or-mineral rule; salvage: <see cref="SalvageFetchable"/>).</summary>
        private bool Wanted(Item item) => IsSalvage ? SalvageFetchable(item) : Fetchable(item);

        /// <summary>
        /// Where a salvaged item goes aboard: the job's home while it has room, else the zone's cabinet; null (a dry room) for a
        /// heavy suit whose cabinet's room needs diving gear (the stow's MoveItem would be abandoned on the wet path, R-7.2).
        /// </summary>
        private Item SalvageContainer(Item item)
        {
            Item container = salvageHome != null && !salvageHome.Item.Removed && WorldState.IsCrewSub(salvageHome.Item.Submarine) && salvageHome.Inventory.CanBePut(item)
                ? salvageHome.Item : Storage.ContainerFor(character, item);
            if (container == null || !item.HasTag(Tags.HeavyDivingGear)) { return container; }
            return character.AIController is HumanAIController ai && container.CurrentHull is Hull room && ai.NeedsDivingGear(room, out _) ? null : container;
        }

        /// <summary>The salvage haul is done: the log line only (no order to dismiss, no speech; the board job's lines speak).</summary>
        private void FinishSalvage(string why)
        {
            Haul.Log(character, $"拾回{(why == null ? "完成" : "結束")}：收好 {stowed} 件{(dropped > 0 ? $"、{dropped} 件沒櫃子放得下放在地上" : "")}" +
                $"{(failed.Count > 0 ? $"、{failed.Count} 件拿不到" : "")}{(why == null ? "" : $"｜{why}")}", why == null ? null : Microsoft.Xna.Framework.Color.Orange);
        }
    }
}
