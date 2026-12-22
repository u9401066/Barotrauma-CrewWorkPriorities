// contract 2.23.0 (C0). Owner after fan-out: K4 (the body). The signature is frozen: K3 (cleaning) and K4 (hauling) call it.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Idle people of our own station lending a hand with a station chore (2.23.0): one objective for one dweller who has no
    /// workstation and is idling, below every order and emergency of theirs, withdrawn at any alert. They never touch the
    /// sub, a player's things, medicine or weapons.
    /// </summary>
    internal static class StationHands
    {
        /// <summary>
        /// Offers one chore near <paramref name="near"/>; true: a dweller took it. <paramref name="tag"/> names the chore (one
        /// dweller per tag). Until K4's body: nobody takes anything.
        /// </summary>
        internal static bool Offer(string tag, Func<Character, AIObjectiveManager, AIObjective> make, Func<Character, bool> ok, Hull near) => false;
    }
}
