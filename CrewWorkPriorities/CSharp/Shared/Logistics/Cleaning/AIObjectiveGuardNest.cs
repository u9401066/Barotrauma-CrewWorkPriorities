// 2.23.0 K3 (SPEC-2.23.0 §3): covering the one who burns a nest. The fight itself is vanilla's combat (it outranks this job as
// soon as a pest attacks), a fire vanilla's fire fighting, which takes the extinguisher this bot brought.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Takes an extinguisher along when the crew may take one (one try, never a reason to stay away), goes to the vent's room
    /// and stands a few steps behind the burner, out of the flame, until the nest is gone and nothing burns.
    /// </summary>
    internal sealed class AIObjectiveGuardNest : AIObjective
    {
        /// <summary>Vanilla's name for the objective type.</summary>
        public override Identifier Identifier { get; set; } = "cwp guard nest".ToIdentifier();
        /// <summary>The nest may be across the dock.</summary>
        public override bool AllowInFriendlySubs => true;
        /// <summary>The extinguisher stays with the bot meanwhile.</summary>
        public override bool AllowAutomaticItemUnequipping => false;
        /// <summary>The burner waits for its cover.</summary>
        public override bool ForceRun => true;
        /// <summary>How far from the vent it waits for the burner, and how far behind the burner it stands (display units).</summary>
        private const float StandOff = 350f, Behind = 150f;

        private readonly Nests.Nest nest;
        private AIObjectiveGetItem getExtinguisher;
        private AIObjectiveGoTo walk;
        private bool asked;
        private int walks;

        /// <summary>The covering of <paramref name="nest"/>'s burner.</summary>
        public AIObjectiveGuardNest(Character character, AIObjectiveManager objectiveManager, Nests.Nest nest) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.nest = nest;
        }

        /// <summary>The trip table's priority; vanilla's disallow rule first.</summary>
        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            return Priority;
        }

        /// <summary>Done when the nest is gone and its room doesn't burn.</summary>
        public override bool CheckObjectiveState() => !nest.State.Infested && nest.Hull.FireSources.Count == 0;

        /// <summary>Runs inside vanilla's AI update: an error gives the job up instead of breaking the bot's update.</summary>
        public override void Act(float deltaTime)
        {
            try { Do(deltaTime); }
            catch (Exception e)
            {
                ModLog.Error(nameof(AIObjectiveGuardNest), e);
                Abandon = true;
            }
        }

        /// <summary>One frame: the extinguisher, the room, a place beside the burner.</summary>
        private void Do(float deltaTime)
        {
            if (!asked)
            {
                asked = true;
                if (character.Inventory.FindItemByTag(Tags.FireExtinguisher) == null &&
                    SupplySource.Pick(i => i.Condition > 0f && i.HasTag(Tags.FireExtinguisher), SupplyAsk.Delivery(character, DrawNeed.Restock), out _) is Item found &&
                    TakeGate.May(found, character, Nests.Tag))
                {
                    TryAddSubObjective(ref getExtinguisher, () => SupplySource.Fetch(character, found, objectiveManager),
                        onCompleted: () => RemoveSubObjective(ref getExtinguisher), onAbandon: () => RemoveSubObjective(ref getExtinguisher));
                    return;
                }
            }
            if (character.CurrentHull != nest.Hull)
            {
                if (walk == null && ++walks > 4)
                {
                    Abandon = true;
                    return;
                }
                TryAddSubObjective(ref walk, () => new AIObjectiveGoTo(nest.Hull, character, objectiveManager) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref walk),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref walk);
                        Abandon = true;
                    });
                return;
            }
            walks = 0;
            Stand(deltaTime);
        }

        /// <summary>
        /// Behind the burner, seen from the vent (the flame goes the other way), or away from the vent while the burner isn't
        /// there; still once it stands within a step of that.
        /// </summary>
        private void Stand(float deltaTime)
        {
            SteeringManager.Reset();
            float vent = nest.Vent.WorldPosition.X, me = character.WorldPosition.X;
            bool here = nest.Burner is Character b && b.CurrentHull == nest.Hull;
            float burner = here ? nest.Burner.WorldPosition.X : vent;
            float side = MathF.Abs(burner - vent) > 60f ? MathF.Sign(burner - vent) : me < vent ? -1f : 1f;
            var rect = nest.Hull.WorldRect;
            float spot = MathHelper.Clamp(burner + side * (here ? Behind : StandOff), rect.X + 60f, rect.Right - 60f);
            if (MathF.Abs(spot - me) > 60f) { SteeringManager.SteeringManual(deltaTime, new Vector2(MathF.Sign(spot - me), 0f)); }
        }

        /// <summary>Vanilla's reset: the steps start over.</summary>
        public override void Reset()
        {
            base.Reset();
            getExtinguisher = null;
            walk = null;
        }
    }
}
