// 2.22.7 (12-18, S7-3, <StockFixes shelfswap>): the one-trip swap on a full shelf. Built like AIObjectiveSwap (no vanilla
// MoveItem for the swap itself: its container objective drops what it takes out inside our sub, AIController.UnequipContainedItems,
// Ref R95); the topped-up one then goes to its cabinet through AIObjectiveStockMove with KeepOnFail (never dropped).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A spent tank or cell for a shelf of its place that is full of topped-up ones: fetch the spent one (in hand already, or
    /// from the floor), walk to the shelf, trade it for a topped-up one in one frame (<see cref="AIObjectiveSwap.Exchange"/>:
    /// the spent one into that slot, the topped-up one into the pocket), then carry the topped-up one to its cabinet. A shelf
    /// that has a free slot by then just takes the spent one. Failing to place the topped-up one keeps it in the pocket
    /// (tidying puts it away later), said once.
    /// </summary>
    internal sealed class AIObjectiveShelfSwap : AIObjective
    {
        /// <summary>The objective's identifier (CWP's own type, never a profile task).</summary>
        public override Identifier Identifier { get; set; } = "cwp shelf swap".ToIdentifier();
        /// <summary>Only on the shelf's own sub.</summary>
        public override bool AllowInAnySub => false;

        /// <summary>The spent tank or cell.</summary>
        public readonly Item Spent;
        /// <summary>The full shelf.</summary>
        public readonly ItemContainer Shelf;
        /// <summary>The topped-up one's cabinet.</summary>
        public readonly ItemContainer Then;
        /// <summary>The topped-up one taken off the shelf (the planned one, or another topped-up one there at the swap).</summary>
        public Item Full { get; private set; }
        /// <summary>The spent one is on the shelf.</summary>
        public bool Swapped { get; private set; }
        /// <summary>Why it stopped (Traditional Chinese), null while it goes on or when it worked.</summary>
        public string Failure { get; private set; }

        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;
        private AIObjectiveStockMove carry;

        /// <summary>The swap of <paramref name="spent"/> on <paramref name="shelf"/> for <paramref name="full"/>, which then goes into <paramref name="then"/>.</summary>
        public AIObjectiveShelfSwap(Character character, AIObjectiveManager objectiveManager, Item spent, ItemContainer shelf, Item full, ItemContainer then)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Spent = spent;
            Shelf = shelf;
            Full = full;
            Then = then;
        }

        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            return Priority;
        }

        public override bool CheckObjectiveState() => IsCompleted;

        private void Fail(string why)
        {
            Failure = why;
            Abandon = true;
        }

        public override void Act(float deltaTime)
        {
            if (!Swapped) { ActSwap(); }
            else { ActCarry(); }
        }

        /// <summary>Fetch the spent one, walk to the shelf, trade it for a topped-up one.</summary>
        private void ActSwap()
        {
            if (Spent == null || Spent.Removed) { Fail("東西不見了"); return; }
            if (Shelf?.Inventory == null || Shelf.Item.Removed) { Fail("架子不見了"); return; }
            if (Spent.Container == Shelf.Item)
            {
                Swapped = true;
                IsCompleted = Full == null || Full.GetRootInventoryOwner() != character;
                return;
            }
            if (!Spent.IsOwnedBy(character))
            {
                if (Spent.GetRootInventoryOwner() is Character other && other != character) { Fail($"{Spent.Name} 被別人拿走了"); return; }
                TryAddSubObjective(ref getItem,
                    () => new AIObjectiveGetItem(character, Spent, objectiveManager, equip: false) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => Fail($"拿不到 {Spent.Name}"));
                return;
            }
            if (!character.CanInteractWith(Shelf.Item))
            {
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(Shelf.Item, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Fail($"走不到 {Shelf.Item.Name}"));
                return;
            }
            RemoveSubObjective(ref goTo);
            if (Shelf.Inventory.CanBePut(Spent))
            {
                // A slot came free on the way: no swap needed.
                if (!Shelf.Inventory.TryPutItem(Spent, character)) { Fail($"放不上 {Shelf.Item.Name}"); return; }
                Full = null;
                Swapped = true;
                IsCompleted = true;
                return;
            }
            if (Full == null || Full.Removed || Full.Container != Shelf.Item || Full.ConditionPercentage < 99f)
            {
                Full = null;
                foreach (var i in Shelf.Inventory.AllItems)
                {
                    if (i.Prefab == Spent.Prefab && i.ConditionPercentage >= 99f) { Full = i; break; }
                }
                if (Full == null) { Fail($"{Shelf.Item.Name} 上沒有充好的可以換"); return; }
            }
            if (AIObjectiveSwap.Exchange(character, Shelf.Inventory, Spent, Full, mayDrop: false) is string failed) { Fail(failed); return; }
            Swapped = true;
            Log.Key(LogArea.Logistics, $"[CWP 回收] {character.Name}：{Spent.Name}（{Spent.ConditionPercentage:0}%）換上 {Shelf.Item.Name}，充好的 {Full.Name} 拿去 {Then?.Item.Name}（架子滿了，一趟換位）", Color.LightGreen);
        }

        /// <summary>The topped-up one to its cabinet; not placed: kept in the pocket (never dropped).</summary>
        private void ActCarry()
        {
            if (Full == null || Full.Removed || Then?.Inventory == null || Then.Item.Removed || Full.Container == Then.Item || Full.GetRootInventoryOwner() != character)
            {
                IsCompleted = true;
                return;
            }
            TryAddSubObjective(ref carry,
                () => new AIObjectiveStockMove(character, objectiveManager, Full, Then) { KeepOnFail = true },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref carry);
                    IsCompleted = true;
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref carry);
                    IsCompleted = true;
                    Log.Key(LogArea.Logistics, $"[CWP 回收] {character.Name}：充好的 {Full.Name} 放不進 {Then.Item.Name}，先帶在身上（之後收）", Color.LightBlue);
                });
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            goTo = null;
            carry = null;
        }
    }
}
