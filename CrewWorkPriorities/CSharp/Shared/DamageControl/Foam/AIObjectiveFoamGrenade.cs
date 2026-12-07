using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Fetches a foam grenade if needed, walks to the breach, arms the grenade and drops it.</summary>
    internal sealed class AIObjectiveFoamGrenade : AIObjective
    {
        private const int MaxApproaches = 5;

        public override Identifier Identifier { get; set; } = "cwp foam grenade".ToIdentifier();
        public override bool ForceRun => true;
        // Act every frame while walking: drop the grenade as soon as the bot is close enough.
        public override bool ConcurrentObjectives => true;

        public Gap Target { get; private set; }
        /// <summary>Where the cluster is; the target moves to another breach there if it gets sealed first.</summary>
        public readonly Vector2 Center;
        public bool Armed { get; private set; }
        public Vector2 DropPosition { get; private set; }
        /// <summary>Kept up to date by <see cref="FoamGrenades.Update"/>: enough breaches left around the target.</summary>
        public bool Worthwhile = true;
        /// <summary>For one breach no welder reaches (<see cref="WeldReach"/>), not a cluster.</summary>
        public bool Single;
        private AIObjectiveGetItem getGrenade;
        private AIObjectiveGoTo goTo;
        private int approaches;

        public AIObjectiveFoamGrenade(Character character, Gap target, AIObjectiveManager objectiveManager)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Target = target;
            Center = target.WorldPosition;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (Armed)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else if (!Config.Enabled || !FoamGrenades.Settings.Enabled || DamageControl.Level < 2 || !Worthwhile)
            {
                Priority = 0f;
                Abandon = true;
            }
            else
            {
                Priority = FoamGrenades.Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => Armed;

        public override void Act(float deltaTime)
        {
            if (character.Inventory == null)
            {
                Abandon = true;
                return;
            }
            if (Target.Removed || !ShipFacts.IsBreach(Target))
            {
                // The one breach it was for got sealed (the water came, someone reached it): the grenade is kept.
                if (Single)
                {
                    Abandon = true;
                    return;
                }
                var next = FoamGrenades.NearestBreach(Center);
                if (next == null)
                {
                    Abandon = true;
                    return;
                }
                Target = next;
                RemoveSubObjective(ref goTo);
            }
            var grenade = character.Inventory.FindItem(FoamGrenades.FreshGrenade, true);
            if (grenade == null)
            {
                RemoveSubObjective(ref goTo);
                TryAddSubObjective(ref getGrenade,
                    () => new AIObjectiveGetItem(character, FoamGrenades.Settings.Items, objectiveManager, equip: true, checkInventory: true)
                    {
                        ItemFilter = FoamGrenades.FreshGrenade,
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref getGrenade),
                    onAbandon: () => Abandon = true);
                return;
            }
            RemoveSubObjective(ref getGrenade);
            if (character.CurrentHull != null && FoamGrenades.InDropRange(character.WorldPosition, Target.WorldPosition, Target.linkedTo.Contains(character.CurrentHull)))
            {
                RemoveSubObjective(ref goTo);
                // The grenade's own fuse (OnUse arms it, ~3 s): no aiming or throwing needed.
                grenade.Use(deltaTime, character);
                if (grenade.Condition >= grenade.MaxCondition - 0.5f)
                {
                    // Didn't arm (a modded grenade that only goes off when thrown): leave it be.
                    Abandon = true;
                    return;
                }
                grenade.Drop(character, true, true);
                DropPosition = grenade.WorldPosition;
                Armed = true;
                DebugConsole.NewMessage($"[CWP] {character.Name} 在 {FoamGrenades.Name(Target)} 丟下泡沫手榴彈", Color.LightGreen);
                return;
            }
            TryAddSubObjective(ref goTo,
                () =>
                {
                    approaches++;
                    return new AIObjectiveGoTo(Target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f,
                        minimumCloseEnoughDistance: FoamGrenades.DropRange * 0.6f)
                    {
                        SpeakIfFails = false
                    };
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () => Abandon = true);
            if (approaches > MaxApproaches) { Abandon = true; }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            getGrenade = null;
        }
    }
}
