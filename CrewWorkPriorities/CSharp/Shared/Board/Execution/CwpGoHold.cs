// contract 2.22.5 C0 (SPEC-2.22.5 §3.7 X1, §4.2). Owner after fan-out: K3 (it verifies the boilerplate below against
// AIObjectiveStandBy, AIObjectiveEscortReach and AIObjectiveTestGo, moves up only what is textually identical, and proves the
// move with inspect.ps1 compare). Behaviour-equal by design: no switch. C0: an abstract base nobody derives from yet.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The shared shape of "go to a spot, then hold there until released" (2.22.5 X1): one go-to sub-objective toward
    /// <see cref="Spot"/>, forgotten on a reset. Each objective keeps its own name, identifier, priority and spot rule.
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

        /// <summary>The hold is over (the objective completes); false by default.</summary>
        protected virtual bool Released() => false;

        /// <summary>Drops the running go-to (the spot changed, or arrived).</summary>
        protected void Retarget() => RemoveSubObjective(ref goTo);

        /// <summary>Vanilla's reset, then the go-to is forgotten.</summary>
        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
