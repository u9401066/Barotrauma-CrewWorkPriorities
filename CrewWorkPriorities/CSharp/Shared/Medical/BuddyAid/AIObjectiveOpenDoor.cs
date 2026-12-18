using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Walks to the door's button on the far side from a stuck crewmate and presses it until the door opens.</summary>
    internal sealed class AIObjectiveOpenDoor : AIObjective
    {
        private const int MaxPresses = 3;
        private const float PressInterval = 1.5f;
        private const int MaxApproaches = 3;
        private const float TimeLimit = 60f;

        public override Identifier Identifier { get; set; } = "cwp open door".ToIdentifier();
        public override bool ForceRun => true;
        public override bool ConcurrentObjectives => true;

        public readonly Door Door;
        public readonly Character Stuck;
        public readonly Hull Side;
        public readonly float HelpPriority;
        /// <summary>No reachable button, or pressing it left the door shut.</summary>
        public bool PressFailed { get; private set; }
        /// <summary>No longer wanted: the crewmate moved on, or opening it now would flood a drier room.</summary>
        public bool Moot { get; private set; }
        private readonly double started = Timing.TotalTime;
        private Item button;
        private AIObjectiveGoTo goTo;
        private int presses;
        private int approaches;
        private float pressTimer;
        private float elapsed;

        public AIObjectiveOpenDoor(Character character, AIObjectiveManager objectiveManager, Door door, Character stuck, Hull side, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Door = door;
            Stuck = stuck;
            Side = side;
            HelpPriority = priority;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (Door.CanBeTraversed)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else if (!Config.Enabled || !BuddyAid.Settings.Enabled || Stuck.Removed || Stuck.IsDead || Door.Item.Removed)
            {
                Priority = 0f;
                Abandon = true;
            }
            else if (Vector2.DistanceSquared(Stuck.WorldPosition, Door.Item.WorldPosition) > BuddyAid.StuckRange * BuddyAid.StuckRange ||
                !SelfRescue.SafeToOpen(Door, SelfRescue.OutOfAir(Stuck)))
            {
                Moot = true;
                Priority = 0f;
                Abandon = true;
            }
            else if (Timing.TotalTime - started > TimeLimit * 2f)
            {
                Priority = 0f;
                Abandon = true;
            }
            else
            {
                Priority = Abandon ? 0f : HelpPriority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => Door.CanBeTraversed;

        public override void Act(float deltaTime)
        {
            if (Door.Item.Removed || Door.CanBeTraversed) { return; }
            if ((elapsed += deltaTime) > TimeLimit)
            {
                PressFailed = presses > 0;
                Abandon = true;
                return;
            }
            button ??= DoorControl.FindButton(Door, character, Side);
            if (button == null)
            {
                // No button the helper may use (an ID-locked door): cut only for a crewmate stuck outside.
                PressFailed = Stuck.CurrentHull == null;
                Abandon = true;
                return;
            }
            if (character.CanInteractWith(button, checkLinked: false))
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                pressTimer -= deltaTime;
                // Still swinging open from the last press: pressing a toggle again would shut it.
                if (pressTimer > 0f || Door.IsOpen) { return; }
                if (presses++ >= MaxPresses)
                {
                    PressFailed = true;
                    Abandon = true;
                    return;
                }
                pressTimer = PressInterval;
                DoorGate.Press(button, character, DoorWriter.Legacy);
                return;
            }
            TryAddSubObjective(ref goTo,
                () =>
                {
                    approaches++;
                    return new AIObjectiveGoTo(button, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                    {
                        SpeakIfFails = false
                    };
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    PressFailed = true;
                    Abandon = true;
                });
            if (approaches > MaxApproaches)
            {
                PressFailed = true;
                Abandon = true;
            }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            button = null;
        }
    }
}
