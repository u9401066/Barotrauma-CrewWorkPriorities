using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Brings the ingredients to a fabricator and starts one batch (the fabricator finishes it on its own). Why it
    /// couldn't is in <see cref="Failure"/> (null when it was only called away).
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
        public bool Started;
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

        public override bool CheckObjectiveState() => Started;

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
                    onAbandon: () => Fail($"拿不到{next.Name}"));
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

            bool allIn = true;
            foreach (var item in ingredients)
            {
                if (item.ParentInventory == input) { continue; }
                if (!input.TryPutItem(item, character)) { allIn = false; }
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
                Fail("材料不符");
                return;
            }
            Fabricator.amountRemaining = 1;
            Fabricator.StartFabricating(Recipe, character);
            if (selected) { character.SelectedItem = null; }
            if (Fabricator.fabricatedItem != Recipe)
            {
                Fabricator.user = null;
                Fail("無法開始（輸出槽滿了？）");
                return;
            }
            Started = true;
            IsCompleted = true;
            Fabrication.NoteBatch(Fabricator, Recipe);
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
