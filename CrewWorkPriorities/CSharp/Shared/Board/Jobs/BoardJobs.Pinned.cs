// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, §4.2): pinned self-work (Tidy's own pockets, Recharge of the wearer's own gear,
// Sidearm, CombatGear's own armour). Complete in C0; the packages call it when they build their offers.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (§3.7): a board job only one bot may take; the board still decides when (that bot's higher work wins).</summary>
    internal static partial class BoardJobs
    {
        /// <summary>
        /// Pins the job's offer to <paramref name="bot"/> (WorkOffer.PinnedTo: the clearing skips every other bot, a mind can't
        /// decline it, the backlog doesn't call for hands). A null bot or a player leaves it open (players are never assigned).
        /// Returns the job.
        /// </summary>
        public static BoardJob Pinned(BoardJob job, Character bot)
        {
            if (job == null || bot == null || bot.IsPlayer) { return job; }
            job.Offer = job.Offer.WithPinnedTo(bot.ID);
            return job;
        }
    }
}
