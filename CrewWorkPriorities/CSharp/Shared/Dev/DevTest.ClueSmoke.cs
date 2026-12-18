// contract 2.22.5 C0 (SPEC-2.22.5 §10.3). Owner after fan-out: K4. Called by LiveCheck's group "查看" (DevTest.LiveCheck.cs,
// integrator). Smoke and edge checks on this round's real state, read-only, only failures print; empty at C0 (shows 沒對象).
namespace CrewWorkPriorities
{
    /// <summary>The live check's group "查看" (2.22.5, K4): clue machine and survey jobs, suit stow, readiness (§4-§6).</summary>
    internal static partial class DevTest
    {
        /// <summary>The group "查看": filled by K4 (C0: no checks yet, so the group reports 沒對象).</summary>
        private static void ClueSmoke()
        {
        }
    }
}
