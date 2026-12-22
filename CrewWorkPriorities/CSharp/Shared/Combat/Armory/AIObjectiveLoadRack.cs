// 2.25.0 (W1): the rounds of a heavy weapon lying in a cabinet are put into it there (Armory.Racks.cs grants it).
using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Fetches one stack of ammunition, walks to the cabinet the weapon lies in and loads it; what is left over stays on the bot for tidying.</summary>
    internal sealed class AIObjectiveLoadRack : AIObjective
    {
        /// <summary>Walks to the cabinet tried before giving up.</summary>
        private const int MaxApproaches = 3;

        public override Identifier Identifier { get; set; } = "cwp load rack".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;

        private readonly Item weapon, rounds;
        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;
        private int approaches;
        /// <summary>Why it gave up (null: it didn't).</summary>
        public string Failure { get; private set; }

        public AIObjectiveLoadRack(Character character, AIObjectiveManager objectiveManager, Item weapon, Item rounds) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.weapon = weapon;
            this.rounds = rounds;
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
            if (weapon.Removed || rounds.Removed || weapon.OwnInventory == null) { Fail("槍或彈藥不見了"); return; }
            if (weapon.GetRootInventoryOwner() is Character) { Fail($"{weapon.Name} 被拿走了"); return; }
            if (!rounds.IsOwnedBy(character))
            {
                if (rounds.GetRootInventoryOwner() is Character || Armory.InsideWeapon(rounds)) { Fail($"{rounds.Name} 被拿走了"); return; }
                TryAddSubObjective(ref getItem,
                    () => new AIObjectiveGetItem(character, rounds, objectiveManager, equip: false) { MustBeSpecificItem = true, TakeWholeStack = true, AllowStealing = false, SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => Fail($"拿不到 {rounds.Name}"));
                return;
            }
            var place = weapon.RootContainer ?? weapon;
            if (!character.CanInteractWith(place, checkLinked: false))
            {
                TryAddSubObjective(ref goTo,
                    () =>
                    {
                        approaches++;
                        return new AIObjectiveGoTo(place, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f) { SpeakIfFails = false };
                    },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Fail($"走不到 {place.Name}"));
                if (approaches > MaxApproaches) { Fail($"搆不到 {place.Name}"); }
                return;
            }
            RemoveSubObjective(ref goTo);
            int loaded = 0;
            // A magazine, or as many shells as the gun holds.
            foreach (var round in character.Inventory.FindAllItems(i => i.Prefab == rounds.Prefab && i.Condition > 0f && !Armory.InsideWeapon(i), recursive: true).ToList())
            {
                if (!weapon.OwnInventory.CanBePut(round) || !weapon.OwnInventory.TryPutItem(round, character)) { break; }
                loaded++;
            }
            if (loaded == 0) { Fail($"{rounds.Name} 裝不進 {weapon.Name}"); }
            else { IsCompleted = true; }
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            goTo = null;
        }
    }
}
