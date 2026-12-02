using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Gets a blood analyser (at least half charged), walks up to a crewmate and uses it on them, like a player does
    /// from the health screen; <see cref="BloodTypes"/> remembers the result. Done once their type is known.
    /// </summary>
    internal sealed class AIObjectiveBloodTest : AIObjective
    {
        private static readonly Identifier Analyser = "bloodanalyzer".ToIdentifier();
        private const float Reach = 120f;

        public override Identifier Identifier { get; set; } = "cwp blood test".ToIdentifier();
        public readonly Character Target;
        public string Failure { get; private set; }
        private readonly float priority;
        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;

        public AIObjectiveBloodTest(Character character, AIObjectiveManager manager, Character target, float priority) : base(character, manager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Target = target;
            this.priority = priority;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (CheckObjectiveState())
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else { Priority = Config.Enabled ? priority : 0f; }
            return Priority;
        }

        public override bool CheckObjectiveState() => Failure != null || Target == null || Target.Removed || Target.IsDead || BloodTypes.Known(Target) != null;

        public override void Act(float deltaTime)
        {
            var analyser = character.Inventory?.FindItem(i => i.Prefab.Identifier == Analyser && i.ConditionPercentage >= 50f, recursive: true);
            if (analyser == null)
            {
                TryAddSubObjective(ref getItem, () => new AIObjectiveGetItem(character, Analyser, objectiveManager, equip: true),
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => Fail("拿不到能用的血液分析儀"));
                return;
            }
            if (character.CurrentHull != Target.CurrentHull || Microsoft.Xna.Framework.Vector2.Distance(character.WorldPosition, Target.WorldPosition) > Reach)
            {
                TryAddSubObjective(ref goTo, () => new AIObjectiveGoTo(Target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Fail($"走不到 {Target.Name} 身邊"));
                return;
            }
            var torso = Target.AnimController?.GetLimb(LimbType.Torso) ?? Target.AnimController?.MainLimb;
            analyser.ApplyTreatment(character, Target, torso);
            if (BloodTypes.Known(Target) == null) { Fail("分析儀沒有結果"); }
        }

        private void Fail(string why)
        {
            Failure ??= why;
            IsCompleted = true;
        }
    }
}
