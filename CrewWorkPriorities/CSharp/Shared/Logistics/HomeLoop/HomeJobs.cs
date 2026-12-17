// contract 2.22.1 (base commit). Owner after fan-out: P1 home loop (fills the registry and the spec's callbacks; HomeJob's
// fields and the public methods are frozen). P2 publishes Deliver jobs, P3 and P4 Restock jobs, only through Publish.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One home job a feature offers: the board's offer, and how the granted bot does it (SPEC §3.3).</summary>
    internal sealed class HomeJob
    {
        /// <summary>The offer (key: Deliver or Restock, the target's entity id, the HomeTask as sub-key; value from HomeValue).</summary>
        public WorkOffer Offer;
        /// <summary>The publishing feature's mechanism words (Audit.Mechanism.Request, .Stock, .Harbor).</summary>
        public string Owner = "";
        /// <summary>Which side the work is on (Station: counted by the station gate, refused by the sub watch).</summary>
        public HomePlace Place = HomePlace.Sub;
        /// <summary>A bot's seconds to do it (+infinity: it can't, e.g. no hands free); null: the chart's walk to the offer's site.</summary>
        public Func<Character, float> Cost;
        /// <summary>Granted: the objective the bot runs (null: it couldn't start; the lease is released and the job told).</summary>
        public Func<Character, AIObjective> Start;
        /// <summary>Presence beyond the objective being alive (null: Executor.Alive).</summary>
        public Func<BoardLease, bool> Present;
        /// <summary>The job is still wanted (checked once a second; false: withdrawn, a held lease ends Done).</summary>
        public Func<bool> Wanted;
        /// <summary>The lease ended (Done, Expired, Preempted, Player, Reset...), with why.</summary>
        public Action<BoardLease, LeaseEnd, string> Ended;
    }

    /// <summary>
    /// The home jobs on the board (SPEC §3.3): one registry for every home kind, so the loop ranks requests, stocks and
    /// the station's upkeep on one scale. Publish re-offers each live job once a second (WorkFeed ttl) while the loop is
    /// docked; the Deliver and Restock specs (BoardKinds) dispatch grant, presence and end to the job.
    /// </summary>
    internal static class HomeJobs
    {
        /// <summary>
        /// Offers a job (a second Publish with the same key replaces it). False when the loop takes none now (away,
        /// busy, leaving, the switch off, legacy). Contract stub: takes nothing.
        /// </summary>
        public static bool Publish(HomeJob job) => false;

        /// <summary>Withdraws a job and ends its lease (Released, with why). Contract stub.</summary>
        public static void Withdraw(WorkKey key, string why) { }

        /// <summary>The job with this key (null: none).</summary>
        public static HomeJob Of(WorkKey key) => null;

        /// <summary>The live jobs (open or held).</summary>
        public static IReadOnlyList<HomeJob> All => Array.Empty<HomeJob>();

        /// <summary>The bot holds a station-side home job (counted by the station gate: HomeScope.CwpStationJob).</summary>
        public static bool OnStationJob(Character bot) => false;

        /// <summary>The mechanism a Restock lease belongs to (its job's owner; the home port's when unknown).</summary>
        public static string MechanismOf(WorkKey key) => Of(key)?.Owner is string owner && owner.Length > 0 ? owner : Audit.Mechanism.HomePort;

        /// <summary>
        /// The board-solved spec of Deliver or Restock (registered in BoardKinds.Connect), in force while &lt;HomeFixes loop&gt;
        /// is on. Contract: the callbacks are P1's to fill; with nothing published they never run.
        /// </summary>
        public static KindSpec Spec(WorkKind kind) => new KindSpec(kind)
        {
            Solver = KindSolver.Board,
            When = () => Fixes.DockedLoop.On,
        };
    }
}
