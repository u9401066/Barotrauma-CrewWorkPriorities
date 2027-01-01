// 2.22.7 (K3, SPEC-2.22.7 §3.9 S2, D-7.24): the haul as the salvage executor. Built by Haul.ForSalvage (a board job's grant, not
// an order): exactly the items given (no same-kind expansion), items in containers and on wreck corpses taken too (vanilla's
// TakeItem takes from a container or a dead body's inventory, AIController.cs :318: TryPutItem out of the parent inventory;
// the reach test is Character.CanInteractWith, Character.cs :3185, which asks CanAccessInventory for a contained item; Ref R95), a fixed priority, no
// order speech or dismissal. A heavy suit is carried in both hands (its Holdable; TakeItem(wear: false)) by a bot that suited up
// first (the haul's SuitUp before it leaves); it is never worn. At home it goes into the given container when it still has
// room, else the zone's (Storage.ContainerFor); a heavy suit whose cabinet's room needs diving gear is put down in a dry room
// instead (the stow's MoveItem would run on a wet path: Ref R80, vanilla abandons it).
// The stow itself is vanilla's AIObjectiveCleanupItem (Ref R93).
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

        /// <summary>
        /// A salvage item no longer to fetch: gone, taken by someone else (a living or crew character), already aboard, or one a
        /// player had within the last 60 s (2.22.7 review salvage-5: it leaves the list for good, §3.9).
        /// </summary>
        private bool SalvageGone(Item item)
        {
            if (item.Removed) { return true; }
            var owner = item.GetRootInventoryOwner();
            if (owner == character) { return false; }
            if (owner is Character c && (!c.IsDead || Sides.IsCrew(c))) { return true; }
            return WorldState.IsCrewSub(item.Submarine) || SalvageSites.PlayerSince(item, GameClock.Now) < SalvagePlayerWindow;
        }

        /// <summary>A player had the item this recently: it is theirs to take (WreckSalvage's window, §3.9).</summary>
        private const double SalvagePlayerWindow = 60.0;

        /// <summary>
        /// 2.22.7 review (salvage-1): the salvager's air is too low to go on: aboard under Haul.SalvageAirLeave (it does not set
        /// out), outside under Haul.SalvageAirTurn (it heads home with what it carries; find safety then counts again).
        /// </summary>
        private bool SalvageAirLow(out float air)
        {
            air = 100f;
            if (!IsSalvage || !character.NeedsAir || DivingGear.WornDivingGear(character, out air) == null) { return false; }
            return air < (Aboard ? Haul.SalvageAirLeave : Haul.SalvageAirTurn);
        }

        /// <summary>
        /// Once per Act of a salvage haul: with the air too low, nothing more is fetched (the queue is dropped, said once); the
        /// carried items still go home (Deliver), or the haul ends. 2.22.8 (ROADMAP 2.22.8 "salvage", &lt;IncidentFixes
        /// salvagewrecks&gt;): aboard, the low tank is first swapped for a full one, once per haul (<see cref="SwapLowTank"/>).
        /// True: the swap is under way (the haul's Act waits for it).
        /// </summary>
        private bool SalvageAirCheck()
        {
            if (queue.Count == 0 || !SalvageAirLow(out float air)) { return false; }
            if (Aboard && SwapLowTank(air)) { return tankSwap != null; }
            queue.Clear();
            if (Aboard && carried.Count == 0 && stowed == 0) { SalvageAirOut = $"潛水裝氧氣只剩 {air:0}%"; }
            Haul.Log(character, $"拾回：氧氣只剩 {air:0}% → 不再拿，{(carried.Count > 0 ? $"帶著 {carried.Count} 件回船" : "回船")}", Microsoft.Xna.Framework.Color.Orange);
            return false;
        }

        /// <summary>2.22.8: the tank swap under way (vanilla's contain step into the worn suit's tank slot; null: none).</summary>
        private AIObjectiveContainItem tankSwap;
        /// <summary>2.22.8: the swap was tried in this haul (one try: a failure falls back to 2.22.7's stop for air).</summary>
        private bool tankTried;

        /// <summary>
        /// 2.22.8: aboard with the worn suit's tank under Haul.SalvageAirLeave: a carried spare of at least
        /// Haul.SalvageTankFull goes in at once (Escort.SwapTank); else vanilla's AIObjectiveContainItem fetches one (its
        /// GetItem looks for an oxygen source at that condition, RemoveExisting with a predicate takes out only the low tank;
        /// AIObjectiveContainItem.cs :94-131, :178-221 at v1.15.40.0; vanilla's own suit-up only swaps a tank under 10 %,
        /// AIObjectiveFindDivingGear.cs :137-163, so a half tank is never swapped by it; Ref R103). True: swapped now or under way; false:
        /// no swap (tried already, no suit slot), the caller stops for air as before.
        /// </summary>
        private bool SwapLowTank(float air)
        {
            if (tankSwap != null) { return true; }
            if (tankTried) { return false; }
            tankTried = true;
            var suit = DivingGear.WornDivingGear(character, out _);
            var slot = suit?.GetComponent<ItemContainer>();
            if (slot == null) { return false; }
            var spare = Loadout.CarriedFill(character, slot, null, Haul.SalvageTankFull);
            if (spare != null && Escort.SwapTank(character, character, spare) is string done)
            {
                Haul.Log(character, $"拾回：氧氣只剩 {air:0}% → 出發前換瓶：{done}");
                return true;
            }
            ClearJobs(null);
            float full = Haul.SalvageTankFull;
            int? index = slot.HasSubContainers ? slot.FindSuitableSubContainerIndex(Tags.OxygenSource) : null;
            Haul.Log(character, $"拾回：氧氣只剩 {air:0}% → 出發前去拿一個滿的氧氣瓶換上（{full:0}% 以上）");
            TryAddSubObjective(ref tankSwap,
                () => new AIObjectiveContainItem(character, Tags.OxygenSource, slot, objectiveManager)
                {
                    AllowToFindDivingGear = false,
                    IsFindDivingGearSubObjective = true,
                    ConditionLevel = full,
                    checkInventory = false,
                    GetItemFetchPriority = i => Loadout.CanFetchFill(character, i, slot, null, full) ? 1f : 0f,
                    RemoveExisting = true,
                    RemoveExistingPredicate = t => t.HasTag(Tags.OxygenSource) && t.ConditionPercentage < full,
                    TargetSlot = index,
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref tankSwap);
                    Haul.Log(character, $"拾回：換好氧氣瓶（{(DivingGear.WornDivingGear(character, out float level) != null ? level : 0f):0}%）→ 出發");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref tankSwap);
                    Haul.Log(character, "拾回：沒拿到滿的氧氣瓶 → 這次不出去", Microsoft.Xna.Framework.Color.Orange);
                });
            return true;
        }

        /// <summary>
        /// 2.22.8 (ROADMAP 2.22.8 "salvage": a carrier stopped by a hostile finishes the stow): the haul only brings home what
        /// the bot carries; nothing more is fetched (WreckSalvage.SiteAbort keeps its run instead of ending it).
        /// </summary>
        internal bool ReturnOnly { get; private set; }

        /// <summary>
        /// 2.22.8: turns the haul into its return leg (<paramref name="why"/> for the line). The number of items it carries
        /// home; 0: nothing on the bot, the haul is not turned (the run ends as in 2.22.7).
        /// </summary>
        internal int TurnHome(string why)
        {
            if (!IsSalvage || finished || Abandon) { return 0; }
            if (ReturnOnly) { return carried.Count; }
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                var item = queue[i];
                if (item.GetRootInventoryOwner() == character && !carried.Contains(item)) { carried.Add(item); }
            }
            if (carried.Count == 0) { return 0; }
            queue.Clear();
            ClearJobs(null);
            RemoveSubObjective(ref tankSwap);
            ReturnOnly = true;
            Haul.Log(character, $"拾回：{why} → 不再拿，帶著 {carried.Count} 件回船收好（只回程）", Microsoft.Xna.Framework.Color.Orange);
            return carried.Count;
        }

        /// <summary>
        /// 2.22.7 recheck 2 (r2a-2): set when the air check stopped the haul aboard before anything was brought (a suit taken
        /// with a half-empty tank): the haul does not complete (it would count as done), the site job's Abort ends the run
        /// instead (WreckSalvage.ActSite: revoked, not done; recheck 3, r3a-4: the failure memory then keeps this bot off the
        /// site a while, WreckSalvage.SiteEnded).
        /// </summary>
        internal string SalvageAirOut { get; private set; }

        /// <summary>A salvage item still to fetch: not gone, not on this bot.</summary>
        private bool SalvageFetchable(Item item) => !SalvageGone(item) && item.GetRootInventoryOwner() != character;

        /// <summary>The item is still to fetch (the order's loose-or-mineral rule; salvage: <see cref="SalvageFetchable"/>).</summary>
        private bool Wanted(Item item) => IsSalvage ? SalvageFetchable(item) : Fetchable(item);

        /// <summary>
        /// Where a salvaged item goes aboard: the job's home while it has room, else the zone's cabinet; null (a dry room) for a
        /// heavy suit whose cabinet's room needs diving gear (the stow's MoveItem would be abandoned on the wet path, Ref R80).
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
