using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Vanilla's repair of one device, on any sub (vanilla only allows ours and friendly ones).</summary>
    internal sealed class AIObjectiveSiteRepair : AIObjectiveRepairItem
    {
        public override bool AllowInAnySub => true;

        public AIObjectiveSiteRepair(Character character, Item item, AIObjectiveManager objectiveManager)
            : base(character, item, objectiveManager, 1f, isPriority: true) { }
    }
}
