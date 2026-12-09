using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Get a fresh tank/cell, go to the gear, swap, take the spent one to a shelf or dock. With no spent one (an empty cell
    /// slot, 2.20.0) the fresh one just goes in. No shelf of its place with room (2.20.7): the spent one is handed to the
    /// empties (<see cref="Empties.Stow"/>: the other place's shelf, recycling, the bin), never kept silently.
    /// </summary>
    internal sealed class AIObjectiveSwapCharge : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp swap charge".ToIdentifier();
        public override bool AllowInAnySub => false;

        /// <summary>Fetch attempts (being called away mid-fetch starts a new one).</summary>
        private const int MaxFetches = 4;

        private readonly Item gear;
        private readonly Item spent;
        private readonly bool battery;
        private readonly float priority;
        /// <summary>What counts as fresh (%): <see cref="Recharge.FreshCondition"/>, less for a scanner's empty slot with nothing charged (2.21.1).</summary>
        private readonly float min;
        private AIObjectiveGetItem fetch;
        private AIObjectiveGoTo goTo;
        private Item shelf;
        private bool finished;
        private int fetches, goToFailures, shelfTries;

        public bool Swapped { get; private set; }
        public string Failure { get; private set; }
        /// <summary>The spent tank or cell taken out (null: an empty slot was filled).</summary>
        public Item Spent => spent;
        /// <summary>The spent one was put on a shelf, or offered to the empties (said in the log either way).</summary>
        public bool Returned { get; private set; }

        public AIObjectiveSwapCharge(Character character, AIObjectiveManager objectiveManager, Item gear, Item spent, bool battery, float priority,
            float min = Recharge.FreshCondition)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.gear = gear;
            this.spent = spent;
            this.battery = battery;
            this.priority = priority;
            this.min = min;
        }

        public override float GetPriority()
        {
            Priority = finished ? 0f : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        private void Fail(string why)
        {
            Failure = why;
            finished = true;
            Abandon = true;
        }

        private void Done() => finished = true;

        /// <summary>
        /// Someone took the gear before the swap (2.21.1: a player or a medic picking up a spare scanner): no failure, like
        /// being called away (Recharge retries in a minute), so the gear isn't kept from its new carrier's own swap for 20 minutes.
        /// </summary>
        private void Leave(Character holder)
        {
            finished = true;
            Abandon = true;
            DebugConsole.NewMessage($"[CWP 充電] {character.Name}：{gear.Name} 被 {holder.Name} 拿走了 → 不換了（之後照拿的人的來）", Color.LightBlue);
        }

        private ItemContainer GearContainer => spent == null ? Recharge.CellContainer(gear) ?? gear.GetComponent<ItemContainer>() : gear.GetComponent<ItemContainer>();

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            if (Swapped)
            {
                ActReturn();
                return;
            }
            if (gear.Removed || GearContainer == null) { Fail("東西不見了"); return; }
            // Someone else swapped it, took the gear, or the spent one is gone already; an empty slot someone filled.
            if (spent == null ? HealthScanner.Battery(gear) != null : spent.Removed || spent.Container != gear) { Done(); return; }
            var owner = gear.GetRootInventoryOwner();
            if (owner is Character holder && holder != character) { Leave(holder); return; }

            var container = GearContainer;
            var fresh = character.Inventory.FindItem(i => i != spent && Recharge.IsFreshFor(i, container, battery, character, min), recursive: true);
            if (fresh == null)
            {
                if (fetch != null) { return; }
                // Called away mid-fetch (Reset clears the sub-objective) just starts another; only giving up fails.
                if (++fetches > MaxFetches) { Fail(battery ? "拿不到充飽的電池" : "拿不到滿的氧氣瓶"); return; }
                TryAddSubObjective(ref fetch,
                    () => new AIObjectiveGetItem(character, battery ? "mobilebattery".ToIdentifier() : Tags.OxygenSource, objectiveManager, equip: false, checkInventory: false)
                    {
                        ItemCount = 1,
                        AllowStealing = false,
                        SpeakIfFails = false,
                        AllowToFindDivingGear = false,
                        ItemFilter = i => Recharge.IsFreshFor(i, container, battery, character, min),
                        // From a shelf/dock first: that frees the spot the spent one goes to.
                        GetItemPriority = i => Storage.IsRefiller(i.Container, battery) ? 2f : 1f
                    },
                    onCompleted: () => RemoveSubObjective(ref fetch),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref fetch);
                        Fail(battery ? "拿不到充飽的電池" : "拿不到滿的氧氣瓶");
                    });
                return;
            }

            // Carried gear: swap on the spot. Stored gear: walk to its cabinet first.
            var target = owner == character ? null : gear.RootContainer ?? gear;
            if (target != null && !character.CanInteractWith(target))
            {
                GoTo(target, () => Fail("走不到那裡"));
                return;
            }
            RemoveSubObjective(ref goTo);
            Swap(fresh);
        }

        private void GoTo(Item target, Action failed)
        {
            if (goTo != null && goTo.Target != target) { RemoveSubObjective(ref goTo); }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f) { SpeakIfFails = false },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    if (++goToFailures >= 2) { failed(); }
                });
        }

        /// <summary>
        /// Like a player dragging the fresh one onto the spent one: they trade places (the spent one lands where the
        /// fresh one was, so no second free slot is needed). Otherwise the spent one out into a slot or a bag first.
        /// </summary>
        private void Swap(Item fresh)
        {
            var container = GearContainer;
            if (spent == null)
            {
                if (!container.Inventory.TryPutItem(fresh, character)) { Fail("新的放不進去"); return; }
                Swapped = true;
                DebugConsole.NewMessage($"[CWP 充電] {character.Name}：{gear.Name} 裝上 {fresh.Name}（{fresh.ConditionPercentage:0}%），原本是空的", Color.LightGreen);
                return;
            }
            int slot = container.Inventory.FindIndex(spent);
            float before = spent.ConditionPercentage;
            if (slot >= 0) { container.Inventory.TryPutItem(fresh, slot, allowSwapping: true, allowCombine: false, character); }
            if (fresh.Container != gear)
            {
                if (spent.Container == gear && !(character.TryPutItemInAnySlot(spent) || Pockets.TryPack(character, spent)))
                {
                    Fail("身上沒有空位放舊的");
                    return;
                }
                if (!container.Inventory.TryPutItem(fresh, character))
                {
                    if (spent.GetRootInventoryOwner() == character) { container.Inventory.TryPutItem(spent, character); }
                    Fail("新的放不進去");
                    return;
                }
            }
            Swapped = true;
            goToFailures = 0;
            DebugConsole.NewMessage($"[CWP 充電] {character.Name}：{gear.Name} 換上 {fresh.Name}（{fresh.ConditionPercentage:0}%），換下的剩 {before:0}%", Color.LightGreen);
        }

        /// <summary>
        /// The spent one onto the nearest working shelf/dock of its place with room, put there directly when in reach
        /// (vanilla's move drops it on the floor if the shelf filled up meanwhile). None, all full or out of reach: handed to
        /// the empties (2.20.7; before, the bot kept it silently and tidying tried again every ten minutes).
        /// </summary>
        private void ActReturn()
        {
            if (spent == null || spent.Removed || spent.GetRootInventoryOwner() != character) { Done(); return; }
            if (shelf == null || shelf.Removed)
            {
                shelf = Storage.NearestRefiller(spent, battery, character, character.WorldPosition);
                if (shelf == null) { HandOver("沒有空的架子"); return; }
            }
            var container = shelf.GetComponent<ItemContainer>();
            if (container?.Inventory == null || !container.Inventory.CanBePut(spent))
            {
                shelf = null;
                if (++shelfTries > 2) { HandOver("架子都滿了"); }
                return;
            }
            if (!character.CanInteractWith(shelf))
            {
                GoTo(shelf, () => HandOver($"走不到 {shelf?.Name}"));
                return;
            }
            RemoveSubObjective(ref goTo);
            if (container.Inventory.TryPutItem(spent, character))
            {
                Returned = true;
                DebugConsole.NewMessage($"[CWP 充電] {character.Name}：換下的 {spent.Name} 放上 {shelf.Name} {(battery ? "充電" : "充氣")}", Color.LightGreen);
                Done();
                return;
            }
            HandOver($"放不上 {shelf.Name}");
        }

        /// <summary>No shelf of its own place took the spent one: the empties take it over (another place's shelf, recycling, the bin).</summary>
        private void HandOver(string why)
        {
            RemoveSubObjective(ref goTo);
            bool taken = Empties.Stow(character, spent);
            Returned = true;
            DebugConsole.NewMessage(taken
                ? $"[CWP 充電] 換下的 {spent.Name}（{spent.ConditionPercentage:0}%）沒地方充（{why}）→ 交給回收（{character.Name}）"
                : $"[CWP 充電] 換下的 {spent.Name}（{spent.ConditionPercentage:0}%）沒地方充（{why}）→ {character.Name} 先帶在身上（之後收）", Color.LightBlue);
            Done();
        }

        public override void Reset()
        {
            base.Reset();
            fetch = null;
            goTo = null;
        }
    }
}
