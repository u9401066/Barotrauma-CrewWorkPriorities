using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>&lt;Profile&gt;: what a bot works on and in which order, what it carries, wears and fights with.</summary>
    internal sealed class Profile
    {
        public string Id;
        public List<TaskEntry> Tasks = new List<TaskEntry>();
        public List<CarryEntry> Carry = new List<CarryEntry>();
        public List<WearEntry> Wear = new List<WearEntry>();
        public ArmEntry Arm;
        /// <summary>Listed tasks followed by fallback tasks the profile does not already list.</summary>
        public List<TaskEntry> Effective = new List<TaskEntry>();
        public AIObjectiveIdle.BehaviorType? Idle;
        public string IdleRoom;
        public bool? IdleCleanup;
        public float? SelfCare;
        public bool? FirstAid;
        /// <summary>Share of the turret watch rotation (watch="1"; 0 = only when nobody else can), so jobs can stand more or fewer turns; null = inherited, else 1.</summary>
        public float? Watch;

        public TaskEntry Find(AIObjective objective, out int rank)
        {
            for (int i = 0; i < Effective.Count; i++)
            {
                if (Effective[i].Matches(objective))
                {
                    rank = i;
                    return Effective[i];
                }
            }
            rank = -1;
            return null;
        }

        public int ListedRank(TaskEntry entry) => Tasks.IndexOf(entry);
    }
}
