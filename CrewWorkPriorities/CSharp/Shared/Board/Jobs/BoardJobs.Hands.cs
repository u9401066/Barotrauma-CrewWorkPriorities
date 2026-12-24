// 2.26.2 (play 12-24: the crew was swamped, the station's nine people stood idle): a station job is one offer with two pools of
// hands. The job says how a resident does it (HandPart), with the same objective the crew's bot gets; StationHands
// (Logistics/HomeLoop) picks who by the same appraisal. While a resident has it, it is off the board. Board names no feature:
// App/Wiring connects HandTakes.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>2.26.2: how a resident of our own station does a job of the board (null on a job: the crew's alone).</summary>
    internal sealed class HandPart
    {
        /// <summary>The job as it stands is a resident's at all: asked once a look, before anybody is appraised (null: always).</summary>
        public Func<bool> Open;
        /// <summary>One resident's appraisal: may he, and in how many seconds (as a bot's; infeasible: not this one).</summary>
        public Func<Character, WorkOffer, Appraisal> Appraise;
        /// <summary>A dear test (every cabinet looked at), asked of the quickest first until one passes (null: none).</summary>
        public Func<Character, bool> Able;
        /// <summary>The objective for him, asked at a safe point within about a second (null: it couldn't start). It may be in his list already.</summary>
        public Func<Character, AIObjectiveManager, AIObjective> Make;
        /// <summary>It ended: who, his objective, whether it was finished, and why it ended (the feature tidies up after it).</summary>
        public Action<Character, AIObjective, bool, string> Ended;
        /// <summary>One who knows one of these skills goes first (null: anybody's work).</summary>
        public Identifier[] Skills;
    }

    /// <summary>2.26.2: the residents' share of the jobs.</summary>
    internal static partial class BoardJobs
    {
        /// <summary>A resident has this job, or takes it now (App/Wiring: StationHands.Takes).</summary>
        internal static Func<WorkOffer, HandPart, bool> HandTakes = (offer, part) => false;

        /// <summary>The job goes to a resident of the station before the crew is asked (true: it is off the board while he has it).</summary>
        private static bool GivenToHand(BoardJob job)
        {
            var key = job.Offer.Key;
            if (job.Hand == null || Held(key) || !HandTakes(job.Offer, job.Hand)) { return false; }
            Withdraw(key, "哨站的居民去做了");
            return true;
        }
    }
}
