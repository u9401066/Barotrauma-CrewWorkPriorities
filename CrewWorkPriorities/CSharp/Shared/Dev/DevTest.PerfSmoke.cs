// contract 2.22.4 C0 (SPEC-2.22.4 §10.3). Owner after fan-out: K1. Called by LiveCheck's group "效能" (DevTest.LiveCheck.cs,
// integrator). Smoke and edge checks on this round's real state, read-only, only failures print. C0: empty (the group reports
// 沒對象 until K1 writes it).
namespace CrewWorkPriorities
{
    /// <summary>The live check's group "效能" (2.22.4, K1).</summary>
    internal static partial class DevTest
    {
        /// <summary>The group "效能" (§10.3): 8/8 phases ran within the last 2 s; no lazy run while the driver is alive; the sliced item scan against a direct count; the frame mark against the top-level slots. C0: nothing checked.</summary>
        private static void PerfSmoke()
        {
        }
    }
}
