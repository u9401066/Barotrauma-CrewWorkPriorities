// contract 2.22.3 C0 (SPEC-2.22.3 §4.6, §8.3). Owner after C0: K3. Called by LiveCheck's group "撤離" (DevTest.LiveCheck.cs,
// integrator). Smoke and edge checks on this round's real state, read-only, only failures print; no logic mirrored from the
// code under test. C0 stub: checks nothing (the group counts as 沒對象).
namespace CrewWorkPriorities
{
    /// <summary>The live check's group "撤離" (2.22.3, K3).</summary>
    internal static partial class DevTest
    {
        /// <summary>The group "撤離": every EvacDue bot's plan and route, the pressure door jobs' recount, no held-open door with a close job, the Life lease (§8.3). C0 stub.</summary>
        private static void EvacSmoke()
        {
        }
    }
}
