// contract 2.22.8 C0 (SPEC-2.22.8 §3.1, §4.3); body K1. The FireTeam lease's executor: vanilla's extinguish objective on the
// leased hull with its own identifier (Labels.FireTeam, R21) and a GetPriority override (0 and Abandon when not allowed or an
// active enemy is in the hull, vanilla's own test; 0 while FireSafety says this hand must not fight it, so the actuation's
// Abort ends the lease with the reason; else the fire team's priority; never vanilla's severe-far abandon: the board priced
// the walk and FireSafety's verdicts are the safety rule, D-8.3). Act and CheckObjectiveState stay vanilla's, so FireSafety's
// ExtinguishActPrefix/Postfix keep running.
// Ref R100: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb), Barotrauma/BarotraumaShared/SharedSource/Characters/AI/Objectives/
// AIObjectiveExtinguishFire.cs :11 (Identifier), :23 (constructor), :29-37 (GetPriority, the active-enemy abandon) - derived
// (subclass). Ref R103: the same file :29-76 (GetPriority: IsAllowed → HandleDisallowed :31-35; the enemy rule :36-43; the
// severe-far abandon :62-72, left out) - derived (the override keeps :31-43 and replaces the rest).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K1): one FireTeam hand's objective, vanilla's extinguish objective on the leased hull.</summary>
    internal sealed class AIObjectiveFireTeam : AIObjectiveExtinguishFire
    {
        /// <summary>The crew-list and log identifier (Labels.FireTeam; vanilla's is "extinguish fire").</summary>
        public override Identifier Identifier { get; set; } = Labels.FireTeam;

        /// <summary>The leased hull (vanilla keeps its own copy private).</summary>
        internal readonly Hull Target;

        /// <summary>An objective on <paramref name="target"/> for <paramref name="character"/>.</summary>
        public AIObjectiveFireTeam(Character character, Hull target, AIObjectiveManager manager, float priorityModifier = 1f)
            : base(character, target, manager, priorityModifier)
        {
            Target = target;
        }

        /// <summary>
        /// Vanilla's first two rules (not allowed: HandleDisallowed; an active enemy in the hull without a fire-fighting order:
        /// 0 and Abandon), then 0 while FireSafety says this hand may not fight the room (the actuation's Abort ends the lease
        /// with the reason), else the fire team's priority (<see cref="FireFighting.Priority"/>, the runtime of Bands.FireTeam).
        /// </summary>
        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (Target == null || Target.Removed)
            {
                Priority = 0f;
                Abandon = true;
                return Priority;
            }
            if (!objectiveManager.HasOrder<AIObjectiveExtinguishFires>() && EnemyIn(Target))
            {
                Priority = 0f;
                Abandon = true;
                return Priority;
            }
            Priority = FireSafety.Fightable(character, Target, out _) ? FireFighting.Priority : 0f;
            return Priority;
        }

        /// <summary>Vanilla's test (:37): an active character in the hull that isn't friendly to this bot (no LINQ).</summary>
        private bool EnemyIn(Hull hull)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.CurrentHull == hull && !Sides.Friendly(character, c) && HumanAIController.IsActive(c)) { return true; }
            }
            return false;
        }
    }
}
