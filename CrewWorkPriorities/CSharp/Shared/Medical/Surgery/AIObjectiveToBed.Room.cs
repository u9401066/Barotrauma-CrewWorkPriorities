// 2.22.6 K3 (SPEC-2.22.6 P3, §3.3 "Carry"). The stretcher's room mode of AIObjectiveToBed: AIObjectiveStretcher's steps moved
// here unchanged (grip, drag to a path node near the middle of the room, let go; at most MaxLostGrips 4 drops, 3 failed walks
// with 1.5 s between them, 6 s at the spot before a patient stuck in the doorway is left where they are if that is safe).
// The Identifier stays "cwp stretcher" in this mode (the crew list and the logs read it). No Surgery.Job: the bed mode's
// counters live there, the room mode's here, as the stretcher's did. One type for both modes: vanilla's AddObjective keeps one
// objective per type unless AllowMultipleInstances (AIObjectiveManager.cs :108-132, AIObjective.cs :34; Ref R78), one drag per bot.
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>The room mode of the drag (2.22.6 P3): a downed patient dragged into a room where they get treated sooner, then let go.</summary>
    internal sealed partial class AIObjectiveToBed
    {
        /// <summary>What the drag ends at.</summary>
        internal enum Modes
        {
            /// <summary>Next to a treatment bed (Surgery's transfer, the medic's rescue or a stretcher helper).</summary>
            Bed,
            /// <summary>Inside a room (the stretcher: to a busy medic, the medbay, or out of a room that is killing them).</summary>
            Room,
        }

        /// <summary>At the spot this long with the patient not through (stuck in a doorway): left there when it is safe.</summary>
        private const double ArrivedLimit = 6.0;

        /// <summary>Bed (the default) or Room.</summary>
        internal Modes Mode { get; } = Modes.Bed;
        /// <summary>The room mode's destination (null in bed mode).</summary>
        internal Hull Room { get; }
        /// <summary>A path node near the middle of the room: dragged there, the patient ends up inside, not in the doorway.</summary>
        private readonly ISpatialEntity deepPoint;
        /// <summary>The room mode's drops and failed walks (the bed mode keeps its own in the Surgery.Job).</summary>
        private int roomLostGrips, roomGoToFailures;
        /// <summary>When the room mode reached its spot holding the patient (NaN: not yet).</summary>
        private double arrivedAt = double.NaN;

        /// <summary>
        /// The room mode (the stretcher, 2.22.6 P3): drags <paramref name="patient"/> into <paramref name="room"/> at
        /// <paramref name="priority"/>, then lets go.
        /// </summary>
        public AIObjectiveToBed(Character character, AIObjectiveManager objectiveManager, Character patient, Hull room, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Patient = patient;
            this.priority = priority;
            keepHold = false;
            Mode = Modes.Room;
            Room = room;
            Identifier = "cwp stretcher".ToIdentifier();
            deepPoint = DeepPoint(room);
        }

        /// <summary>The path node nearest the middle of the room (the room itself when it has none). Once, at construction.</summary>
        private static ISpatialEntity DeepPoint(Hull room)
        {
            if (room == null) { return null; }
            WayPoint best = null;
            float bestD = float.MaxValue;
            foreach (var w in WayPoint.WayPointList)
            {
                if (w.CurrentHull != room || w.SpawnType != SpawnType.Path) { continue; }
                float d = Vector2.DistanceSquared(w.WorldPosition, room.WorldPosition);
                if (d < bestD) { (best, bestD) = (w, d); }
            }
            return best ?? (ISpatialEntity)room;
        }

        /// <summary>The stretcher's finish checks, from GetPriority (it is polled as a top-level objective).</summary>
        private void RoomChecks()
        {
            if (finished) { return; }
            if (Patient == null || Patient.Removed || Patient.IsDead || Room == null) { RoomFinish(false); }
            // Back on their feet, or someone else (the medic) took hold of them.
            else if (!Patient.IsIncapacitated) { RoomFinish(true); }
            else if (Patient.SelectedBy != null && Patient.SelectedBy != character) { RoomFinish(true); }
            // The medic got here: vanilla first aid won't touch a patient someone is holding.
            else if (Teamwork.BeingTreated(Patient, character, 300f)) { RoomFinish(true); }
            else if (!Teamwork.Safe(Room) && character.SelectedCharacter == Patient) { RoomFinish(false); }
        }

        /// <summary>The stretcher's step: grip, drag to the deep point, let go inside.</summary>
        private void RoomAct()
        {
            double now = Timing.TotalTime;
            bool holding = character.SelectedCharacter == Patient;
            if (wasHolding && !holding && ++roomLostGrips > MaxLostGrips)
            {
                RoomFinish(false);
                return;
            }
            wasHolding = holding;
            if (holding && Patient.CurrentHull == Room)
            {
                character.DeselectCharacter();
                Log.Line($"[CWP 協作] 傷患後送：{character.Name} 把 {Patient.Name} 拖到 {Room.DisplayName?.Value} 了", Color.LightGreen);
                RoomFinish(true);
                return;
            }
            if (holding && !double.IsNaN(arrivedAt) && now - arrivedAt > ArrivedLimit)
            {
                // At the spot but the patient won't come through (stuck in a doorway): where they are is fine if it's safe.
                RoomFinish(Teamwork.Safe(Patient.CurrentHull));
                return;
            }
            var target = holding ? deepPoint : Patient;
            if (goTo != null && goTo.Target != target) { RemoveSubObjective(ref goTo); }
            if (!holding && character.CanInteractWith(Patient))
            {
                RemoveSubObjective(ref goTo);
                character.SelectCharacter(Patient);
                wasHolding = true;
                return;
            }
            // R20 instance: this carry's next go-to
            if (now < nextGoTo) { return; }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f,
                    minimumCloseEnoughDistance: holding ? 120f : 90f)
                {
                    SpeakIfFails = false,
                    IsFollowOrder = !holding
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref goTo);
                    if (character.SelectedCharacter == Patient && double.IsNaN(arrivedAt)) { arrivedAt = Timing.TotalTime; }
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    nextGoTo = Timing.TotalTime + RetryDelay;
                    if (++roomGoToFailures >= MaxGoToFailures) { RoomFinish(false); }
                });
        }

        /// <summary>The stretcher lets go whenever it stops (on a ladder too, as it always did).</summary>
        private void RoomLetGo()
        {
            if (character.SelectedCharacter == Patient) { character.DeselectCharacter(); }
        }

        /// <summary>Pulled away (an order, a fight, diving gear): never walk off still dragging the patient.</summary>
        private void RoomDeselected()
        {
            RoomLetGo();
            arrivedAt = double.NaN;
        }

        /// <summary>The stretcher's end: let go; done when it arrived (or the patient no longer needs it), else abandoned.</summary>
        private void RoomFinish(bool arrived)
        {
            if (finished) { return; }
            finished = true;
            success = arrived;
            RoomLetGo();
            if (arrived) { IsCompleted = true; }
            else { Abandon = true; }
        }
    }
}
