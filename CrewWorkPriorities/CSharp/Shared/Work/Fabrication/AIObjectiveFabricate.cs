using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Brings the ingredients to a fabricator and starts one batch (the fabricator finishes it on its own), or with
    /// <see cref="Batches"/> above 1 as many as the ingredients put into its input make (2.20.7: the empties' recycling).
    /// Why it couldn't is in <see cref="Failure"/> (null when it was only called away).
    /// </summary>
    internal sealed class AIObjectiveFabricate : AIObjective
    {
        private const int MaxApproaches = 3;

        public override Identifier Identifier { get; set; } = "cwp fabricate".ToIdentifier();
        public override bool ConcurrentObjectives => true;

        public readonly Fabricator Fabricator;
        public readonly FabricationRecipe Recipe;
        private readonly List<Item> ingredients;
        public string Failure;
        /// <summary>Only a failed pickup before touching the machine can try another copy of the same material.</summary>
        internal Item FailedPickup { get; private set; }
        public bool Started;
        /// <summary>A consented order rechecks its authority at the machine, before placing or spending any items.</summary>
        internal Func<bool> AuthorizeStart;
        /// <summary>Batches wanted (the ingredients hold that many sets); 1 for every caller before 2.20.7.</summary>
        public int Batches = 1;
        /// <summary>Batches the fabricator was set to make when it started (only the complete sets that fit in its input).</summary>
        public int BatchesStarted { get; private set; }
        private AIObjectiveGetItem getItem;
        private Item fetching;
        private AIObjectiveGoTo goTo;
        private int approaches;

        public AIObjectiveFabricate(Character character, AIObjectiveManager objectiveManager, Fabricator fabricator, FabricationRecipe recipe, List<Item> ingredients)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Fabricator = fabricator;
            Recipe = recipe;
            this.ingredients = ingredients;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState()
        {
            // Vanilla TryComplete checks a concurrent parent before running the child, but calls its Act afterwards.
            // Detach the fetch here so it cannot take a newly reserved dose on the very tick it arrives.
            if (!Started && getItem != null && SupplySource.Claimed(fetching, out _)) { RemoveSubObjective(ref getItem); }
            return Started;
        }

        private void Fail(string reason)
        {
            Failure = reason;
            Abandon = true;
        }

        public override void Act(float deltaTime)
        {
            var station = Fabricator.Item;
            if (station.Removed || station.Condition <= 0f) { Fail("製造機壞了"); return; }
            if (Fabricator.fabricatedItem != null) { Fail("製造機正在做別的東西"); return; }
            var input = Fabricator.InputContainer.Inventory;
            foreach (var item in ingredients)
            {
                var root = item.GetRootInventoryOwner();
                if (item.Removed || (root is Character holder && holder != character)) { Fail($"{item.Name} 不見了"); return; }
                // Recheck the batch before starting a fetch or depositing. The active pickup was checked above.
                if (root != character && (getItem == null || item != fetching) && SupplySource.Claimed(item, out _))
                {
                    RemoveSubObjective(ref getItem);
                    Fail($"{item.Name} 已預留給補給任務");
                    return;
                }
            }
            var next = ingredients.FirstOrDefault(i => i.ParentInventory != input && i.GetRootInventoryOwner() != character);
            if (next != null)
            {
                if (fetching != next)
                {
                    RemoveSubObjective(ref getItem);
                    fetching = next;
                }
                TryAddSubObjective(ref getItem,
                    () => new AIObjectiveGetItem(character, next, objectiveManager, equip: false, priorityModifier: 1f)
                    {
                        MustBeSpecificItem = true,
                        AllowStealing = false,
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => { FailedPickup = next; Fail($"拿不到{next.Name}"); });
                return;
            }
            RemoveSubObjective(ref getItem);
            if (!character.CanInteractWith(station, checkLinked: false))
            {
                TryAddSubObjective(ref goTo,
                    () =>
                    {
                        approaches++;
                        return new AIObjectiveGoTo(station, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                        {
                            SpeakIfFails = false
                        };
                    },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Fail("走不到製造機"));
                if (approaches > MaxApproaches) { Fail("搆不到製造機"); }
                return;
            }
            RemoveSubObjective(ref goTo);

            bool bind = AuthorizeStart != null && Batches == 1;
            if ((bind && !Fabrication.CanBindInputs()) || (AuthorizeStart != null && !AuthorizeStart())) { Fail("請製條件已變更"); return; }
            var moved = bind ? new List<Item>() : null;
            void UndoDeposit()
            {
                if (moved == null) { return; }
                foreach (var part in moved)
                {
                    if (part.Removed || part.ParentInventory != input) { continue; }
                    if (!character.Inventory.TryPutItem(part, character, CharacterInventory.AnySlot)) { Fabrication.NoteBrought(part); }
                }
            }
            bool allIn = true;
            foreach (var item in ingredients)
            {
                if (item.ParentInventory == input) { continue; }
                if (!input.TryPutItem(item, character)) { allIn = false; }
                else { moved?.Add(item); }
            }
            if (bind && !allIn)
            {
                UndoDeposit();
                Fail("材料不符");
                return;
            }
            // Ingredients that didn't fit are taken from the bot's inventory while it has the fabricator selected.
            bool selected = !allIn && character.SelectedItem != station;
            if (selected) { character.SelectedItem = station; }
            Fabricator.user = character;
            Fabricator.RefreshAvailableIngredients();
            if (Fabrication.OutputBlocked(Fabricator, Recipe)) { Fail("輸出格滿了"); return; }
            if (!Fabricator.CanBeFabricated(Recipe, Fabricator.availableIngredients, character))
            {
                if (selected) { character.SelectedItem = null; }
                Fabricator.user = null;
                UndoDeposit();
                Fail("材料不符");
                return;
            }
            // Further batches take their ingredients from the input only (the bot doesn't stay at the machine).
            BatchesStarted = Batches <= 1 ? 1 : Math.Max(1, Math.Min(Batches, SetsIn(input)));
            Fabricator.amountRemaining = BatchesStarted;
            if (bind && !Fabrication.BindInputs(Fabricator, Recipe, character, ingredients))
            {
                if (selected) { character.SelectedItem = null; }
                Fabricator.user = null;
                UndoDeposit();
                Fail("材料不符");
                return;
            }
            Fabricator.StartFabricating(Recipe, character);
            if (selected) { character.SelectedItem = null; }
            if (Fabricator.fabricatedItem != Recipe)
            {
                Fabricator.user = null;
                UndoDeposit();
                if (bind) { Fabrication.EndInputs(Fabricator); }
                Fail("無法開始（輸出槽滿了？）");
                return;
            }
            Started = true;
            IsCompleted = true;
            Fabrication.NoteBatch(Fabricator, Recipe);
        }

        /// <summary>The ingredients this batch is carrying or putting in (reserved: no other planner takes them).</summary>
        public IReadOnlyList<Item> Ingredients => ingredients;

        /// <summary>How many complete sets of the recipe's ingredients lie in the input (at most <see cref="Batches"/>).</summary>
        private int SetsIn(Inventory input)
        {
            var used = new HashSet<Item>();
            var inside = input.AllItems.ToList();
            for (int n = 0; n < Batches; n++)
            {
                foreach (var req in Recipe.RequiredItems)
                {
                    for (int k = 0; k < req.Amount; k++)
                    {
                        var item = inside.FirstOrDefault(i => !used.Contains(i) && req.MatchesItem(i) && req.IsConditionSuitable(i.ConditionPercentage));
                        if (item == null) { return n; }
                        used.Add(item);
                    }
                }
            }
            return Batches;
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            fetching = null;
            goTo = null;
        }
    }
}
