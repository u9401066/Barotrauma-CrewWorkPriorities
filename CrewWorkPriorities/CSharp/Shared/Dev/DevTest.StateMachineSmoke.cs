// contract 2.22.4 C0 (SPEC-2.22.4 §10.3; the spec's DevTest.MachineSmoke, renamed: UpkeepSmoke has a MachineSmoke). Owner
// after fan-out: K2. Called by LiveCheck's group "狀態機" (DevTest.LiveCheck.cs, integrator). Smoke and edge checks on this
// round's real state, read-only, only failures print. C0: empty (the group reports 沒對象 until K2 writes it).
namespace CrewWorkPriorities
{
    /// <summary>The live check's group "狀態機" (2.22.4, K2).</summary>
    internal static partial class DevTest
    {
        /// <summary>The group "狀態機" (§10.3): the catalog's specs valid; a crew machine per managed bot; a lease mirror per live lease in step with it; no overdue run unreported; the monotone rule; Combat only with combat or boarders. C0: nothing checked.</summary>
        private static void StateMachineSmoke()
        {
        }
    }
}
