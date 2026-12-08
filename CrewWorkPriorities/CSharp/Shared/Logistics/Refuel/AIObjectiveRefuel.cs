using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One refuel of a machine at home (<see cref="Refuel"/>): fetch the chosen spare, walk to the machine (fetching a mask
    /// first if its room has no air, as vanilla's go-to does), swap it for what is in the fuel slot in one frame (the old
    /// one back in if the new one doesn't go in), then take the old one to a tank shelf of its own place to be refilled,
    /// or put it away. Everything is checked again right before the swap. The swap runs at the job's urgency, which the
    /// upkeep raises while people's air is at stake; taking the old one away is a chore.
    /// </summary>
    internal sealed class AIObjectiveRefuel : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp refuel".ToIdentifier();
        public override bool AllowInAnySub => true;
        public override bool KeepDivingGearOn => true;

        /// <summary>
        /// A life-critical swap on a way whose only trouble is the air (the dispenser ran dry): vanilla's go-to gives up at
        /// once on a room unsafe for a bot without a mask, before it gets to fetching one (AIObjectiveGoTo.Act checks the
        /// unsafe rooms first), so the swap that would bring the air back never started. It turns off every one of those
        /// checks along the whole path, so only while <see cref="Critical"/> and only when each room the bot holds unsafe
        /// is safe but for the air (<see cref="OnlyAirMissing"/>: fire, water, pressure and enemies still stop it). A
        /// routine swap keeps vanilla's caution.
        /// </summary>
        public override bool IgnoreUnsafeHulls => Critical && !Swapped && OnlyAirMissing();

        /// <summary>Vanilla counts a room unsafe at this hull safety or below (HumanAIController.RefreshHullSafety).</summary>
        private const float UnsafeSafety = 40f;
        private double airCheckedAt = double.NegativeInfinity;
        private bool airOnly;

        public readonly Item Machine;
        public readonly Item Spare;
        /// <summary>
        /// The swap's priority now (the upkeep raises it to life-critical and back, and records it with Managed, which the
        /// priority rules rank it by; this one counts while CWP is switched off).
        /// </summary>
        public float Urgency;
        /// <summary>Set by the upkeep: the swap keeps people breathing.</summary>
        public bool Critical;
        /// <summary>The new one is in (the old one may still be on its way to a shelf).</summary>
        public bool Swapped { get; private set; }
        public bool Done { get; private set; }
        public string Result { get; private set; }
        public string Failure { get; private set; }

        private readonly ItemContainer slot;
        private readonly Func<Item, bool> belongs;
        private readonly float stowPriority;
        private Item old;
        private Item shelf;
        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;
        private int shelfTries;

        public AIObjectiveRefuel(Character character, AIObjectiveManager manager, Item machine, ItemContainer slot, Item spare, Func<Item, bool> belongs,
            float urgency, float stowPriority)
            : base(character, manager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Machine = machine;
            this.slot = slot;
            Spare = spare;
            this.belongs = belongs;
            Urgency = urgency;
            this.stowPriority = stowPriority;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            Priority = Done || Failure != null ? 0f : Swapped ? stowPriority : Urgency;
            return Priority;
        }

        public override bool CheckObjectiveState() => IsCompleted;

        private void Fail(string reason)
        {
            Failure = reason;
            Abandon = true;
        }

        private void Finish()
        {
            Done = true;
            IsCompleted = true;
        }

        public override void Act(float deltaTime)
        {
            if (Done || Failure != null) { return; }
            if (Swapped)
            {
                Stow();
                return;
            }
            if (Machine.Removed || slot.Inventory == null) { Fail("機器不見了"); return; }
            if (Spare.Removed) { Fail("要換的不見了"); return; }
            if (slot.Inventory.Contains(Spare)) { Fail("已經有人換過了"); return; }
            if (!Spare.IsOwnedBy(character))
            {
                if (Spare.GetRootInventoryOwner() is Character) { Fail("要換的被別人拿走了"); return; }
                TryAddSubObjective(ref getItem,
                    () => new AIObjectiveGetItem(character, Spare, objectiveManager, equip: false)
                    {
                        MustBeSpecificItem = true,
                        AllowStealing = false,
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => Fail($"拿不到 {Spare.Name}"));
                return;
            }
            if (!character.CanInteractWith(Machine, checkLinked: false))
            {
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(Machine, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 50f) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Fail($"走不到 {Machine.Name}"));
                return;
            }
            RemoveSubObjective(ref goTo);
            Swap();
        }

        /// <summary>
        /// Like a player dragging the new one onto the old one: they trade places, so no free slot is needed. Otherwise the
        /// old one into a pocket (or onto the floor) first, the new one in, and the old one back if that failed.
        /// </summary>
        private void Swap()
        {
            var inventory = slot.Inventory;
            float before = 0f;
            old = null;
            foreach (var item in inventory.AllItems)
            {
                float score = belongs(item) ? item.ConditionPercentage : -1f;
                if (old == null || score < before)
                {
                    old = item;
                    before = score;
                }
            }
            // A free slot next to what is in it: the new one goes in beside it (a machine with room for more).
            if (old != null && inventory.CanBePut(Spare)) { old = null; }
            if (old != null)
            {
                int index = inventory.FindIndex(old);
                if (index >= 0) { inventory.TryPutItem(Spare, index, allowSwapping: true, allowCombine: false, character); }
                if (!inventory.Contains(Spare))
                {
                    if (inventory.Contains(old) && !character.Inventory.TryPutItem(old, character, CharacterInventory.AnySlot)) { old.Drop(character); }
                    if (inventory.Contains(old)) { Fail($"{old.Name} 拿不出來"); return; }
                    if (!inventory.TryPutItem(Spare, character))
                    {
                        inventory.TryPutItem(old, character);
                        Fail($"{Spare.Name} 放不進去");
                        return;
                    }
                }
            }
            else if (!inventory.TryPutItem(Spare, character))
            {
                Fail($"{Spare.Name} 放不進去");
                return;
            }
            Swapped = true;
            Result = $"換上 {Spare.Name}（{Spare.ConditionPercentage:0}%）" + (old != null ? $"，拿出 {old.Name}（{(before < 0f ? "不該放這裡" : $"{old.ConditionPercentage:0}%")}）" : "，原本是空的");
            DebugConsole.NewMessage($"{Refuel.Tag(Machine.Submarine)} {character.Name}：{Machine.Name} {Result}", Color.LightGreen);
        }

        /// <summary>
        /// The old one onto the nearest tank shelf with room that its place may use (the ownership boundary: a station tank
        /// never goes onto the sub's shelf), put there directly when in reach. Nothing to refill it, or no room: put away
        /// the vanilla way, or kept for the carry-back to take home.
        /// </summary>
        private void Stow()
        {
            if (old == null || old.Removed || old.GetRootInventoryOwner() != character) { Finish(); return; }
            if (!Storage.IsRefillable(old, out bool battery) || battery)
            {
                if (character.AIController is HumanAIController ai) { ai.StoreItem(old); }
                Finish();
                return;
            }
            if (shelf == null || shelf.Removed)
            {
                shelf = Storage.NearestRefiller(old, false, character, character.WorldPosition);
                if (shelf == null) { Finish(); return; }
            }
            var container = shelf.GetComponent<ItemContainer>();
            if (container?.Inventory == null || !container.Inventory.CanBePut(old))
            {
                shelf = null;
                if (++shelfTries > 2) { Finish(); }
                return;
            }
            if (!character.CanInteractWith(shelf))
            {
                if (goTo != null && goTo.Target != shelf) { RemoveSubObjective(ref goTo); }
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(shelf, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref goTo);
                        Finish();
                    });
                return;
            }
            RemoveSubObjective(ref goTo);
            if (container.Inventory.TryPutItem(old, character))
            {
                DebugConsole.NewMessage($"{Refuel.Tag(Machine.Submarine)} {character.Name}：換下的 {old.Name}（{old.ConditionPercentage:0}%）放上 {shelf.Name} 充氣", Color.LightGreen);
            }
            Finish();
        }

        /// <summary>
        /// Every room the bot holds unsafe would be safe with air (vanilla's own safety, worked out with the oxygen left
        /// out and without touching the bot's cached values); asked every frame by the go-to, worked out once a second.
        /// </summary>
        private bool OnlyAirMissing()
        {
            double now = Timing.TotalTime;
            if (now >= airCheckedAt && now - airCheckedAt < 1.0) { return airOnly; }
            airCheckedAt = now;
            airOnly = character.AIController is HumanAIController ai && ai.UnsafeHulls.All(h => h == null || h.Removed ||
                HumanAIController.CalculateHullSafety(h, null, character, ignoreWater: false, ignoreOxygen: true) > UnsafeSafety);
            return airOnly;
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            goTo = null;
        }
    }
}
