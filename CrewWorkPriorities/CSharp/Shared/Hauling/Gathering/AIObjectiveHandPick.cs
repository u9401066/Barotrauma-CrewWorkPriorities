using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A plant: up to it, then vanilla's own timed pick (it breaks off when the aim key is held or the bot drifts out of
    /// reach). It ends up in a slot or the bag.
    /// </summary>
    internal sealed class AIObjectiveHandPick : AIObjectiveGather
    {
        private const float TimeLimit = 60f;
        private const float CloseUp = 250f;
        private const float ReachTime = 10f;
        private const float RetryTime = 1f;
        private const int MaxTries = 4;

        public override Identifier Identifier { get; set; } = "cwp hand pick".ToIdentifier();

        private AIObjectiveGoTo goTo;
        private float elapsed, outOfReach, retry;
        private int tries;

        public AIObjectiveHandPick(Character character, AIObjectiveManager objectiveManager, Item mineral)
            : base(character, objectiveManager, mineral) { }

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            if (Off())
            {
                Pack();
                return;
            }
            if ((elapsed += deltaTime) > TimeLimit)
            {
                Finish(false, "超時");
                return;
            }
            Vector2 to = Mineral.WorldPosition - character.WorldPosition;
            if (character.PickingItem == Mineral)
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                return;
            }
            if (to.LengthSquared() > CloseUp * CloseUp)
            {
                bool open = character.CurrentHull == null;
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(Mineral, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: CloseUp * 0.6f)
                    {
                        AllowGoingOutside = true,
                        SpeakIfFails = false,
                        DebugLogWhenFails = false,
                        UsePathingOutside = !open
                    },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Finish(false, "游不過去"));
                return;
            }
            RemoveSubObjective(ref goTo);
            if (!character.CanInteractWith(Mineral))
            {
                if ((outOfReach += deltaTime) > ReachTime)
                {
                    Finish(false, $"伸手碰不到（離 {to.Length() / 100f:0.0} 公尺）");
                    return;
                }
                if (to.LengthSquared() > 1f) { SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(to)); }
                return;
            }
            SteeringManager.Reset();
            if ((retry -= deltaTime) > 0f) { return; }
            if (++tries > MaxTries)
            {
                Finish(false, $"徒手採了 {MaxTries} 次都沒採下來");
                return;
            }
            retry = RetryTime;
            Mineral.TryInteract(character, ignoreRequiredItems: false, forceSelectKey: true);
        }

        /// <summary>Out of the hands again (vanilla puts it there when it thinks it should be equipped).</summary>
        private void Pack()
        {
            if (IsCompleted && character.HeldItems.Contains(Mineral) && !character.TryPutItemInAnySlot(Mineral)) { Pockets.TryPack(character, Mineral); }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
