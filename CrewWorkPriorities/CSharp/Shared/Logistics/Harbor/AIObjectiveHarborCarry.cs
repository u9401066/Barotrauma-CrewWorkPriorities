using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One load of the station's work (2.22.1 哨站, SPEC §7, §8.1): picks up every item of the load first (into the pockets,
    /// never the hands' tools), then puts them one by one into the container given. An item someone else took, or one that
    /// can't be reached, is left out, not fought over; one that doesn't go in stays on the bot (<see cref="Harbor"/> puts it
    /// away when the job ends). With <see cref="Reown"/> what is in hand becomes that place's at once, as the restock always
    /// did (Upkeep.FollowTrip), so the ownership boundary lets it into the other place's cabinet and the carry-back leaves it
    /// there. A type of its own: vanilla keeps one objective per type, so it never drops another feature's move.
    /// </summary>
    internal sealed class AIObjectiveHarborCarry : AIObjective
    {
        /// <summary>Vanilla's name for the objective type.</summary>
        public override Identifier Identifier { get; set; } = "cwp harbor carry".ToIdentifier();
        /// <summary>The load crosses the dock: our station is a friendly sub as far as vanilla's checks go.</summary>
        public override bool AllowInFriendlySubs => true;
        /// <summary>Vanilla mustn't put the carried things away between the pick-up and the put-in.</summary>
        public override bool AllowAutomaticItemUnequipping => false;

        /// <summary>The items of the load.</summary>
        public readonly List<Item> Items;
        /// <summary>Where they go.</summary>
        public readonly ItemContainer To;
        /// <summary>The place an item in hand belongs to from now on (null: it keeps its record).</summary>
        public readonly HomePlace? Reown;
        /// <summary>How many went in.</summary>
        public int Stored { get; private set; }

        /// <summary>Items left out: someone else has them, or the bot couldn't get them or put them in.</summary>
        private readonly HashSet<Item> skipped = new HashSet<Item>();
        private AIObjectiveGetItem getItem;
        private AIObjectiveContainItem contain;

        /// <summary>A load for <paramref name="character"/> to carry into <paramref name="to"/>.</summary>
        public AIObjectiveHarborCarry(Character character, AIObjectiveManager objectiveManager, List<Item> items, ItemContainer to, HomePlace? reown)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Items = items;
            To = to;
            Reown = reown;
        }

        /// <summary>The priority CWP's work rules give it (Managed); vanilla's own disallow rule first.</summary>
        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            return Priority;
        }

        /// <summary>Done when every item is in or left out.</summary>
        public override bool CheckObjectiveState() => IsCompleted;

        /// <summary>The next step: the container gone ends it; then fetch what isn't in hand yet; then put in what is.</summary>
        public override void Act(float deltaTime)
        {
            if (To?.Item == null || To.Item.Removed || To.Inventory == null)
            {
                Abandon = true;
                return;
            }
            Claim();
            var fetch = Items.FirstOrDefault(i => Open(i) && !i.IsOwnedBy(character));
            if (fetch != null)
            {
                if (fetch.GetRootInventoryOwner() is Character other && other != character)
                {
                    skipped.Add(fetch);
                    return;
                }
                TryAddSubObjective(ref getItem,
                    () => new AIObjectiveGetItem(character, fetch, objectiveManager, equip: false)
                    {
                        MustBeSpecificItem = true,
                        AllowStealing = false,
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () =>
                    {
                        skipped.Add(fetch);
                        RemoveSubObjective(ref getItem);
                    });
                return;
            }
            var put = Items.FirstOrDefault(i => Open(i) && i.IsOwnedBy(character));
            if (put != null)
            {
                TryAddSubObjective(ref contain,
                    () => new AIObjectiveContainItem(character, put, To, objectiveManager),
                    onCompleted: () =>
                    {
                        Stored++;
                        RemoveSubObjective(ref contain);
                    },
                    onAbandon: () =>
                    {
                        skipped.Add(put);
                        RemoveSubObjective(ref contain);
                    });
                return;
            }
            IsCompleted = true;
        }

        /// <summary>Still to do: not gone, not left out, not in the container yet.</summary>
        private bool Open(Item item) => item != null && !item.Removed && !skipped.Contains(item) && !To.Inventory.Contains(item);

        /// <summary>What is in hand belongs to <see cref="Reown"/> now (the restock's way, Upkeep.FollowTrip).</summary>
        private void Claim()
        {
            if (Reown is not HomePlace place) { return; }
            foreach (var item in Items)
            {
                if (item.Removed || item.GetRootInventoryOwner() != character) { continue; }
                if (!HomeScope.Recorded(item, out var origin) || origin != place) { HomeScope.Record(item, place); }
            }
        }

        /// <summary>Vanilla's reset (when it is selected again): the steps start over, what is in hand stays.</summary>
        public override void Reset()
        {
            base.Reset();
            getItem = null;
            contain = null;
        }
    }
}
