// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §1.5, §2 K5.4): the outpost's medical clinic as the game knows it (vanilla MedicalClinic
// and AfflictionPrefab data, any clinic mod; never by mod name). Signature frozen at C0; owner after C0: K5, which adds the
// advice under <CareFixes clinic> (who, what, roughly the clinic's price by the game's own calculation; bots never spend money)
// and fills Queued. K2's operation planning asks Queued before it starts a long non-urgent procedure. C0 body: nothing queued.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The outpost clinic (2.22.10.2 C0 contract, K5 fills).</summary>
    internal static class OutpostClinic
    {
        /// <summary>
        /// The player has queued or paid this affliction of <paramref name="patient"/> at the outpost's clinic (when the game
        /// shows it): no long non-urgent surgery on it then. C0: never.
        /// </summary>
        internal static bool Queued(Character patient, Identifier affliction) => false;
    }
}
