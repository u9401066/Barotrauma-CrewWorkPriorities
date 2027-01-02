using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fetch one specific item and transfer it within reach. A failed receipt leaves the item with the
    /// courier. Another person taking it first is never this courier's success.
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
        private bool attempted;
        private readonly bool forPlayer;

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
            forPlayer = recipient?.IsPlayer == true && mayLend == null && stillWanted != null;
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
                Done || Abandon || IsCompleted || HandedOver || attempted || Item == null || Item.Removed) { return false; }
            RemoveSubObjective(ref reach);
            Recipient = next;
            AwaitingRecipient = null;
            return true;
        }

        private bool CurrentRecipient() => AwaitingRecipient == null && (stillWanted == null || stillWanted());

        public override void Act(float deltaTime)
        {
            if (Done || Abandon || attempted) { return; }
            if (Item == null || Item.Removed || !Courier(character) || (Item.GetRootInventoryOwner() is Character owner && owner != character))
            {
                Finish(false);
                return;
            }
            if (!CurrentRecipient())
            {
                if ((AwaitingRecipient ?? RecipientLost)?.Invoke() != true) { Finish(false); return; }
                RemoveSubObjective(ref reach);
                // A change at the bedside does not stop collecting a reserved dose. Never pass it to the old hand.
                if (Item.GetRootInventoryOwner() is Character) { return; }
            }
            if (AwaitingRecipient == null && !ValidPair()) { Finish(false); return; }
            if (Item.GetRootInventoryOwner() != character)
            {
                if (mayLend != null || TakeGate.Judge(Item) != PlayerFirstVerdict.Free || Item.IsSalvageMissionItem ||
                    Item.OrderedToBeIgnored || Item.ParentInventory?.Locked == true) { Finish(false); return; }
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
                    Pass,
                    45f, HandRange * 0.6f),
                onCompleted: () => Finish(HandedOver),
                onAbandon: () => Finish(false));
        }

        private static bool Courier(Character c) => c != null && !c.Removed && !c.IsDead && c.IsBot && !c.IsPlayer &&
            Config.IsManagedBot(c) && !c.IsIncapacitated && !c.LockHands && c.Inventory != null && !c.Inventory.Locked;

        private bool ValidPair() => Recipient != null && Recipient != character && Recipient.Inventory != null &&
            HandOverRules.Pair(character.TeamID == Recipient.TeamID, Courier(character), Courier(Recipient), forPlayer, Players.Present(Recipient)) &&
            !Recipient.IsIncapacitated && !Recipient.Inventory.Locked && Armory.LeftBe(character) == null && (forPlayer || Armory.LeftBe(Recipient) == null);

        /// <summary>Only inspect the owner's active trips. An item already in hand no longer has a shelf claim.</summary>
        internal static bool Committed(Character giver, Item item, AIObjectiveHandOver self = null)
        {
            if (giver?.AIController is not HumanAIController ai) { return false; }
            foreach (var task in ai.ObjectiveManager.Objectives)
            {
                if (task == self) { return false; }
                if (task is AIObjectiveHandOver run && run.Item == item && !run.Done && !run.Abandon && !run.IsCompleted) { return true; }
            }
            return false;
        }

        /// <summary>A long gun or a life-saving dose can use genuinely free hands. Never take off a worn item.</summary>
        private static InvSlotType FreeHands(Character receiver, Item item, bool urgent)
        {
            const InvSlotType both = InvSlotType.LeftHand | InvSlotType.RightHand;
            if (!HandOverRules.Hands(urgent, !item.AllowedSlots.Contains(InvSlotType.Any),
                !receiver.LockHands && !receiver.BothHandsDisabled && !receiver.HeldItems.Any(), receiver.IsPlayer)) { return InvSlotType.None; }
            foreach (var slots in item.AllowedSlots)
            {
                if (slots != InvSlotType.LeftHand && slots != InvSlotType.RightHand && slots != both) { continue; }
                if (receiver.Inventory.CanBePut(item, slots)) { return slots; }
            }
            return InvSlotType.None;
        }

        /// <summary>An explicit empty pocket for a player's request, a gun or an item carried in hand.</summary>
        internal static int ReceiptSlot(Character receiver, Item item)
        {
            if (receiver?.Inventory is not CharacterInventory inv || inv.Locked || !item.AllowedSlots.Contains(InvSlotType.Any)) { return -1; }
            for (int at = 0; at < inv.Capacity; at++)
            {
                if (Pockets.SlotAllowed(inv.SlotTypes[at], inv.GetItemAt(at) != null, emptyOnly: true, sameKind: false) &&
                    inv.CanBePutInSlot(item, at)) { return at; }
            }
            return -1;
        }

        /// <summary>Loan appraisal and actual receipt use the same choices.</summary>
        internal static bool Room(Character giver, Character receiver, Item item, bool life) =>
            ReceiptSlot(receiver, item) >= 0 || Pockets.CanReceive(giver, receiver, item) ||
            FreeHands(receiver, item, life) != InvSlotType.None;

        private bool Pass()
        {
            if (Done || attempted || Abandon || IsCompleted || Item == null || Item.Removed || !ValidPair() || !CurrentRecipient() ||
                Item.GetRootInventoryOwner() != character || Committed(character, Item, this) || Item.Illegitimate || Item.HiddenInGame ||
                Item.NonInteractable || ItemBans.Banned(Item.Prefab) || TakeGate.Judge(Item) != PlayerFirstVerdict.Free ||
                (mayLend != null && !mayLend()) || Item.IsSalvageMissionItem || Item.OrderedToBeIgnored || Item.IsStuckInHandSlot ||
                Tidy.IsGiven(Item, character) || Escort.IsHaul(Item, character) || BulkHaul.Claims(Item) || Surgery.Keeps(Item) ||
                CarryLedger.HasClaim(character, Item, AIObjectiveDeliver.LedgerOwner) || Outfit.IsReserved(Item, Recipient) ||
                Sidearm.Reserved(Item, Recipient) || Armory.Promised(Item, Recipient) || Sidearm.LockOf(character) == Item ||
                Armory.IsIssued(Item) || Item.ParentInventory?.Locked == true || !Pockets.Accessible(character, Item)) { return false; }
            var receiver = Recipient;
            bool Put()
            {
                if (!forPlayer && Pockets.CanReceive(character, receiver, Item))
                {
                    return Pockets.TryReceive(character, receiver, Item);
                }
                // Ordinary player aid and large weapons can use a free inventory slot, never a player's hands.
                int at = ReceiptSlot(receiver, Item);
                if (at >= 0)
                {
                    return receiver.Inventory.TryPutItem(Item, at, allowSwapping: false, allowCombine: false, user: character) &&
                        Item.ParentInventory == receiver.Inventory && receiver.Inventory.GetItemAt(at) == Item;
                }
                var slot = FreeHands(receiver, Item, priority >= Teamwork.LifeSaverPriority);
                return slot != InvSlotType.None && receiver.Inventory.TryPutItem(Item, character, new List<InvSlotType> { slot });
            }
            HandedOver = HandOverRules.Once(ref attempted, Put, () => !Item.Removed && Item.GetRootInventoryOwner() == receiver);
            return HandedOver;
        }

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
