// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §4 acceptance): the cwp_board check group's entry point, registered in
// DevTest.LiveCheck.cs at C0. Owner after C0: K2, which fills it with checks that can fail (never a restatement of the code).
namespace CrewWorkPriorities
{
    /// <summary>2.22.10.2 C0: the self-check entry point K2 fills.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// 手術 (SPEC K2, §4): NtBridge.KitCarried for surgerykit and a mod kit that answers the same call (only when loaded); urgentonly drops the non-urgent rows of a down patient's plan; the fetched item is the picked one. C0: no checks yet (the group reports nothing to check).
        /// </summary>
        private static void SurgerySupplySmoke()
        {
        }
    }
}
