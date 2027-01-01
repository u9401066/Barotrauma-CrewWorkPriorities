// 2.25.0 (W1): the rounds of a heavy weapon lying in a cabinet are put into it there (Armory.Racks.cs grants it).
using Barotrauma;
using System;
using System.Collections.Generic;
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
        /// <summary>Only feed this rack from the stack assigned by the board. Leave personal spares alone.</summary>
        private readonly HashSet<Item> source = new HashSet<Item>();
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
            source.Add(rounds);
            var inventory = rounds.ParentInventory;
            int slot = inventory?.FindIndex(rounds) ?? -1;
            if (slot >= 0) { source.UnionWith(inventory.GetItemsAt(slot)); }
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
            if (!Armory.IsLoose(weapon) || Armory.Promised(weapon) || Sidearm.Reserved(weapon) || Armory.IsLocked(weapon, character)) { Fail($"{weapon.Name} 被拿走了"); return; }
            var info = Weapons.Get(weapon);
            if (!Weapons.IsUsableAmmoFor(rounds, info) || Armory.InsideWeapon(rounds)) { Fail($"{rounds.Name} 裝不進 {weapon.Name}"); return; }
            if (!rounds.IsOwnedBy(character))
            {
                if (rounds.GetRootInventoryOwner() is Character || !Loadout.IsRestockSource(rounds, character) || Armory.IsLocked(rounds, character) ||
                    TakeGate.Judge(rounds) != PlayerFirstVerdict.Free) { Fail($"{rounds.Name} 被拿走了"); return; }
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
            foreach (var round in character.Inventory.FindAllItems(i => source.Contains(i) && i.Prefab == rounds.Prefab && Weapons.IsUsableAmmoFor(i, info) &&
                !Armory.InsideWeapon(i) && !Tidy.IsGiven(i, character) && !Escort.IsKit(i, character), recursive: true).OrderByDescending(i => i == rounds).ToList())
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
