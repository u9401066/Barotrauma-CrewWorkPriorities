using System;

namespace CrewWorkPriorities
{
    /// <summary>What a lone rescuer doing CPR does about a life-saver it doesn't carry (2.21.0 g2, <see cref="Resuscitation.FetchPlan"/>).</summary>
    internal enum CprFetch
    {
        /// <summary>Something that beats CPR is at hand (on the rescuer or the downed patient): vanilla gives it.</summary>
        AtHand,
        /// <summary>A crewmate brings it while the rescuer stays at CPR.</summary>
        Runner,
        /// <summary>The rescuer goes for it itself (close enough, nobody to send, or nobody answered the call): CPR stops for the trip.</summary>
        SelfFetch,
        /// <summary>The rescuer stays at CPR and calls for someone to bring it (a player or a bot freed later).</summary>
        CallAndCpr,
        /// <summary>Nothing life-saving can be had: CPR only (never a walk for a bandage while the heart is stopped).</summary>
        CprOnly,
    }

    /// <summary>
    /// The CPR runner's rules (2.21.0 g2), on plain numbers. Vanilla's rescue isn't concurrent: the moment it fetches
    /// something (AIObjectiveRescue.GiveTreatment's get-item) nothing else of the rescue runs, so a lone rescuer stopped CPR
    /// for the whole walk to the cabinet and back. Now the one at the patient stays at CPR whenever someone else can bring
    /// the life-saver about as fast, calls for it when the walk is long, and only goes itself when that is quick, nobody
    /// is there, or nobody answered within &lt;Resuscitation callwait&gt;.
    /// </summary>
    internal static partial class Resuscitation
    {
        /// <summary>A runner is worth it while its trip is at most this many times the rescuer's own …</summary>
        internal const float RunnerFactor = 1.5f;
        /// <summary>… plus this many seconds (the rescuer would stop CPR for its own trip).</summary>
        internal const float RunnerSlack = 5f;

        /// <summary>
        /// What to do (pure): <paramref name="ownTrip"/> the rescuer's walk to the life-saver and back to the patient in
        /// seconds (+infinity: it can't get one), <paramref name="runnerTrip"/> the best runner's walk to it and on to the
        /// rescuer (+infinity: nobody), <paramref name="runnerKnown"/> a runner is already on its way, <paramref name="alone"/>
        /// nobody else at home could answer a call (no crewmate able to move, no player), <paramref name="heldFor"/> seconds
        /// since the rescuer started waiting at CPR for it, <paramref name="fetchWithin"/> and <paramref name="callWait"/> the
        /// settings. A runner on its way is kept until it is overdue (twice its trip plus the call's wait); so is waiting for
        /// runners that never arrive (each run asked for failed): overdue, the rescuer goes itself when it can.
        /// </summary>
        internal static CprFetch FetchPlan(float ownTrip, float runnerTrip, bool runnerKnown, bool alone, float heldFor, float fetchWithin, float callWait)
        {
            bool canOwn = !float.IsInfinity(ownTrip) && !float.IsNaN(ownTrip);
            bool canRun = !float.IsInfinity(runnerTrip) && !float.IsNaN(runnerTrip);
            float overdue = (canRun ? 2f * runnerTrip : 0f) + callWait;
            if (runnerKnown)
            {
                if (heldFor <= overdue || !canOwn) { return CprFetch.Runner; }
                return CprFetch.SelfFetch;
            }
            if (!canOwn && !canRun) { return CprFetch.CprOnly; }
            if (canRun && (!canOwn || runnerTrip <= RunnerFactor * ownTrip + RunnerSlack)) { return canOwn && heldFor > overdue ? CprFetch.SelfFetch : CprFetch.Runner; }
            if (!canOwn) { return CprFetch.CallAndCpr; }
            if (ownTrip <= fetchWithin || alone || heldFor >= callWait) { return CprFetch.SelfFetch; }
            return CprFetch.CallAndCpr;
        }

        /// <summary>The plan's words for the log.</summary>
        internal static string FetchText(CprFetch plan) => plan switch
        {
            CprFetch.AtHand => "身上就有",
            CprFetch.Runner => "留下 CPR、請人送來",
            CprFetch.SelfFetch => "自己去拿",
            CprFetch.CallAndCpr => "先 CPR、呼叫有人送來",
            _ => "只做 CPR",
        };

        /// <summary>
        /// The score a life-saver needs on vanilla's list so that vanilla gives it rather than keep doing CPR while the
        /// patient's oxygen is below zero (pure). Vanilla compares the list's value times the affliction's own suitability
        /// for the item against −oxygen × 100 (AIObjectiveRescue.GiveTreatment): the value is raised to just above that,
        /// divided by the best suitability the item has for one of the life's afflictions when that is below 1
        /// (<paramref name="suitability"/>; 0 or less: the plain −oxygen × 100 + 1, as FirstAidRules.CriticalTreatmentPostfix
        /// does for oxygen treatments), and never below −oxygen × 100 + 1 on the list itself.
        /// </summary>
        internal static float BeatsCpr(float value, float oxygen, float suitability)
        {
            if (oxygen >= 0f || value <= 0f) { return value; }
            float cpr = -oxygen * 100f + 1f;
            // Above CPR on the list too (vanilla's fetch compares the list's value alone).
            float needed = suitability > 0f ? Math.Max(cpr, cpr / suitability) : cpr;
            return Math.Max(value, needed);
        }
    }
}
