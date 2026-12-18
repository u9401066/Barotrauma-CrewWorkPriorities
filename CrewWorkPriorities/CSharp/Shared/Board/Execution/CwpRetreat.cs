// contract 2.22.5 C0 (SPEC-2.22.5 §3.7 X1, §4.2). Owner after fan-out: K3 (it verifies the boilerplate below against
// AIObjectiveLeaveFire, LeaveBlast, LeaveHazard and AirPocket, moves up only what is textually identical in all four, and
// proves the move with inspect.ps1 compare). Behaviour-equal by design: no switch. C0: an abstract base nobody derives from
// yet (no behaviour); the go-to boilerplate is copied from Exploration/Hazards/AIObjectiveLeaveHazard.cs.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The shared shape of CWP's retreats (2.22.5 X1): go to a safer place with one go-to sub-objective, keep the diving gear
    /// on, and forget the go-to on a reset. Each retreat keeps its own name, identifier, priority and destination rule.
    /// </summary>
    internal abstract class CwpRetreat : AIObjective
    {
        /// <summary>The go-to toward the destination (null: none running).</summary>
        protected AIObjectiveGoTo goTo;

        /// <summary>Builds the retreat (AbandonWhenCannotCompleteSubObjectives off, as every retreat sets it).</summary>
        protected CwpRetreat(Character character, AIObjectiveManager objectiveManager, float priorityModifier)
            : base(character, objectiveManager, priorityModifier)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        /// <summary>Retreats keep the suit on (every one of the four sets it).</summary>
        public override bool KeepDivingGearOn => true;

        /// <summary>Where to retreat to now (null: nowhere yet).</summary>
        protected abstract ISpatialEntity Destination();

        /// <summary>How close counts as arrived (LeaveHazard: 40 px).</summary>
        protected virtual float CloseEnough => 40f;

        /// <summary>Whether the go-to may fetch diving gear on the way (LeaveHazard: no).</summary>
        protected virtual bool GetDivingGear => false;

        /// <summary>Adds (or keeps) the go-to toward <paramref name="target"/>; it is removed when it completes or is abandoned.</summary>
        protected void GoToward(ISpatialEntity target)
        {
            if (target == null) { return; }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: GetDivingGear, priorityModifier: 1f, minimumCloseEnoughDistance: CloseEnough)
                {
                    SpeakIfFails = false,
                    DebugLogWhenFails = false
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () => RemoveSubObjective(ref goTo));
        }

        /// <summary>Drops the running go-to (the destination changed).</summary>
        protected void Retarget() => RemoveSubObjective(ref goTo);

        /// <summary>Vanilla's reset, then the go-to is forgotten.</summary>
        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
