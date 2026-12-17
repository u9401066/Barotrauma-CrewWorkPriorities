// contract 2.22.1 (base commit). Owner after fan-out: P4 station (fills the group; LiveCheck runs it as "哨站"). Smoke and edge
// checks on this round's real state, read-only, only failures print; no logic mirrored from the code under test.
namespace CrewWorkPriorities
{
    /// <summary>The live check's group "哨站" (2.22.1 母港自主, P4 station).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// The group "哨站": the station's machines and spares, the surplus rule, the cleanup filter, the home domain's stages, the docked summary; each P4 switch one line. Contract stub: no checks yet (LiveCheck lists the group as one without checks, "沒對象").
        /// </summary>
        private static void HarborSmoke() { }
    }
}