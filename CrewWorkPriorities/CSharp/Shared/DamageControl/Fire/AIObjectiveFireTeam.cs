// contract 2.22.8 C0 (SPEC-2.22.8 §3.1, §4.3); body K1. The FireTeam lease's executor: vanilla's extinguish objective on the
// leased hull with its own identifier (Labels.FireTeam, R21) and, from K1, a GetPriority override (0 and Abandon when not
// allowed, an active enemy in the hull, or FireSafety says no; else Bands.FireTeam; never vanilla's severe-far abandon).
// Act and CheckObjectiveState stay vanilla's, so FireSafety's ExtinguishActPrefix/Postfix keep running. C0: unused.
// Ref R100: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb), Barotrauma/BarotraumaShared/SharedSource/Characters/AI/Objectives/
// AIObjectiveExtinguishFire.cs :11 (Identifier), :23 (constructor), :29-37 (GetPriority, the active-enemy abandon) - derived
// (subclass; K1 overrides GetPriority).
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
    }
}
