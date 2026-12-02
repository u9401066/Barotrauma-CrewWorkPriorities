using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Getting one thing off the rock: cut (<see cref="AIObjectiveEscortMine"/>) or picked by hand.</summary>
    internal abstract class AIObjectiveGather : AIObjective
    {
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => true;

        public readonly Item Mineral;
        protected readonly LevelResource resource;
        protected bool finished;
        /// <summary>It came off by this bot's work (the player may have been quicker).</summary>
        public bool Ours { get; protected set; }

        protected AIObjectiveGather(Character character, AIObjectiveManager objectiveManager, Item mineral)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Mineral = mineral;
            resource = mineral?.GetComponent<LevelResource>();
        }

        internal static AIObjectiveGather Create(Character character, AIObjectiveManager manager, Item mineral, RepairTool tool) =>
            Gathering.ByHand(mineral) ? new AIObjectiveHandPick(character, manager, mineral) : new AIObjectiveEscortMine(character, manager, mineral, tool);

        public override float GetPriority()
        {
            Priority = finished ? 0f : AIObjectiveManager.LowestOrderPriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        /// <summary>No longer on the rock: done here, whoever got it off.</summary>
        protected bool Off()
        {
            if (Mineral != null && !Mineral.Removed && resource != null && resource.Attached) { return false; }
            if (Mineral == null || Mineral.Removed) { Finish(false, "不見了"); }
            else if (Mineral.GetRootInventoryOwner() is Character other && other != character) { Finish(false, $"{other.Name} 先採走了"); }
            else
            {
                Ours |= Mineral.GetRootInventoryOwner() == character;
                Finish(true, null);
            }
            return true;
        }

        protected void Finish(bool success, string reason)
        {
            if (finished) { return; }
            finished = true;
            if (success) { IsCompleted = true; }
            else
            {
                Abandon = true;
                Escort.Log(character, $"沒採到 {Mineral?.Name}：{reason}", Color.Orange);
            }
        }
    }
}
