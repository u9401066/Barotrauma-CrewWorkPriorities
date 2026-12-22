// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §2 C0, K2.2, K2.5, K3.2, K5.3): what the operation tells the others. Signatures frozen
// at C0; owner after C0: K2 (this file is also where K2 moves the surgeon's supply code: Surgery.Operating.cs and
// Surgery.Operate.cs are near 400 lines). Callers: HandsOn by the Treat offer, the care plan, the CPR watch, BeingTreated and
// the 手術 (b) check (wired at C0); Keeps by K3's floor sweep and cleanup filters; MissingFor by K5's surgical crafting.
// C0 bodies are behaviour-equal to 2.22.10.1 (HandsOn is AtWork; nothing kept, nothing missing).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The operation's answers to the other packages (2.22.10.2 C0 contract, K2 fills).</summary>
    internal static partial class Surgery
    {
        /// <summary>
        /// The operation's hands are at the patient now (cutting, closing, dosing at the table), not away fetching tools: the
        /// Treat offer, the care plan's Treat step, the CPR watch's "nobody at CPR" and BeingTreated ask this (SPEC K2.5).
        /// <see cref="AtWork"/> itself stays as it is (holdround's Worker reads it). C0: <see cref="AtWork"/>.
        /// </summary>
        internal static bool HandsOn(Character p) => AtWork(p);

        /// <summary>
        /// A surgery tool (NtBridge.SurgeryTools) no cleanup may take now: it lies in the room of an operation under way or
        /// within reach of its surgeon, or a live operation plans it (SPEC K3.2; FloorSweep, vanilla's cleanup filter and the
        /// carry ledger's return ask). C0: none.
        /// </summary>
        internal static bool Keeps(Item item) => false;

        /// <summary>
        /// The items whose lack stopped <paramref name="p"/>'s operation at its last gate (none at all aboard on either side,
        /// not "on the other side"), into <paramref name="into"/> (cleared first); the count. K5's surgical crafting reads it
        /// (SPEC K5.3). C0: none.
        /// </summary>
        internal static int MissingFor(Character p, List<Identifier> into)
        {
            into?.Clear();
            return 0;
        }
    }
}
