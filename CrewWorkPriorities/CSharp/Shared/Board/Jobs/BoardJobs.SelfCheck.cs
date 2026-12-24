// 2.22.7 K2 (SPEC-2.22.7 §8, self-check 執行器 (a)): nothing tracked outside the one trip table (a type of the former second
// table still in the assembly, or a wave-2 chore's live trip objective missing from the table). The live check groups 執行器 and
// 雜務 (DevTest.Wave2Smoke) ask it and the other four questions one by one. Board layer: names no feature.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): the chores' trips against the one trip table.</summary>
    internal static partial class BoardJobs
    {
        /// <summary>The wave-2 chores' trip objectives (BoardJobs.Carry) still to be checked against the trip table.</summary>
        private static HashSet<AIObjective> carried => Mine.carried;
        /// <summary>The live ones of <see cref="carried"/> (reused by <see cref="OutsideNow"/>).</summary>
        private static readonly List<AIObjective> liveCarried = new List<AIObjective>();

        /// <summary>A chore's trip objective was registered in the trip table (from Carry).</summary>
        private static void NoteCarried(AIObjective objective)
        {
            if (carried.Count > 256) { carried.Clear(); }
            carried.Add(objective);
        }

        /// <summary>
        /// Self-check 執行器 (a) alone (the integrator's live check group): null when every live chore trip objective is in the
        /// one trip table and no type of the former second table is left, else what is outside it.
        /// </summary>
        internal static string OutsideNow()
        {
            liveCarried.Clear();
            carried.RemoveWhere(o => o == null || o.Abandon || o.IsCompleted || !Actuator.Owns(o));
            liveCarried.AddRange(carried);
            return Executor.Trips.OutsideTable(liveCarried);
        }
    }
}
