// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §4 acceptance): the cwp_board check group's entry point, registered in
// DevTest.LiveCheck.cs at C0. Owner after C0: K4, which fills it with checks that can fail (never a restatement of the code).
namespace CrewWorkPriorities
{
    /// <summary>2.22.10.2 C0: the self-check entry point K4 fills.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// NT 契約 (SPEC K4.2): every operation tool carries Neurotrauma's surgerytool tag; every affliction id in medical.xml exists (flags Neurotrauma's own broken ids such as the AED's tachycardia); the kit's tools come from its ButtonDefinitions. C0: no checks yet (the group reports nothing to check).
        /// </summary>
        private static void NtDataSmoke()
        {
        }
    }
}
