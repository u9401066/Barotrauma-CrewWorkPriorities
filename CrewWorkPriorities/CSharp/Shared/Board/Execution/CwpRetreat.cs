// contract 2.22.5 C0 (SPEC-2.22.5 §3.7 X1, §4.2). 2.22.5 K3: what the four retreats (AIObjectiveLeaveFire, LeaveBlast,
// LeaveHazard, AirPocket) have in common, read side by side and moved up only where it is the same in all four: the go-to
// field, the constructor's AbandonWhenCannotCompleteSubObjectives = false, KeepDivingGearOn => true, dropping the go-to when
// the destination changed, stopping where it is (go-to dropped, steering reset) and the TryAddSubObjective(ref goTo, ...)
// boilerplate. What differs stays in each class: name, identifier, priority, ForceRun / AllowInAnySub / AllowInFriendlySubs /
// IgnoreUnsafeHulls, the destination rule, arrival and abandon handling, and the reset (LeaveFire, LeaveHazard and AirPocket
// forget the go-to there, LeaveBlast doesn't: with the C0 base's reset LeaveBlast would start its go-to one frame sooner after
// a re-selection, so the reset was not moved up). Behaviour-equal by design (no switch), checked with inspect.ps1 compare and
// tools/inspect/renames-2.22.5.txt (CHANGELOG 2.22.5, For developers).
// Ref R62 — official source FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb13), derived: AIObjectiveGoTo.cs:209 (the constructor's
// defaults: repeat false, getDivingGearIfNeeded true, priorityModifier 1, minimumCloseEnoughDistance 0) and :61-62
// (SpeakIfFails, DebugLogWhenFails default true), so a retreat that never set them gets the same go-to from NewGoTo;
// AIObjective.cs:506-546 (TryAddSubObjective builds the go-to only when none is kept, and forgets one that left the list) and
// :575 (Reset clears the sub-objectives). Non-goal (SPEC-2.22.5 D-5.11, docs/REFERENCES.md R57): ComeAboard/GoAboard are not
// retreats on vanilla's AIObjectiveReturn (AIObjectiveReturn.cs:9, :38 MaxFailedAttemptsBeforeAllowingOtherSubs, :52, the
// unstuck swim :239-242 make it a different, life-saving behaviour); the 2.22.10 path-model sweep decides that.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The shared shape of CWP's retreats (2.22.5 X1): go to a safer place with one go-to sub-objective, dropped when the
    /// destination changes, and keep the diving gear on. Each retreat keeps its own name, identifier, priority, destination
    /// rule and reset.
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

        /// <summary>Where the retreat heads for now (a room or a spot; null: nowhere to walk to, or along the floor).</summary>
        protected abstract ISpatialEntity Destination();

        /// <summary>How close counts as arrived, px (0: vanilla's own; LeaveHazard: 40).</summary>
        protected virtual float CloseEnough => 0f;

        /// <summary>Whether the go-to may fetch diving gear on the way (no retreat lets it).</summary>
        protected virtual bool GetDivingGear => false;

        /// <summary>Vanilla's debug line when the go-to fails (its default, on; LeaveHazard turns it off).</summary>
        protected virtual bool LogFails => true;

        /// <summary>A new go-to toward <paramref name="target"/>: once (no repeat), not said aloud when it fails, with the settings above.</summary>
        protected virtual AIObjectiveGoTo NewGoTo(ISpatialEntity target) =>
            new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: GetDivingGear, priorityModifier: 1f, minimumCloseEnoughDistance: CloseEnough)
            {
                SpeakIfFails = false,
                DebugLogWhenFails = LogFails
            };

        /// <summary>
        /// Adds (or keeps) the go-to toward <paramref name="target"/>. When it completes or is abandoned it is dropped, or
        /// <paramref name="onCompleted"/> / <paramref name="onAbandon"/> run instead (they drop it themselves).
        /// </summary>
        protected void GoToward(ISpatialEntity target, Action onAbandon = null, Action onCompleted = null)
        {
            if (target == null) { return; }
            TryAddSubObjective(ref goTo, () => NewGoTo(target), onCompleted: onCompleted ?? new Action(Retarget), onAbandon: onAbandon ?? new Action(Retarget));
        }

        /// <summary>The destination is no longer <paramref name="previous"/>: the running go-to is dropped (the next one heads for the new one).</summary>
        protected void Follow(ISpatialEntity previous)
        {
            if (Destination() != previous) { Retarget(); }
        }

        /// <summary>Stays where it is: the go-to dropped and the steering reset (left alone it drifts with whatever vanilla's idle wants).</summary>
        protected void StopHere()
        {
            Retarget();
            SteeringManager.Reset();
        }

        /// <summary>Drops the running go-to (the destination changed, or the retreat steers by itself).</summary>
        protected void Retarget() => RemoveSubObjective(ref goTo);
    }
}
