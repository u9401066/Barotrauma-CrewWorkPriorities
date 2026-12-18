using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Where the reactor warden is in its stretch.</summary>
    internal enum FuelWatchState
    {
        /// <summary>The next rod is still to be picked up (into the pocket).</summary>
        Stage,
        /// <summary>Nearby: it does leash-checked work or idles in the reactor's room (priority 15).</summary>
        Near,
        /// <summary>Called back: on its way, fetching a reserved rod first (59.7).</summary>
        Recall,
        /// <summary>At the reactor with the next rod in hand, waiting for the swap point (59.7).</summary>
        Hold,
        /// <summary>Swapped; the reactor fuel decides: the next leftover (back to <see cref="Stage"/>) or done.</summary>
        Swapped,
    }

    /// <summary>
    /// The reactor warden's objective (2.21.0, IMPL 5.5), bound to its Fuel lease: its own priority is 15 and the work
    /// board's executor sets the band (15 near, 59.7 once recalled). It picks up the staged rod, stays near (vanilla's loops
    /// can't pick a target beyond the leash; idle, it stands in the reactor's room), goes back when the reactor fuel recalls
    /// it, holds at the reactor and swaps in one frame (<see cref="AIObjectiveSwapRod.Exchange"/>) when the rod has the swap
    /// seconds left at the burn read every frame. Taken away while at the reactor with the next rod in hand and the rod too
    /// short for a relief to arrive, it swaps early first (<see cref="OnDeselected"/>). It never re-sorts the bot's list and
    /// abandons itself when no live lease of a kind that is on holds it.
    /// </summary>
    internal sealed class AIObjectiveFuelWatch : AIObjective
    {
        /// <summary>Its own priority (the executor's band applies on top).</summary>
        public const float NearPriority = 15f;
        /// <summary>The band once recalled: above the battle posts and fire teams (59.4), below orders.</summary>
        public const float RecallPriority = Bands.FuelRecall;

        public override Identifier Identifier { get; set; } = "cwp fuel watch".ToIdentifier();
        public override bool AllowInAnySub => true;

        /// <summary>Where it is (2.22.5: written through <see cref="State"/>'s setter only).</summary>
        private FuelWatchState state = FuelWatchState.Stage;

        /// <summary>
        /// Where it is. 2.22.5: a change is also told to the read-only warden mirror (&lt;MachineFixes mirrors&gt;;
        /// Board/Machines/Mirrors: a problem line only when its table doesn't allow the move; nothing here changes).
        /// Writing the same state again is nothing, as before.
        /// </summary>
        public FuelWatchState State
        {
            get => state;
            private set
            {
                if (state == value) { return; }
                state = value;
                Mirrors.Warden(character.ID, character.Name, (WardenStep)value, Timing.TotalTime, this);
            }
        }
        /// <summary>The next rod (set by the reactor fuel every second).</summary>
        public Item Rod;
        /// <summary>The failure of no way to the reactor (the warden hands the reactor back at once: ReactorFuel.Failed).</summary>
        public const string NoWay = "走不到反應爐";
        /// <summary>The next rod is reserved in a cabinet: fetched only on the recall.</summary>
        public bool InCabinet;
        /// <summary>The rod that comes out (the critical one).</summary>
        public Item Worn;
        /// <summary>Seconds left at the burn now when it swaps.</summary>
        public float SwapAt = 1f;
        /// <summary>Recalled by the reactor fuel (sticky there).</summary>
        public bool Recall;
        /// <summary>The expected burn, points a second (for the early swap on leaving).</summary>
        public float ExpectedBurn;
        /// <summary>A relief would need this many seconds to get here: leaving with less on the rod, it swaps first.</summary>
        public float ReliefSeconds = float.PositiveInfinity;
        /// <summary>A player at the controls handled the rods lately: it leaves the swap to them (said by the reactor fuel).</summary>
        public Func<bool> PlayerHandles;
        /// <summary>It waited for the player at the swap point (once per swap).</summary>
        public bool HandedOff;
        /// <summary>The last swap: game time (NaN: none yet), what came out at how much and how many seconds left, early and why.</summary>
        public double SwappedAt = double.NaN;
        public float PulledPercent, PulledSeconds;
        public Item Loaded, Pulled;
        public bool Early;
        public string EarlyWhy, Failure;
        /// <summary>What came out (to be put away by the reactor fuel).</summary>
        public readonly List<Item> TakenOut = new List<Item>();

        private readonly Item reactorItem;
        private readonly Reactor reactor;
        private readonly ItemContainer container;
        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;

        /// <summary>Builds the objective for one reactor.</summary>
        public AIObjectiveFuelWatch(Character character, AIObjectiveManager manager, Item reactorItem, Reactor reactor, ItemContainer container)
            : base(character, manager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.reactorItem = reactorItem;
            this.reactor = reactor;
            this.container = container;
        }

        /// <summary>The reactor it minds.</summary>
        public Item ReactorItem => reactorItem;

        /// <summary>Recalled, holding or swapping: the executor's 59.7 band.</summary>
        public bool Urgent => Recall || State == FuelWatchState.Recall || State == FuelWatchState.Hold;

        /// <summary>The next rod is in its pocket.</summary>
        public bool HasRod => Rod != null && !Rod.Removed && Rod.GetRootInventoryOwner() == character;

        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); return Priority; }
            Priority = NearPriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => IsCompleted;

        /// <summary>Runs inside vanilla's AI update every frame: a failure abandons the objective (the lease's presence ends it) instead of breaking the bot's update.</summary>
        public override void Act(float deltaTime)
        {
            try { Step(); }
            catch (Exception e)
            {
                Abandon = true;
                ModLog.Error("AIObjectiveFuelWatch.Act", e);
            }
        }

        /// <summary>One frame of the stretch (see the class summary).</summary>
        private void Step()
        {
            if (!ReactorFuel.Bound(this)) { Abandon = true; return; }
            if (reactorItem.Removed || reactorItem.Condition <= 0f) { Abandon = true; return; }
            // Parked (a reflex, an order, more urgent work came first): the lease waits; nothing to do here.
            if (ReactorFuel.ParkedFor(this) || State == FuelWatchState.Swapped)
            {
                if (character.CanInteractWith(reactorItem, checkLinked: false)) { SteeringManager.Reset(); }
                return;
            }
            // The next rod into the pocket: at once when it isn't reserved in a cabinet, on the recall when it is.
            if (Rod != null && !HasRod && (!InCabinet || Recall))
            {
                if (Rod.Removed || Rod.GetRootInventoryOwner() is Character || container.Inventory.Contains(Rod)) { SteeringManager.Reset(); return; }
                TryAddSubObjective(ref getItem,
                    () => new AIObjectiveGetItem(character, Rod, objectiveManager, equip: false)
                    {
                        MustBeSpecificItem = true,
                        AllowStealing = false,
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => { RemoveSubObjective(ref getItem); Failure = "拿不到下一根燃料棒"; });
                return;
            }
            if (!Recall)
            {
                State = Rod != null && !HasRod && !InCabinet ? FuelWatchState.Stage : FuelWatchState.Near;
                // Idle: stand in the reactor's room.
                if (character.CurrentHull != reactorItem.CurrentHull) { GoToReactor(); }
                else
                {
                    RemoveSubObjective(ref goTo);
                    SteeringManager.Reset();
                }
                return;
            }
            if (!character.CanInteractWith(reactorItem, checkLinked: false))
            {
                State = FuelWatchState.Recall;
                GoToReactor();
                return;
            }
            RemoveSubObjective(ref goTo);
            State = FuelWatchState.Hold;
            SteeringManager.Reset();
            if (!HasRod || Worn == null || Worn.Removed || !container.Inventory.Contains(Worn)) { return; }
            // The burn read every frame (not at 1 Hz): the swap comes at about SwapAt seconds left.
            float burn = FuelClock.BurnNow(ReactorFuel.Exempt(reactorItem) ? 0f : reactor.FissionRate, ReactorFuel.Consumption(reactor));
            if (!FuelClock.SwapNow(Worn.Condition, burn, SwapAt)) { return; }
            if (PlayerHandles?.Invoke() == true)
            {
                HandedOff = true;
                return;
            }
            DoSwap(early: false, why: null);
        }

        /// <summary>Walks to the reactor (finding diving gear on the way if needed).</summary>
        private void GoToReactor() =>
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(reactorItem, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 50f) { SpeakIfFails = false },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () => { RemoveSubObjective(ref goTo); Failure = NoWay; });

        /// <summary>
        /// Leaving early (danger, an order, a life, the lease ending): standing at the reactor with the next rod in hand, swaps
        /// now; false when it can't (not there, no rod, nothing to take out).
        /// </summary>
        public bool SwapEarly(string why)
        {
            if (State == FuelWatchState.Swapped || !HasRod || Worn == null || Worn.Removed || !container.Inventory.Contains(Worn)) { return false; }
            if (!character.CanInteractWith(reactorItem, checkLinked: false)) { return false; }
            return DoSwap(early: true, why: why);
        }

        /// <summary>The one-frame swap; the reactor fuel reads the result at its next tick.</summary>
        private bool DoSwap(bool early, string why)
        {
            float burn = FuelClock.BurnNow(ReactorFuel.Exempt(reactorItem) ? 0f : reactor.FissionRate, ReactorFuel.Consumption(reactor));
            float percent = Worn.ConditionPercentage;
            float seconds = Worn.Condition <= 0f ? 0f : FuelClock.Seconds(Worn.Condition, burn);
            var worn = Worn;
            var rod = Rod;
            string failed = AIObjectiveSwapRod.Exchange(character, container, rod, worn, TakenOut, out _);
            if (failed != null)
            {
                Failure = failed;
                return false;
            }
            PulledPercent = percent;
            PulledSeconds = seconds;
            Pulled = worn;
            Loaded = rod;
            Early = early;
            EarlyWhy = why;
            SwappedAt = Timing.TotalTime;
            Rod = null;
            Worn = null;
            Recall = false;
            HandedOff = false;
            State = FuelWatchState.Swapped;
            return true;
        }

        /// <summary>The reactor fuel staged the next rod (a leftover chain): back to picking it up.</summary>
        public void Restage()
        {
            State = FuelWatchState.Stage;
            Failure = null;
        }

        /// <summary>
        /// Vanilla calls this when the bot's current objective changes: called away (an order, a reflex, or vanilla's
        /// find-safety, a fight or anything else at or above the recall band: ReactorFuel.CalledAway), at the reactor with a
        /// fuller rod in hand and the rod shorter than a relief's walk plus the margin, the swap happens first. Other work
        /// the warden does inside its leash is no reason (the recall brings it back for the swap at the right time).
        /// </summary>
        public override void OnDeselected()
        {
            base.OnDeselected();
            try
            {
                if (Worn == null || Rod == null || !ReactorFuel.Bound(this) || !ReactorFuel.CalledAway(character)) { return; }
                if (Rod.Condition <= Worn.Condition) { return; }
                float left = ExpectedBurn > 0f ? Worn.Condition / ExpectedBurn : float.PositiveInfinity;
                if (left < ReliefSeconds) { SwapEarly("被叫去做別的"); }
            }
            catch (Exception e) { ModLog.Error("AIObjectiveFuelWatch.OnDeselected", e); }
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            goTo = null;
        }
    }
}
