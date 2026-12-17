// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills the group; LiveCheck runs it as "玩家要求"). Smoke and edge
// checks on this round's real state, read-only, only failures print; no logic mirrored from the code under test.
namespace CrewWorkPriorities
{
    /// <summary>The live check's group "玩家要求" (2.22.1 母港自主, P2 player requests).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// The group "玩家要求": the chat grammar and the item match on this round's prefabs (zh-TW, English, identifier), the take gate on real items, the fabricator seen; each P2 switch one line. Contract stub: no checks yet (LiveCheck lists the group as one without checks, "沒對象").
        /// </summary>
        private static void RequestSmoke() { }
    }
}