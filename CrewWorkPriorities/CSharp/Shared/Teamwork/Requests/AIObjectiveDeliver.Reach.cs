// 2.26.0 (F1; split out of AIObjectiveDeliver.cs): where a load goes, when it is there, and the way back. On 12-23 eleven
// requests at a fabricator ended with nothing in it: a walk to an item ends where vanilla lets the bot use it, up to
// InteractDistance from its edge (about 200 px from that machine's middle), and the hand-over asked for 130 px.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The load's destination, its reach and its return.</summary>
    internal sealed partial class AIObjectiveDeliver
    {
        /// <summary>The board's arrival watchdog: the first stack, once all are in hand.</summary>
        Item ICarryRun.Carried => pending.Count == 0 && carried.Count > 0 ? carried[0] : null;

        /// <summary>The board's arrival watchdog: to the machine or the player's room (null: on the way back, not measured).</summary>
        Hull ICarryRun.CarriedTo => returning ? null : UseMachine() ? Machine.CurrentHull : Recipient?.CurrentHull;

        /// <summary>The fabricator being helped is the place to go: it is still there and idle, and the player has it open or is near it.</summary>
        private bool UseMachine() => Machine != null && !Machine.Removed && IdleInput(Machine) != null &&
            (Recipient.SelectedItem == Machine || Recipient.SelectedSecondaryItem == Machine ||
                Vector2.DistanceSquared(Machine.WorldPosition, Recipient.WorldPosition) < 4f * HandRange * HandRange);

        /// <summary>
        /// Within reach to hand over: a machine or a cabinet when vanilla says so, which is where its own walk ends
        /// (AIObjectiveGoTo.CheckObjectiveState asks the same: from the item's edge, no wall between); a person within <see cref="HandRange"/>.
        /// </summary>
        private bool Near(ISpatialEntity target) => target switch
        {
            null => false,
            Item item => !item.Removed && character.CanInteractWith(item, checkLinked: false),
            Character client => !client.Removed && Vector2.DistanceSquared(character.WorldPosition, client.WorldPosition) < HandRange * HandRange &&
                character.CanSeeTarget(client),
            _ => false,
        };

        /// <summary>A walk ended: there, or (vanilla also ends one at a thing it can't use) as a failed one: the patience runs, the next walk waits a little.</summary>
        private void Arrived(ISpatialEntity target)
        {
            if (Near(target))
            {
                RemoveSubObjective(ref goTo);
                waitSince = double.NaN;
            }
            else { WalkFailed(); }
        }

        /// <summary>No way there for now: the patience starts, the next walk comes after <see cref="RetryWalk"/>.</summary>
        private void WalkFailed()
        {
            RemoveSubObjective(ref goTo);
            nextWalk = GameClock.Now + RetryWalk;
            if (double.IsNaN(waitSince)) { waitSince = GameClock.Now; }
        }

        /// <summary>
        /// The load's clocks run while it is the bot's work, its fetches and walks included (vanilla calls no Act while a
        /// sub-objective runs): after <see cref="GiveUpAfter"/> it goes back, and the way back has <see cref="WaitFor"/> (what is
        /// left then is the ledger's tidying's).
        /// </summary>
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (Finished || objectiveManager.CurrentObjective != this) { return; }
            acted += deltaTime;
            if (returning)
            {
                if (acted > WaitFor) { Finish(Failure); }
                return;
            }
            if (pending.Count == 0 && carried.Count > 0 && double.IsNaN(waitSince)) { HeldFor += deltaTime; }
            if (acted > GiveUpAfter) { StartReturn("太久了"); }
        }

        /// <summary>The input of a fabricator or deconstructor that isn't running (null: not one, or busy).</summary>
        internal static ItemContainer IdleInput(Item machine)
        {
            if (machine?.GetComponent<Fabricator>() is Fabricator fab) { return fab.IsActive || fab.InputContainer?.Inventory == null || fab.InputContainer.Inventory.Locked ? null : fab.InputContainer; }
            if (machine?.GetComponent<Deconstructor>() is Deconstructor de) { return de.IsActive || de.InputContainer?.Inventory == null || de.InputContainer.Inventory.Locked ? null : de.InputContainer; }
            return null;
        }

        /// <summary>Only an active, explicitly requested one-item load can authorise a set-down.</summary>
        internal Func<Item, bool> RequestedCargo;

        /// <summary>Crates, suits and ammunition boxes may lack a pocket slot. Empty hands are never presumed.</summary>
        internal static bool HandCargo(bool requested, IEnumerable<InvSlotType> slots)
        {
            if (!requested) { return false; }
            bool hands = false;
            foreach (var slot in slots)
            {
                if (slot == InvSlotType.Any) { return false; }
                if ((slot & (InvSlotType.LeftHand | InvSlotType.RightHand)) != 0) { hands = true; }
            }
            return hands;
        }

        /// <summary>Protect the box and everything it would move, at planning time and again before releasing it.</summary>
        internal static bool ProtectedCargo(Item item)
        {
            bool Protected(Item i) => i.IsSalvageMissionItem || HomeScope.Foreign(i) || i.OrderedToBeIgnored;
            return Protected(item) || item.OwnInventory?.FindItem(Protected, recursive: true) != null;
        }

        /// <summary>A drop callback is not evidence. The same item must be loose within reach in the original room.</summary>
        internal static bool Landed(bool loose, bool sameRoom, float distanceSquared) =>
            loose && sameRoom && distanceSquared < HandRange * HandRange;

        private bool SetDownRequested(Item item)
        {
            if (RequestedCargo == null || Finished || !Config.IsAuthority || !Config.Enabled || !Fixes.Requests.On ||
                !RecipientHere || !StillOurs(item) || !HandCargo(RequestedCargo(item), item.AllowedSlots) ||
                ProtectedCargo(item) || item.HiddenInGame || item.NonInteractable || item.ParentInventory != character.Inventory ||
                character.IsIncapacitated || character.LockHands || character.IsClimbing || character.AnimController.InWater ||
                character.CurrentHull is not Hull room || room != Recipient.CurrentHull || !HomeScope.IsHome(character.Submarine) ||
                !Players.Able(Recipient) || !Near(Recipient) || CombatGear.RoomDanger(character, room, character.WorldPosition) != null) { return false; }
            item.Drop(character);
            return !Finished && !item.Removed && RecipientHere && RequestedCargo(item) && Near(Recipient) &&
                Landed(item.ParentInventory == null && item.GetRootInventoryOwner() is not Character,
                    Recipient.CurrentHull == room && Hull.FindHull(item.WorldPosition, room, useWorldCoordinates: true) == room,
                    Vector2.DistanceSquared(item.WorldPosition, Recipient.WorldPosition)) && Recipient.CanSeeTarget(item);
        }

        /// <summary>The player can't be reached: carry the load back where it came from.</summary>
        private void StartReturn(string why)
        {
            RemoveSubObjective(ref goTo);
            RemoveSubObjective(ref get);
            pending.Clear();
            Failure = why;
            returning = true;
            acted = 0.0;
            if (carried.Count == 0) { Finish(why); }
        }

        /// <summary>Walks to where the first carried stack lay and puts back what fits; what doesn't goes with the ledger's tidying.</summary>
        private void PutBack()
        {
            // The very inventory it came from: a machine's own (Item.OwnInventory) is its input, and what it made isn't for that.
            var shelf = carried.Count > 0 && origins.TryGetValue(carried[0], out var from) ? from : null;
            if (shelf?.Owner is not Item home || home.Removed || shelf.Locked || !home.HasAccess(character) ||
                home.GetRootInventoryOwner() is Character || !home.IsInteractable(character))
            {
                Finish(Failure);
                return;
            }
            if (!Near(home))
            {
                if (GameClock.Now < nextWalk) { return; }
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(home, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f,
                        minimumCloseEnoughDistance: HandRange * 0.6f) { AllowGoingOutside = false, SpeakIfFails = false, DebugLogWhenFails = false },
                    onCompleted: () => Arrived(home),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref goTo);
                        Finish(Failure);
                    });
                return;
            }
            foreach (var item in carried.ToArray())
            {
                if (StillOurs(item) && origins.TryGetValue(item, out var its) && its == shelf && shelf.TryPutItem(item, character) &&
                    !item.Removed && item.ParentInventory == shelf)
                {
                    carried.Remove(item);
                    ReturnedTo = home;
                }
            }
            Finish(Failure);
        }
    }
}
