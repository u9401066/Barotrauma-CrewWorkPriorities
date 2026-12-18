// 2.22.7 K2 (SPEC-2.22.7 §8 self-checks 執行器 (a)–(c), 雜務 (a), (b)). One accessor for the integrator's self-check line (it
// prints only when something is wrong): (a) nothing tracked outside the one trip table (a type of the former second table
// still in the assembly, or a wave-2 chore's live trip objective missing from the table); (b) no objective replaced by one
// of its type without a word (Executor.Trips.SilentReplaced: the no-silent-replace rule refuses or takes over openly); (c)
// this round's placing failures within last round's + 2; 雜務 (a) no legacy pick ran with <BoardFixes jobswave2> on; (b) a
// pinned job carried out only by its pinned bot. Board layer: names no feature. Allocates only when a check fails.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): the executor's and the chores' self-checks.</summary>
    internal static partial class BoardJobs
    {
        /// <summary>The wave-2 chores' trip objectives (BoardJobs.Carry) still to be checked against the trip table.</summary>
        private static readonly HashSet<AIObjective> carried = new HashSet<AIObjective>();
        /// <summary>The live ones of <see cref="carried"/> (reused by <see cref="SelfCheck"/>).</summary>
        private static readonly List<AIObjective> liveCarried = new List<AIObjective>();

        /// <summary>A chore's trip objective was registered in the trip table (from Carry).</summary>
        private static void NoteCarried(AIObjective objective)
        {
            if (carried.Count > 256) { carried.Clear(); }
            carried.Add(objective);
        }

        /// <summary>
        /// The self-check (once in a while, from the integrator's check): null when every check holds, else the failures in
        /// one zh-TW line ("[CWP 執行器] …｜[CWP 雜務] …").
        /// </summary>
        internal static string SelfCheck()
        {
            string outside = OutsideNow();
            string pin = PinBroken();
            bool replaced = Executor.Trips.SilentReplaced > 0;
            bool placing = !Executor.Trips.PlaceFailuresWithin();
            bool legacy = Wave2 && LegacyRuns > 0;
            if (outside == null && pin == null && !replaced && !placing && !legacy) { return null; }
            var parts = new List<string>();
            if (outside != null) { parts.Add($"[CWP 執行器] 有東西在唯一的行程表之外（{outside}）"); }
            if (replaced) { parts.Add($"[CWP 執行器] {Executor.Trips.SilentReplaced} 個目標被同類目標默默取代"); }
            if (placing) { parts.Add($"[CWP 執行器] 這一局放置失敗 {Executor.Trips.PlaceFailures} 次，比上一局按局長換算的 {Executor.Trips.PlaceFailuresBaseline():0.#} 次多超過 2 次"); }
            if (legacy) { parts.Add($"[CWP 雜務] <BoardFixes jobswave2> 開著，舊路徑還派了 {LegacyRuns} 次人"); }
            if (pin != null) { parts.Add($"[CWP 雜務] 只給自己的工作被別人拿走（{pin}）"); }
            return string.Join("｜", parts);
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

        /// <summary>Round start: the carried objectives are forgotten (from ResetLegacy).</summary>
        private static void ResetSelfCheck()
        {
            carried.Clear();
            liveCarried.Clear();
        }
    }
}
