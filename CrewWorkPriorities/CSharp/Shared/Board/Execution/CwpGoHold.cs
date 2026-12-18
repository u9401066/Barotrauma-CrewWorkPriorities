// contract 2.22.5 C0 (SPEC-2.22.5 §3.7 X1, §4.2). 2.22.5 K3: what AIObjectiveStandBy, AIObjectiveEscortReach and
// AIObjectiveTestGo have in common, read side by side and moved up only where it is the same in all three: the go-to field,
// the constructor's AbandonWhenCannotCompleteSubObjectives = false, "done" as one condition (CheckObjectiveState, here
// Released), the TryAddSubObjective(ref goTo, ...) boilerplate with the go-to dropped when it ends, and stopping at the spot.
// Not moved: the reset that forgets the go-to (StandBy and EscortReach have it, TestGo doesn't: with it TestGo would start
// its walk one frame sooner after a re-selection), KeepDivingGearOn (TestGo leaves vanilla's), each go-to's settings.
// Behaviour-equal by design (no switch), checked with inspect.ps1 compare and tools/inspect/renames-2.22.5.txt.
// Ref R62 — official source FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb13), derived: AIObjective.cs:506-546 (TryAddSubObjective);
// AIObjectiveGoTo.cs:517-521 with :810-826 (2.22.5 review wraps-1: a repeating go-to does fire Completed, through Act's
// IsDoneFollowing → OnCompleted once it is close enough and sees the target; only CheckObjectiveState :960-982 never
// completes it). So the completion handler is each objective's own: StandBy and EscortReach drop the go-to (as before),
// TestGo registers none and keeps its go-to holding the bot at the spot (as in 2.22.4).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The shared shape of "go to a spot, then hold there until released" (2.22.5 X1): one go-to sub-objective toward
    /// <see cref="Spot"/>, dropped when it ends, and done when <see cref="Released"/>. Each objective keeps its own name,
    /// identifier, priority and spot rule.
    /// </summary>
    internal abstract class CwpGoHold : AIObjective
    {
        /// <summary>The go-to toward the spot (null: none running).</summary>
        protected AIObjectiveGoTo goTo;

        /// <summary>Builds the objective (AbandonWhenCannotCompleteSubObjectives off, as all three set it).</summary>
        protected CwpGoHold(Character character, AIObjectiveManager objectiveManager, float priorityModifier)
            : base(character, objectiveManager, priorityModifier)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        /// <summary>Where to go and hold (null: nowhere now).</summary>
        protected abstract ISpatialEntity Spot();

        /// <summary>The hold is over (the objective completes); false by default (held until it is taken away).</summary>
        protected virtual bool Released() => false;

        /// <summary>Vanilla's completion test is the release (one rule per objective, in <see cref="Released"/>).</summary>
        public sealed override bool CheckObjectiveState() => Released();

        /// <summary>
        /// Adds (or keeps) the go-to <paramref name="make"/> builds toward the spot. When it completes <paramref name="onCompleted"/>
        /// runs as given (null: no handler; vanilla then keeps the go-to); when it is abandoned it is dropped, or
        /// <paramref name="onAbandon"/> runs instead (it drops it itself).
        /// </summary>
        protected void GoToward(Func<AIObjectiveGoTo> make, Action onAbandon = null, Action onCompleted = null) =>
            TryAddSubObjective(ref goTo, make, onCompleted: onCompleted, onAbandon: onAbandon ?? new Action(Retarget));

        /// <summary>Holds where it is: the go-to dropped and the steering reset.</summary>
        protected void StopHere()
        {
            Retarget();
            SteeringManager.Reset();
        }

        /// <summary>Drops the running go-to (the spot changed, or arrived).</summary>
        protected void Retarget() => RemoveSubObjective(ref goTo);
    }
}
