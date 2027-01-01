using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fetches a specific item (a weapon out of a locked cabinet) and puts it into a crewmate's inventory. 2.22.10.2 K3 (SPEC
    /// K3.3): a recipient with no room for it is no failure: the item goes into its cabinet in the room, else down at the
    /// recipient's feet, kept for them from the floor sweep and vanilla's cleanup (<see cref="SetDown"/>).
    /// </summary>
    internal sealed class AIObjectiveHandOver : AIObjective, ICarryRun
    {
        /// <summary>Two crew members pass things to each other from this near.</summary>
        internal const float HandRange = 130f;

        public override Identifier Identifier { get; set; } = "cwp hand over".ToIdentifier();
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;

        public readonly Item Item;
        public Character Recipient { get; private set; }
        /// <summary>Only the owner of a medical delivery may ask for a new recipient or hold the final transfer.</summary>
        internal System.Func<bool> RecipientLost, AwaitingRecipient;
        /// <summary>What it carries (the board's arrival watchdog).</summary>
        Item ICarryRun.Carried => Item;
        /// <summary>To where the recipient stands now.</summary>
        Hull ICarryRun.CarriedTo => Recipient?.CurrentHull;
        public bool Done { get; private set; }
        /// <summary>2.22.10.2 K3: where the item went when the recipient had no room for it, in words (null: into their inventory, or not yet).</summary>
        public string SetDown { get; private set; }

        /// <summary>Only this helper putting the item into the recipient's hands counts as a direct handoff.</summary>
        internal bool HandedOver { get; private set; }
        private readonly float priority;
        /// <summary>An item lent from a pocket must still belong to the lender and be free to hand over.</summary>
        private readonly System.Func<bool> mayLend;
        /// <summary>A directed handover may become obsolete during the walk, even when the item came from a cabinet.</summary>
        private readonly System.Func<bool> stillWanted;
        private AIObjectiveGetItem get;
        private AIObjectiveEscortReach reach;

        public AIObjectiveHandOver(Character character, AIObjectiveManager objectiveManager, Item item, Character recipient, float priority,
            System.Func<bool> mayLend = null, System.Func<bool> stillWanted = null)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Item = item;
            Recipient = recipient;
            this.priority = priority;
            this.mayLend = mayLend;
            this.stillWanted = stillWanted;
        }

        public override float GetPriority()
        {
            if (!Done && (Item == null || Item.Removed || Recipient == null || Recipient.Removed || Recipient.IsDead))
            {
                Done = true;
                Abandon = true;
            }
            Priority = Done ? 0f : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => Done && !Abandon;

        /// <summary>Keep the item, the original fetch and its ledger entry. Only the walk to the old hand is obsolete.</summary>
        internal bool Redirect(Character old, Character next)
        {
            if (AwaitingRecipient == null || Recipient != old || next == null || next == old || next == character ||
                Done || Abandon || IsCompleted || HandedOver || SetDown != null || Item == null || Item.Removed) { return false; }
            RemoveSubObjective(ref reach);
            Recipient = next;
            AwaitingRecipient = null;
            return true;
        }

        private bool CurrentRecipient() => AwaitingRecipient == null && (stillWanted == null || stillWanted());

        public override void Act(float deltaTime)
        {
            if (Done) { return; }
            if (!CurrentRecipient())
            {
                if ((AwaitingRecipient ?? RecipientLost)?.Invoke() != true) { Finish(false); return; }
                RemoveSubObjective(ref reach);
                // A change at the bedside does not stop collecting a reserved dose. Never pass it to the old hand.
                if (Item.GetRootInventoryOwner() is Character) { return; }
            }
            if (Item.GetRootInventoryOwner() == Recipient)
            {
                Finish(true);
                return;
            }
            if (Item.GetRootInventoryOwner() != character)
            {
                if (mayLend != null) { Finish(false); return; }
                RemoveSubObjective(ref reach);
                TryAddSubObjective(ref get,
                    () => new AIObjectiveGetItem(character, Item, objectiveManager, equip: false) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref get),
                    onAbandon: () => Finish(false));
                return;
            }
            RemoveSubObjective(ref get);
            TryAddSubObjective(ref reach,
                () => new AIObjectiveEscortReach(character, objectiveManager, Recipient,
                    () => CurrentRecipient() && Vector2.DistanceSquared(character.WorldPosition, Recipient.WorldPosition) < HandRange * HandRange && character.CanSeeTarget(Recipient),
                    () =>
                    {
                        if (Recipient.Inventory == null || !CurrentRecipient()) { return false; }
                        if (Item.GetRootInventoryOwner() == Recipient) { return true; }
                        if (Item.GetRootInventoryOwner() != character || (mayLend != null && !mayLend())) { return false; }
                        HandedOver = Recipient.Inventory.TryPutItem(Item, character, CharacterInventory.AnySlot) ||
                            Recipient.Inventory.TryPutItem(Item, character, Item.AllowedSlots);
                        return HandedOver || PutAside();
                    },
                    45f, HandRange * 0.6f),
                onCompleted: () => Finish(true),
                onAbandon: () => Finish(false));
        }

        /// <summary>
        /// The recipient has no room (Ref R165: CharacterInventory.TryPutItem refused both ways): into the item's own cabinet
        /// (Storage.ContainerFor) when it is in the recipient's room and the runner can reach and open it from where it stands
        /// (Character.CanInteractWith, Item.HasAccess), else (2.22.10.2 review spec-7, SPEC K3.3) into any other cabinet of that
        /// room the runner can reach and open and the item may go into (<see cref="RoomShelf"/>), else dropped where the runner stands, within reach of the recipient
        /// (Item.Drop puts it at the dropper's position), and marked set aside for them (FloorSweep.SetAside). Not a weapon,
        /// diving gear or an issued item (nobody's gear is left lying about: that stays a failure), and only inside.
        /// </summary>
        private bool PutAside()
        {
            var room = Recipient.CurrentHull;
            if (room == null || character.CurrentHull == null || Item.GetRootInventoryOwner() != character || Weapons.IsWeapon(Item) || DivingGear.IsDivingGear(Item) ||
                Armory.IsIssued(Item))
            {
                return false;
            }
            string who = Recipient.DisplayName;
            var home = Storage.ContainerFor(character, Item);
            if ((home is Item own && own.CurrentHull == room && own.OwnInventory != null && own.HasAccess(character) && character.CanInteractWith(own) &&
                own.OwnInventory.TryPutItem(Item, character) ? own : RoomShelf(room, home)) is Item box)
            {
                SetDown = $"放進 {box.Name}";
                Speech.Say(character, Talk.Report, Topic.Teamwork, Lines.Get("assist.setdown.cabinet", "[who]，你身上放不下，[item]我放進[box]了。",
                    ("who", who), ("item", Item.Name), ("box", box.Name)), $"cwpsetdown{Recipient.ID}", 30f, fresh: true);
                return true;
            }
            Item.Drop(character);
            if (Item.GetRootInventoryOwner() == character) { return false; }
            FloorSweep.SetAside(Item, Recipient, GameClock.Now);
            SetDown = $"放在 {Recipient.Name} 腳邊";
            Speech.Say(character, Talk.Report, Topic.Teamwork, Lines.Get("assist.setdown.floor", "[who]，你身上放不下，[item]放在你腳邊。",
                ("who", who), ("item", Item.Name)), $"cwpsetdown{Recipient.ID}", 30f, fresh: true);
            return true;
        }

        /// <summary>
        /// 2.22.10.2 review (spec-7): another cabinet in <paramref name="room"/> (not <paramref name="skip"/>, the item's own) the
        /// supply rule gives the runner (SupplySource.ShelfIn: reachable, open for it, the item's place, takes it), the nearest to the
        /// recipient, the item put in. Null: none (then the floor).
        /// </summary>
        private Item RoomShelf(Hull room, Item skip) =>
            SupplySource.ShelfIn(room, Item, character, skip, Recipient.WorldPosition) is Item box && box.OwnInventory.TryPutItem(Item, character) ? box : null;

        private void Finish(bool success)
        {
            if (Done) { return; }
            Done = true;
            if (success) { IsCompleted = true; }
            else { Abandon = true; }
        }

        public override void Reset()
        {
            base.Reset();
            get = null;
            reach = null;
        }
    }
}
