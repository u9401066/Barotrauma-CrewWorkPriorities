using Barotrauma;
using Barotrauma.Items.Components;
using System;

namespace CrewWorkPriorities
{
    /// <summary>What a clothes trip is for (2.21.3).</summary>
    internal enum ClothesPurpose
    {
        /// <summary>Outfit's everyday swap.</summary>
        Peace,
        /// <summary>The combat loadout putting armour on before contact.</summary>
        Combat,
        /// <summary>The combat loadout changing back (the everyday garment on, or the armour off into its cabinet).</summary>
        Restore,
    }

    /// <summary>
    /// Walks to the item (or the cabinet holding it) and changes into it. 2.21.3: what it is for (<see cref="Purpose"/>), a
    /// reason to stop checked every frame (<see cref="Abort"/>: the combat loadout's recheck), a call in the frame the change
    /// succeeds (<see cref="Done"/>: the combat record is written then, IB4), and a take-off mode: walk to a cabinet, take the
    /// worn item off into it, then put on one carried in the backpack (the change back's R-b). Still one per bot (vanilla's
    /// AddObjective keeps one per type, V17).
    /// </summary>
    internal sealed class AIObjectiveChangeClothes : AIObjective
    {
        private const int MaxApproaches = 3;
        /// <summary>The failure of a combat or restore trip whose slot holds diving gear (it never swaps a suit off).</summary>
        internal const string DiveWorn = "穿著潛水裝";

        public override Identifier Identifier { get; set; } = "cwp change clothes".ToIdentifier();
        // Act every frame while walking: change as soon as the cabinet is within reach.
        public override bool ConcurrentObjectives => true;

        /// <summary>The item to put on (take-off mode: the worn item to take off).</summary>
        public readonly Item Target;
        /// <summary>The slot changed.</summary>
        public readonly InvSlotType Slot;
        /// <summary>Take-off mode: the cabinet the worn <see cref="Target"/> goes into (null: put <see cref="Target"/> on).</summary>
        public readonly ItemContainer Into;
        /// <summary>Take-off mode: then put this on from the backpack (null: leave the slot empty).</summary>
        public readonly Item ThenWear;
        /// <summary>2.26.2: the crewmate who wears <see cref="Target"/>: the two swap what they wear in the slot (null: it lies somewhere).</summary>
        public Character With;
        /// <summary>Recheck a planned upgrade or donation immediately before changing clothes.</summary>
        internal Func<bool> ConfirmChange;
        /// <summary>What the trip is for (Outfit's swap by default).</summary>
        public ClothesPurpose Purpose = ClothesPurpose.Peace;
        /// <summary>A reason to stop now (null: go on), asked every frame.</summary>
        public Func<string> Abort;
        /// <summary>Called in the frame the change succeeded.</summary>
        public Action<AIObjectiveChangeClothes> Done;
        /// <summary>What came off (the garment worn before; take-off mode: the item taken off).</summary>
        public Item Old;
        /// <summary>Why it failed, in words (null: it didn't).</summary>
        public string Failure;
        /// <summary><see cref="Abort"/> stopped it: not the thing's fault, nor the cabinet's.</summary>
        public bool CalledOff;
        private AIObjectiveGoTo goTo;
        private AIObjectiveEscortReach reach;
        private Item own;
        private readonly Item originalWorn;
        private readonly bool packedBag;
        private double nextBagCheck;
        private int approaches;

        /// <summary>Put <paramref name="target"/> on in <paramref name="slot"/>.</summary>
        public AIObjectiveChangeClothes(Character character, AIObjectiveManager objectiveManager, Item target, InvSlotType slot)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Target = target;
            Slot = slot;
            originalWorn = character.Inventory?.GetItemInLimbSlot(slot);
            packedBag = slot == InvSlotType.Bag && Outfit.HasContents(target);
        }

        /// <summary>Take-off mode: walk to <paramref name="into"/>'s cabinet, take the worn <paramref name="worn"/> off into it, then wear <paramref name="thenWear"/> (if carried).</summary>
        public AIObjectiveChangeClothes(Character character, AIObjectiveManager objectiveManager, Item worn, InvSlotType slot, ItemContainer into, Item thenWear)
            : this(character, objectiveManager, worn, slot)
        {
            Into = into;
            ThenWear = thenWear;
        }

