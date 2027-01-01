// 2.22.7 (integrator, SPEC-2.22.7 §10.3): the live check groups 執行器 and 雜務 from K2's accessors (NOTES-K2 §1). Read-only;
// like every live check group only failures print.
namespace CrewWorkPriorities
{
    /// <summary>The live check of the one executor and the wave-2 chores (2.22.7, K2).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// 執行器: (a) nothing tracked outside the one trip table; (b) no objective replaced by one of its type without a word;
        /// (c) this round's placing failures at most last round's + 2.
        /// </summary>
        private static void ExecutorSmoke()
        {
            Check("執行器：入櫃、被接手、留在自己背包和落地分開判斷",
                Executor.Trips.Placed(false, false, true) && Executor.Trips.Placed(true, false, false)
                && !Executor.Trips.Placed(true, true, true) && !Executor.Trips.Placed(false, false, false));
            string outside = BoardJobs.OutsideNow();
            Check("執行器：只有一個行程表（Managed 已併入）", outside == null, outside ?? "");
            Check("執行器：沒有目標被同類目標默默取代", Executor.Trips.SilentReplaced == 0, $"{Executor.Trips.SilentReplaced} 個");
            Check("執行器：放置失敗沒有變多", Executor.Trips.PlaceFailuresWithin(),
                $"這一局 {Executor.Trips.PlaceFailures} 次，上一局按局長換算 {Executor.Trips.PlaceFailuresBaseline():0.#} 次");
        }

        /// <summary>雜務: (a) no feature picked its own bot with &lt;BoardFixes jobswave2&gt; on; (b) a pinned job is held only by its pinned bot.</summary>
        private static void ChoresSmoke()
        {
            Check("雜務：沒有功能自己挑人", !(BoardJobs.Wave2Switch && BoardJobs.LegacyRuns > 0), $"jobswave2 開著（工作板關或交給原版時也一樣），舊的挑人卻派了 {BoardJobs.LegacyRuns} 次人");
            string pin = BoardJobs.PinBroken();
            Check("雜務：只給自己的工作沒有被別人拿走", pin == null, pin ?? "");
        }
    }
}
