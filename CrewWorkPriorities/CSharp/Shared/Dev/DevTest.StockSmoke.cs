// contract 2.22.1 (base commit). Owner after fan-out: P3 stock targets (fills the group; LiveCheck runs it as "庫存目標"). Smoke and edge
// checks on this round's real state, read-only, only failures print; no logic mirrored from the code under test.
namespace CrewWorkPriorities
{
    /// <summary>The live check's group "庫存目標" (2.22.1 母港自主, P3 stock targets).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// The group "庫存目標": the targets counted against a direct count, the life-critical reserve, a craft plan on loaded recipes, the decon bin designation; each P3 switch one line. Contract stub: no checks yet (LiveCheck lists the group as one without checks, "沒對象").
        /// </summary>
        private static void StockSmoke() { }
    }
}