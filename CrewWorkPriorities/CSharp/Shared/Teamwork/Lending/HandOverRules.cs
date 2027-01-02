using System;

namespace CrewWorkPriorities
{
    /// <summary>The checks shared by the offer, the physical handover and the receipt.</summary>
    internal static class HandOverRules
    {
        /// <summary>Control of either body may have changed while the courier was walking.</summary>
        internal static bool Pair(bool sameTeam, bool giverBot, bool receiverBot, bool playerExpected, bool playerNow) =>
            sameTeam && giverBot && (playerExpected ? playerNow : receiverBot && !playerNow);

        /// <summary>A working spare stays with the giver. A specific CPR drug can travel to the patient.</summary>
        internal static bool Retains(int need, int readyAfter, bool life, bool medicine) =>
            readyAfter >= need || (life && medicine);

        /// <summary>Only urgent aid or a hand-carried item can use completely empty hands.</summary>
        internal static bool Hands(bool urgent, bool handsOnly, bool free, bool player) =>
            (urgent || handsOnly) && free && !player;

        /// <summary>Set the guard before the inventory hooks run. Inspect the actual recipient even after reported success.</summary>
        internal static bool Once(ref bool started, Func<bool> put, Func<bool> received)
        {
            if (started) { return false; }
            started = true;
            return put() && received();
        }

        internal enum Result { Complete, Restored, Incomplete }

        /// <summary>A half swap or unverified change is rolled back before control leaves this call.</summary>
        internal static Result Exchange(Func<bool> apply, Func<bool> installed, Func<bool> restore)
        {
            bool done = false, restored = false;
            try { done = apply() && installed(); }
            finally { if (!done) { restored = restore(); } }
            return done ? Result.Complete : restored ? Result.Restored : Result.Incomplete;
        }
    }
}
