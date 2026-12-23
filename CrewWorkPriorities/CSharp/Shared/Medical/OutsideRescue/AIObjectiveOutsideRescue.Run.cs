// 2.22.6 K3 (SPEC-2.22.6 §3.6, design A7; switch <CareFixes outsideretry>). A rescue granted by the work board runs in "run
// mode": its failures are told to the outside rescue's run machine (OutsideRescue.Run.cs) instead of ending in the same
// go-to again. A way that fails (走不到身邊, 進不了船內, 拖不進房間) asks the run for another exit (Reroute); the run picks
// one (Escort.IsExit and AIObjectiveLeaveSub.SeaGap, ranked by HazardMap.AppraiseOutside, the failed exit excluded) or gives
// up with a line. The way after a retry is two legs: out by the chosen exit (AIObjectiveLeaveSub, its preferred exit) and
// then vanilla's go-to from outside (AIObjectiveGoTo with AllowGoingOutside, as the 2.22.5 approach); in, the go-to into the
// chosen exit room first, then on to the safe room (APPROX A53: vanilla's path finder enters a room by its
// own door). Which exit a vanilla path uses is read from its nodes (SteeringPath.Nodes, SteeringPath.HasOutdoorsNodes,
// WayPoint.CurrentHull: Barotrauma v1.15.40.0 SteeringPath.cs / WayPoint.cs, decompiled DedicatedServer 1.15.40.0, API use;
// Ref R77). Leaving and entering by the chosen exit: AIObjectiveGoTo.AllowGoingOutside (AIObjectiveGoTo.cs :109, :400, :686-690;
// Ref R76).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The outside rescue in run mode (2.22.6 §3.6): the board run's exit legs and what each failure was.</summary>
    internal sealed partial class AIObjectiveOutsideRescue
    {
        /// <summary>What kind of failure ended the rescue (the board run reads it: §3.6's events).</summary>
        internal enum FailKind : byte
        {
            /// <summary>Not failed.</summary>
            None,
            /// <summary>The way failed (the run's Blocked; in run mode only once no other way was left).</summary>
            Way,
            /// <summary>An enemy came within the abort gap (the run's Threat: back to waiting for cover).</summary>
            Threat,
            /// <summary>The run is lost: the suit, the tank, the air, the grip, no safe room, the time (the run's Lost).</summary>
            Lost,
            /// <summary>This rescuer can't (no suit to be had, hurt): another one may take the run on.</summary>
            Rescuer,
            /// <summary>The patient died or is gone.</summary>
            Patient,
        }

        /// <summary>The kind of the failure (None until it fails).</summary>
        internal FailKind Kind { get; private set; }

        /// <summary>The short cause a board run's give-up says (OutsideRescue.SayWhy key; null: by <see cref="Kind"/>; recheck 3, r3b-1).</summary>
        internal string FailWord { get; private set; }

        /// <summary>Granted by the work board with &lt;CareFixes outsideretry&gt; on: failures go to the run machine.</summary>
        internal bool RunMode { get; init; }

        /// <summary>The exit the next leg goes by (null: vanilla's own way); the run sets it on a retry.</summary>
        internal Hull Exit { get; set; }

        /// <summary>The run's failed exits (shared with the run; never gone through again).</summary>
        internal HashSet<Hull> Avoid { get; init; }

        /// <summary>
        /// The run's cover is out (2.22.6 review rescue-1: the water party's guard is outside or at an exit): the abort gap's
        /// Threat is not raised while it holds, as the run let the rescuer go out with the guard. Null: no cover.
        /// </summary>
        internal System.Func<bool> Covered { get; init; }

        /// <summary>The run's answer to a failed way: true when it found another exit (set in <see cref="Exit"/>).</summary>
        internal System.Func<AIObjectiveOutsideRescue, string, Hull, bool> Blocked { get; init; }

        /// <summary>The way-out leg after a retry.</summary>
        private AIObjectiveLeaveSub leave;
        /// <summary>The exit already gone out by, and the one already come in by (each leg once per exit).</summary>
        private Hull leftBy, cameBy;

        /// <summary>The pause after a failed walk is still on (the objective's own retry delay, RetryDelay; not a module timer).</summary>
        private bool Resting(double now) => now < nextGoTo;
        /// <summary>The room the rescuer was in at the last check (a change to or from the water is a passage).</summary>
        private Hull lastHull;
        /// <summary>The exit the current vanilla path leads through (null: none known).</summary>
        private Hull pathExit;
        /// <summary>The first check has run (<see cref="lastHull"/> is set).</summary>
        private bool tracked;
        /// <summary>
        /// A failed exit the rescuer was standing in when it failed (2.22.6 final review fresh-4: the inner route from it was
        /// shut): leaving it once for the water is the only way to another exit, not a reuse (null: none).
        /// </summary>
        private Hull standingIn;

        /// <summary>The rescuer is holding the patient now.</summary>
        internal bool Holding => character.SelectedCharacter == Patient;

        /// <summary>The rescuer (the run's lines name it).</summary>
        internal Character Rescuer => character;

        /// <summary>
        /// Every check (0.5 s, run mode): the exit the vanilla path leads through (the room on the inside of its step between a
        /// room and the water), and a passage through an exit this run had given up (self-check 出艙救援 (c)).
        /// </summary>
        private void TrackWay()
        {
            var hull = character.CurrentHull;
            // Gone on inward from it: a later passage through it is a reuse again.
            if (hull != null && hull != standingIn) { standingIn = null; }
            if (tracked && hull != lastHull && (hull == null) != (lastHull == null))
            {
                var passed = hull ?? lastHull;
                if (hull == null && passed == standingIn) { standingIn = null; }
                else if (Avoid != null && Avoid.Contains(passed)) { OutsideRescue.NoteReused(this, passed); }
            }
            tracked = true;
            lastHull = hull;
            var path = HumanAIController?.PathSteering?.CurrentPath;
            if (path == null || path.Unreachable || !path.HasOutdoorsNodes) { return; }
            var nodes = path.Nodes;
            for (int i = System.Math.Max(1, path.CurrentIndex); i < nodes.Count; i++)
            {
                var a = nodes[i - 1]?.CurrentHull;
                var b = nodes[i]?.CurrentHull;
                if ((a == null) == (b == null)) { continue; }
                var room = a ?? b;
                if (room != null && WorldState.IsCrewSub(room.Submarine) && Escort.IsExit(room)) { pathExit = room; }
                return;
            }
        }

        /// <summary>
        /// A failed way in run mode: the run picks another exit (true: go on by it) or gives up with its line (false: this
        /// fails too). <paramref name="wayOut"/> false: the room, not the exit, failed (none is excluded).
        /// </summary>
        private bool Reroute(string reason, bool wayOut = true, Hull failed = null)
        {
            if (wayOut) { failed ??= leave?.Exit ?? pathExit ?? Exit; }
            if (failed != null && character.CurrentHull == failed) { standingIn = failed; }
            bool next = Blocked != null && Blocked(this, reason, failed);
            if (!next)
            {
                Fail(reason, FailKind.Way);
                return false;
            }
            RemoveSubObjective(ref goTo);
            RemoveSubObjective(ref leave);
            pathExit = null;
            nextGoTo = GameClock.Now + RetryDelay;
            return true;
        }

        /// <summary>
        /// The way-out leg (aboard, an exit chosen by a retry, not gone out by yet): AIObjectiveLeaveSub with the exit preferred;
        /// it falling back on an exit the run gave up is a failed way. True: the leg is running (the go-to waits).
        /// </summary>
        private bool LeaveBy(double now)
        {
            var exit = Exit;
            // Clear of the hatch first, or the way to the patient leads back in through it.
            if (exit != null && leftBy != exit && leave != null && subObjectives.Contains(leave) && leave.Clearing) { return true; }
            if (exit == null || leftBy == exit || character.CurrentHull == null || !HomeScope.IsHome(character.Submarine))
            {
                RemoveSubObjective(ref leave);
                return false;
            }
            if (leave?.Exit is Hull other && other != exit && Avoid != null && Avoid.Contains(other))
            {
                Reroute($"{Storage.HullName(exit)} 出不去", failed: exit);
                return true;
            }
            if (goTo != null) { RemoveSubObjective(ref goTo); }
            if (Resting(now)) { return true; }
            TryAddSubObjective(ref leave,
                () => new AIObjectiveLeaveSub(character, objectiveManager, () => Patient.WorldPosition, () => Exit, $"出艙救 {Patient.Name}"),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref leave);
                    leftBy = exit;
                },
                onAbandon: () => Reroute($"{Storage.HullName(exit)} 出不去", failed: exit));
            return true;
        }

        /// <summary>
        /// The way-in leg (outside, holding the patient, an exit chosen by a retry, not come in by yet): the go-to into that exit
        /// room from the water. True: the leg is running (the go-to to the safe room waits).
        /// </summary>
        private bool EnterBy(double now)
        {
            var exit = Exit;
            if (exit == null || cameBy == exit || character.CurrentHull != null) { return false; }
            if (goTo != null && goTo.Target != exit) { RemoveSubObjective(ref goTo); }
            if (Resting(now)) { return true; }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(exit, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 150f)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    requiredCondition = () => character.CurrentHull == exit
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref goTo);
                    cameBy = exit;
                },
                onAbandon: () => Reroute($"從{Storage.HullName(exit)}進不去", failed: exit));
            return true;
        }
    }
}
