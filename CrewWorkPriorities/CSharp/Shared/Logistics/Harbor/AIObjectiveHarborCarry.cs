using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One load of the station's work (2.22.1 哨站, SPEC §7, §8.1): picks up every item of the load first (into the pockets,
    /// never the hands' tools; 2.26.2: what lies in one cabinet at one go), then puts them into the container given, or a crate for both
    /// hands on the floor of the room given where no shelf takes it. An item someone else took, or one that
    /// can't be reached, is left out, not fought over; one that doesn't go in stays on the bot (<see cref="Harbor"/> puts it
    /// away when the job ends). With <see cref="Reown"/> what is in hand becomes that place's at once,
    /// so the ownership boundary lets it into the other place's cabinet and the carry-back leaves it
    /// there. A type of its own: vanilla keeps one objective per type, so it never drops another feature's move.
    /// </summary>
    internal sealed class AIObjectiveHarborCarry : AIObjective, ICarryRun
    {
        /// <summary>Vanilla's name for the objective type.</summary>
        public override Identifier Identifier { get; set; } = "cwp harbor carry".ToIdentifier();
        /// <summary>The load crosses the dock: our station is a friendly sub as far as vanilla's checks go.</summary>
        public override bool AllowInFriendlySubs => true;
        /// <summary>Vanilla mustn't put the carried things away between the pick-up and the put-in.</summary>
        public override bool AllowAutomaticItemUnequipping => false;
        /// <summary>A diving suit fits no pocket: it is carried on the body, and nobody takes it off him for being no use there.</summary>
        public override bool KeepDivingGearOn => Items.Exists(i => character.HasEquippedItem(i) && DivingGear.IsDivingGear(i));
        /// <summary>The same while something else goes first.</summary>
        public override bool KeepDivingGearOnAlsoWhenInactive => KeepDivingGearOn;

        /// <summary>The items of the load.</summary>
        public readonly List<Item> Items;
        /// <summary>Where they go (null: on the floor at <see cref="floor"/>).</summary>
        public readonly ItemContainer To;
        /// <summary>The spot a crate is put down at (null: it goes into <see cref="To"/>).</summary>
        private readonly ISpatialEntity floor;
        /// <summary>The place an item in hand belongs to from now on (null: it keeps its record).</summary>
        public readonly HomePlace? Reown;
        /// <summary>Something of the load it has on it.</summary>
        Item ICarryRun.Carried => Items.Find(i => Open(i) && i.IsOwnedBy(character));
        /// <summary>Where the load goes, once all of it is on the bot (the next piece may lie elsewhere).</summary>
        Hull ICarryRun.CarriedTo => Items.Exists(i => Open(i) && !i.IsOwnedBy(character)) ? null : To?.Item.CurrentHull ?? floor as Hull ?? (floor as WayPoint)?.CurrentHull;
        /// <summary>What went in.</summary>
        public readonly HashSet<Item> Stored = new HashSet<Item>();

        /// <summary>Items left out: someone else has them, or the bot couldn't get them or put them in.</summary>
        private readonly HashSet<Item> skipped = new HashSet<Item>();
        private AIObjectiveGetItem getItem;
        private AIObjectiveContainItem contain;
        private AIObjectiveGoTo goTo;

        /// <summary>A load for <paramref name="character"/> to carry into <paramref name="to"/>.</summary>
        public AIObjectiveHarborCarry(Character character, AIObjectiveManager objectiveManager, List<Item> items, ItemContainer to, HomePlace? reown, ISpatialEntity floor = null)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Items = items;
            To = to;
            Reown = reown;
            this.floor = to == null ? floor : null;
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
            if (floor == null && (To?.Item == null || To.Item.Removed || To.Inventory == null))
            {
                Abandon = true;
                return;
            }
            Claim();
            var fetch = Items.FirstOrDefault(i => Open(i) && !i.IsOwnedBy(character));
            if (fetch != null)
            {
                // Somebody has it, or a player said meanwhile that nobody touches its cabinet.
                if ((fetch.GetRootInventoryOwner() is Character other && other != character) || TakeGate.IsKept(fetch))
                {
                    skipped.Add(fetch);
                    return;
                }
                TryAddSubObjective(ref getItem,
                    () => new AIObjectiveGetItem(character, fetch, objectiveManager, equip: floor != null || !fetch.AllowedSlots.Contains(InvSlotType.Any))
                    {
                        MustBeSpecificItem = true,
                        AllowStealing = false,
                        SpeakIfFails = false
                    },
                    onCompleted: () =>
                    {
                        RemoveSubObjective(ref getItem);
                        TakeNeighbours(fetch);
                    },
                    onAbandon: () =>
                    {
                        skipped.Add(fetch);
                        RemoveSubObjective(ref getItem);
                    });
                return;
            }
            var put = Items.FirstOrDefault(i => Open(i) && i.IsOwnedBy(character));
            if (put != null && floor != null)
            {
                PutDown(put);
                return;
            }
            // Filled up meanwhile: the rest stays in the pockets, and the harbor has it put away (vanilla would drop it here).
            if (put != null && !To.Inventory.CanBePut(put))
            {
                skipped.Add(put);
                return;
            }
            if (put != null)
            {
                TryAddSubObjective(ref contain,
                    () => new AIObjectiveContainItem(character, put, To, objectiveManager),
                    onCompleted: () =>
                    {
                        RemoveSubObjective(ref contain);
                        Stored.Add(put);
                        // It stands at the container: the rest of the load follows at one go.
                        foreach (var item in Items)
                        {
                            if (Open(item) && item.IsOwnedBy(character) && To.Inventory.TryPutItem(item, character)) { Stored.Add(item); }
                        }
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

        /// <summary>Still to do: not gone, not left out, not there yet.</summary>
        private bool Open(Item item) => item != null && !item.Removed && !skipped.Contains(item) && !Stored.Contains(item) && To?.Inventory.Contains(item) != true;

        /// <summary>The bot stands at the cabinet the first one came out of: the load's others in it go into the pockets too, as far as they fit.</summary>
        private void TakeNeighbours(Item first)
        {
            foreach (var item in Items)
            {
                if (item == first || !Open(item) || item.IsOwnedBy(character) || item.ParentInventory == null || !item.AllowedSlots.Contains(InvSlotType.Any)) { continue; }
                if (item.GetRootInventoryOwner() is Character || !character.CanInteractWith(item, checkLinked: false)) { continue; }
                if (!character.Inventory.TryPutItem(item, character, CharacterInventory.AnySlot)) { break; }
            }
        }

        /// <summary>To the spot, then the crate down (never in water or on a ladder: a step further).</summary>
        private void PutDown(Item crate)
        {
            bool there = character.CurrentHull != null && Vector2.Distance(character.WorldPosition, floor.WorldPosition) < NearFloor;
            if (there && !character.IsClimbing && !character.AnimController.InWater)
            {
                RemoveSubObjective(ref goTo);
                crate.Drop(character);
                Stored.Add(crate);
                return;
            }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(floor, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                {
                    SpeakIfFails = false,
                    DebugLogWhenFails = false,
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    skipped.Add(crate);
                    RemoveSubObjective(ref goTo);
                });
        }

        /// <summary>This near (pixels) it is there: a waypoint is above the floor.</summary>
        private const float NearFloor = 200f;

        /// <summary>What is in hand belongs to <see cref="Reown"/> now.</summary>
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
            goTo = null;
        }
    }
}
