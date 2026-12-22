// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §1.1, §2 C0 and K4.1; the scope proposal's WP-C): Neurotrauma's own data as the
// source of the surgical kit and the surgery tools, so CWP keeps no second copy. Signatures frozen at C0; owner after C0: K4,
// which fills KitTools (NT's ButtonDefinitions) and SurgeryTools (the "surgerytool" tag) and checks KitCarried against mod
// kits. K2 calls KitCarried (the surgeon's fetch), K3 asks Surgery.Keeps (which reads SurgeryTools) for the floor sweep.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>NtBridge's part for the surgical kit and the surgery tools (2.22.10.2 C0 contract, K4 fills).</summary>
    internal static partial class NtBridge
    {
        /// <summary>Neurotrauma's surgical kit identifier: what its own code asks the inventory for (FindItemByIdentifier).</summary>
        private static readonly Identifier SurgeryKitId = "surgerykit".ToIdentifier();

        /// <summary>The empty set the C0 stubs answer until K4 fills them.</summary>
        private static readonly HashSet<Identifier> none = new HashSet<Identifier>();

        /// <summary>
        /// The character carries a surgical kit the way Neurotrauma asks for one (Inventory.FindItemByIdentifier("surgerykit",
        /// recursive: true)), so a mod's kit that answers that call counts too (K4 checks Medkits Assorted's). False without one.
        /// </summary>
        public static bool KitCarried(Character c) => c?.Inventory?.FindItemByIdentifier(SurgeryKitId, recursive: true) != null;

        /// <summary>The tools a carried surgical kit stands in for (Neurotrauma's ButtonDefinitions). C0 stub: empty until K4.</summary>
        public static IReadOnlyCollection<Identifier> KitTools => none;

        /// <summary>The items Neurotrauma tags "surgerytool" (any mod's that follow it). C0 stub: empty until K4.</summary>
        public static IReadOnlyCollection<Identifier> SurgeryTools => none;
    }
}
