using Barotrauma;
using Barotrauma.Items.Components;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Walks to the door's button (or the door itself) and presses it until the door is shut.</summary>
    internal sealed class AIObjectiveCloseDoor : AIObjective
    {
        private const int MaxPresses = 3;
        private const float PressInterval = 1.5f;
        private const int MaxApproaches = 3;

        public override Identifier Identifier { get; set; } = "cwp close door".ToIdentifier();
        public override bool ForceRun => true;
        // Act every frame while walking: press the button as soon as it's within reach, like a player.
        public override bool ConcurrentObjectives => true;

        public readonly Door Door;
        /// <summary>Why it was given up (null: it wasn't, or it's no longer needed).</summary>
        public string Failure { get; private set; }
        private readonly Hull dry;
        /// <summary>For other reasons than a flood (<see cref="Doorways"/>): whether it's still wanted, and how much.</summary>
        private readonly Func<bool> stillNeeded;
        private readonly Func<float> priority;
        private Item button;
        private AIObjectiveGoTo goTo;
        private int presses;
        private int approaches;
        private float pressTimer;

        public AIObjectiveCloseDoor(Character character, Door door, Hull dry, AIObjectiveManager objectiveManager,
            Func<bool> stillNeeded = null, Func<float> priority = null)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Door = door;
            this.dry = dry;
            this.stillNeeded = stillNeeded;
            this.priority = priority;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (Door.IsClosed)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else if (!Config.Enabled || !(stillNeeded?.Invoke() ?? (DamageControl.Active && DoorControl.NeedsClosing(Door, out _, out _))))
            {
                Priority = 0f;
                Abandon = true;
            }
            else
            {
                Priority = priority?.Invoke() ?? DoorControl.Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => Door.IsClosed;

        public override void Act(float deltaTime)
        {
            if (Door.Item.Removed || Door.IsBroken || Door.IsJammed || Door.IsStuck)
            {
                Fail("門壞了或卡死");
                return;
            }
            button ??= DoorControl.FindButton(Door, character, dry);
            if (button == null)
            {
                Fail("找不到按得到的開關");
                return;
            }
            if (character.CanInteractWith(button, checkLinked: false))
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                pressTimer -= deltaTime;
                if (pressTimer > 0f) { return; }
                // Someone in the doorway (or about to come through): wait, without using up the tries.
                if (Doorways.HoldOpen(Door, character, onPurpose: true) != null) { return; }
                // A button wired to set_state may only open the door.
                if (presses++ >= MaxPresses)
                {
                    Fail($"按了 {MaxPresses} 次都沒關上");
                    return;
                }
                pressTimer = PressInterval;
                Doorways.Press(button, character);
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
                onAbandon: () => Fail($"走不到 {button.Name}#{button.ID}（{Storage.HullName(button.CurrentHull)}）"));
            // Arrived but still out of reach (behind a wall, wrong level...).
            if (approaches > MaxApproaches) { Fail("走到了還是按不到"); }
        }

        private void Fail(string why)
        {
            Failure = why;
            Abandon = true;
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            button = null;
        }
    }
}