        /// <summary>The priority CWP's rules gave it (Managed).</summary>
        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            return Priority;
        }

        /// <summary>Done: the target is on (take-off mode: it is off, and the carried one on if there was one).</summary>
        public override bool CheckObjectiveState()
        {
            var worn = character.Inventory?.GetItemInLimbSlot(Slot);
            return Into == null ? worn == Target : worn != Target && (ThenWear == null || IsCompleted || worn == ThenWear);
        }

        /// <summary>Stops if told to; walks there; changes at the cabinet.</summary>
        public override void Act(float deltaTime)
        {
            if (Abort?.Invoke() is string why)
            {
                Failure = why;
                CalledOff = Abandon = true;
                return;
            }
            if (Into != null)
            {
                ActTakeOff();
                return;
            }
            if (With != null)
            {
                ActExchange();
                return;
            }
            // Cancel the walk promptly if permission expired or the player changed the approved load.
            // The cabinet still does its own check immediately before the swap.
            if (packedBag && Purpose == ClothesPurpose.Peace && GameClock.Now >= nextBagCheck)
            {
                nextBagCheck = GameClock.Now + 1.0;
                if (!Outfit.MayWearBag(character, Target, originalWorn, packedBag))
                {
                    Outfit.BagConsent.Used(character, Target);
                    CalledOff = Abandon = true;
                    return;
                }
            }
            // 2.21.3 (review): the combat loadout never swaps diving gear off (a suit put on during the walk, V16): it stops.
            if (Purpose != ClothesPurpose.Peace && DivingGear.IsDivingGear(character.Inventory?.GetItemInLimbSlot(Slot)))
            {
                Failure = DiveWorn;
                Abandon = true;
                return;
            }
            // Nor takes anything out of someone else's hands (a player picked up the everyday garment meanwhile).
            if (Target.GetRootInventoryOwner() is Character holder && holder != character)
            {
                Failure = "在別人身上";
                Abandon = true;
                return;
            }
            // Changing back puts on what the bot wore, worn out or not; a swap goes for usable items only.
            if (Target.Removed || (Purpose != ClothesPurpose.Restore && (Target.Condition <= 0f || !(Loadout.IsRestockSource(Target, character) || Loadout.StationGives(Target)))))
            {
                // The station stopped giving (its alarm, the recall): no fault of the thing's, so it isn't set aside.
                Failure = !Target.Removed && HomeScope.LyingPlace(Target) == HomePlace.Station && !HomeScope.Supplying ? null : "已經不在了";
                Abandon = true;
                return;
            }
            var reach = Target.GetRootInventoryOwner() as Item ?? Target;
            if (Target.GetRootInventoryOwner() == character || character.CanInteractWith(reach, checkLinked: false))
            {
                RemoveSubObjective(ref goTo);
                if (Slot == InvSlotType.Bag && Purpose == ClothesPurpose.Peace && !Outfit.MayWearBag(character, Target, originalWorn, packedBag))
                {
                    if (packedBag) { Outfit.BagConsent.Used(character, Target); }
                    CalledOff = Abandon = true;
                    return;
                }
                if (Purpose != ClothesPurpose.Peace && (!StillAssigned() || Pockets.ReservedForDuty(character, Target, ownWear: true)))
                {
                    CalledOff = Abandon = true;
                    return;
                }
                if (ConfirmChange != null && !ConfirmChange()) { CalledOff = Abandon = true; return; }
                Failure = Outfit.PutOn(character, Target, Slot, out Old);
                if (Failure == null)
                {
                    IsCompleted = true;
                    if (packedBag) { Outfit.BagConsent.Used(character, Target); }
                    Done?.Invoke(this);
                }
                else { Abandon = true; }
                return;
            }
            Walk(reach);
        }

        /// <summary>A player or a duty may have taken over the slot on the way to or from combat.</summary>
        private bool StillAssigned() =>
            character.Inventory?.GetItemInLimbSlot(Slot) == originalWorn &&
            (originalWorn == null || (!Tidy.IsGiven(originalWorn, character) && !Pockets.ReservedForDuty(character, originalWorn)));

        /// <summary>Take-off mode: at the cabinet, the worn item goes in (then the carried one goes on).</summary>
        private void ActTakeOff()
        {
            if (Into.Item == null || Into.Item.Removed || character.Inventory?.GetItemInLimbSlot(Slot) != Target)
            {
                Failure = Into.Item == null || Into.Item.Removed ? "櫃子不在了" : "身上已經沒穿";
                Abandon = true;
                return;
            }
            if (character.CanInteractWith(Into.Item, checkLinked: false))
            {
                RemoveSubObjective(ref goTo);
                if (!StillAssigned() || Into.Item.GetRootInventoryOwner() is Character ||
                    (ThenWear != null && (ThenWear.Removed || ThenWear.GetRootInventoryOwner() != character ||
                        Pockets.ReservedForDuty(character, ThenWear, ownWear: true))))
                {
                    CalledOff = Abandon = true;
                    return;
                }
                Failure = Outfit.TakeOffInto(character, Slot, Into.Inventory, out Old);
                if (Failure != null)
                {
                    Abandon = true;
                    return;
                }
                if (ThenWear != null && !ThenWear.Removed && ThenWear.GetRootInventoryOwner() == character) { Outfit.PutOn(character, ThenWear, Slot, out _); }
                IsCompleted = true;
                Done?.Invoke(this);
                return;
            }
            Walk(Into.Item);
        }

        /// <summary>
        /// 2.26.2: to the crewmate, then the swap; neither while one of them looks after somebody or drags him. Given up after 45 s, with
        /// nothing changed.
        /// </summary>
        private void ActExchange()
        {
            own ??= Slot == InvSlotType.Bag ? originalWorn : character.Inventory?.GetItemInLimbSlot(Slot);
            // A player is at the gear of one of them, or has just changed it: called off, nobody's fault (no reason, so the thing isn't set aside).
            if ((Armory.LeftBe(character) ?? Armory.LeftBe(With)) != null)
            {
                Abandon = true;
                return;
            }
            if (Outfit.WhyNoExchange(character, With, Slot, own, Target, packs: false) is string why)
            {
                Failure = why;
                Abandon = true;
                return;
            }
            TryAddSubObjective(ref reach,
                () => new AIObjectiveEscortReach(character, objectiveManager, With,
                    () => character.SelectedCharacter == null && With.SelectedCharacter == null && character.CanSeeTarget(With) &&
                        Microsoft.Xna.Framework.Vector2.DistanceSquared(character.WorldPosition, With.WorldPosition) < AIObjectiveHandOver.HandRange * AIObjectiveHandOver.HandRange,
                    () =>
                    {
                        if (ConfirmChange != null && !ConfirmChange()) { CalledOff = true; return false; }
                        return (Failure = Outfit.Exchange(character, With, Slot, Target, out Old)) == null;
                    },
                    45f, AIObjectiveHandOver.HandRange * 0.6f),
                onCompleted: () =>
                {
                    IsCompleted = true;
                    Done?.Invoke(this);
                },
                onAbandon: () =>
                {
                    if (!CalledOff) { Failure ??= $"沒碰到 {With.Name}"; }
                    Abandon = true;
                });
        }

        /// <summary>Walks to the item or cabinet (a few approaches at most).</summary>
        private void Walk(Item reach)
        {
            TryAddSubObjective(ref goTo,
                () =>
                {
                    approaches++;
                    return new AIObjectiveGoTo(reach, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                    {
                        SpeakIfFails = false
                    };
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    Failure = "走不到";
                    Abandon = true;
                });
            if (approaches > MaxApproaches)
            {
                Failure = "搆不到";
                Abandon = true;
            }
        }

        /// <summary>Forgets the walk (vanilla's reset).</summary>
        public override void Reset()
        {
            base.Reset();
            goTo = null;
            reach = null;
        }
    }
}
