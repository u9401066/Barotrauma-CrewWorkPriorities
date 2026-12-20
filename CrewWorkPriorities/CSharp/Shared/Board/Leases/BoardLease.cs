// 2.21.1 base: BoardLease moved out of Leases.cs (room for the lease core's 2.21.1 fields). Owner after fan-out: Q2 lease core.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One live lease: a bot's claim on a task that keeps proving itself by presence (its objective alive, or its owner's
    /// own presence test) and expires when it doesn't. Players never hold one.
    /// </summary>
    internal sealed class BoardLease
    {
        /// <summary>The task.</summary>
        public WorkKey Key;
        /// <summary>Its class when granted.</summary>
        public WorkClass Class;
        /// <summary>What holding it does.</summary>
        public LeaseHold Hold;
        /// <summary>The holder (a managed bot).</summary>
        public Character Bot;
        /// <summary>Where it is in its life.</summary>
        public LeaseState State;
        /// <summary>Game seconds it was granted.</summary>
        public double GrantedAt;
        /// <summary>Game seconds of its last heartbeat.</summary>
        public double LastBeat;
        /// <summary>Game seconds it was parked (NaN: not parked).</summary>
        public double ParkedAt = double.NaN;
        /// <summary>The objective that does the work (bound by the owner or the kind's executor; may be null for a reserve).</summary>
        public AIObjective Objective;
        /// <summary>The owner's presence test (null: the objective is alive in the bot's list or orders).</summary>
        public Func<bool> Presence;
        /// <summary>Why it was granted (Traditional Chinese: the bid's terms and the runner-up), for cwp_board why.</summary>
        public string Reason = "";
        /// <summary>Its worth when granted (<see cref="LeaseRules.Worth"/>).</summary>
        public float Worth;
        /// <summary>For a tether: the room it keeps the holder near.</summary>
        public Hull TetherHull;
        /// <summary>For a tether: walking seconds allowed from <see cref="TetherHull"/> (refreshed by its owner every second).</summary>
        public float Leash = float.PositiveInfinity;
        /// <summary>For a tether: the refusal's words ("在顧反應爐").</summary>
        public string TetherWhy = "";
        /// <summary>Bumped on every grant of the same key (a re-grant is a new lease).</summary>
        public int Epoch;
        /// <summary>2.22.2 (C0): the lease's number this round (monotonic from 1, set at grant; 0: not granted through the lease core).</summary>
        public int Id;
        /// <summary>2.22.2 (C0, §4.6): the pickup the winning cell's appraisal chose for a bundle (an item or container entity id; 0: none). Set by K2's grant.</summary>
        public int Pickup;
        /// <summary>2.22.2 (C0, §4.6): the plan behind a bundle (its kind's own object, e.g. a BoardJob; null: none). Set by K2's grant, read by the kind's Act.</summary>
        public object Plan;
        /// <summary>The requesting owner's own end callback (a 2.20 latch clears itself when its lease expires), after the kind spec's OnEnd.</summary>
        public Action<BoardLease, LeaseEnd, string> Ended;

        /// <summary>The offer as last granted or asked again (label, site, clock).</summary>
        internal WorkOffer Offer;
        /// <summary>The free test the lease was granted on (the owner's own need, or the kind's); resuming asks it again.</summary>
        internal FreeNeed Need;
        /// <summary>In the table (false once it ended).</summary>
        internal bool Live;
        /// <summary>Game seconds it ended (NaN: live).</summary>
        internal double EndedAt = double.NaN;
        /// <summary>Why it is parked (only while parked).</summary>
        internal Leases.ParkCause Cause;
        /// <summary>The parking reason in words.</summary>
        internal string ParkWhy = "";
        /// <summary>The lease that parked it (a GrantAndPark), resumed when that one ends.</summary>
        internal BoardLease ParkedBy;
        /// <summary>Taken by the floor (a draft) rather than a bid or the owner's choice.</summary>
        internal bool Drafted;
        /// <summary>
        /// 2.22.9 (K1, §10.3 派工 a): made by the clearing house's solve (Leases.Award), not by an owner's Request or Draft.
        /// Set only in Board/Leases.
        /// </summary>
        internal bool Solved;
        /// <summary>Game seconds the owner last asked for it again (a heartbeat request).</summary>
        internal double OwnerBeat;
        /// <summary>The 2.20.7 rules' value of its objective the last time the executor saw it unparked (resuming compares with it).</summary>
        internal float LastRuled = float.NaN;
        /// <summary>
        /// Vanilla's own value of its objective at that same look (before the 2.20.7 rules): a ruled 0 over a vanilla 0 is the
        /// loop with nothing it can do (its target abandoned or ignored), not the mod's rule (review fixes 2; NaN: not seen).
        /// </summary>
        internal float LastVanilla = float.NaN;

        /// <summary>
        /// Why it ended (2.21.1, 4c): set by the lease core before the end callbacks run (OnEnd, Ended); Unknown until the lease
        /// core classifies an end, and with &lt;HandoverFixes endcause="false"&gt;. Owners penalise through <see cref="EndCauses.Penalised"/>.
        /// </summary>
        public EndCause EndCause;
        /// <summary>The walk (seconds, the hull chart's) from where the holder was to the site when it was granted (4f; NaN: no site or not measured).</summary>
        public float Eta0 = float.NaN;

        /// <summary>Game seconds its objective was last seen selected since the grant (WP9: vanilla's Selected event or the sweep's look; NaN: never, a no-show).</summary>
        internal double SelectedAt = double.NaN;
        /// <summary>Game seconds its objective was last deselected (vanilla's Deselected event; NaN: not since the grant).</summary>
        internal double DeselectedAt = double.NaN;
        /// <summary>What the holder's vanilla AI had current when the objective was deselected (null: unknown).</summary>
        internal AIObjective DeselectedFor;
        /// <summary>The vanilla events the lease listens to on its objective (WP9; null: not subscribed, &lt;HandoverFixes selected="false"&gt;).</summary>
        internal ObjectiveWatch Watch;
        /// <summary>Game seconds its current absence spell began (4d: presence last seen before an absent park; NaN: present).</summary>
        internal double AbsentFrom = double.NaN;
        /// <summary>Its closed absence spells still inside the budget window (4d; null until the first resume).</summary>
        internal List<(double From, double To)> Absences;
        /// <summary>How often it was parked for absence (4d's "暫停 N 次").</summary>
        internal int AbsentParks;
        /// <summary>How often it came back from an absent park (4d: the budget applies from the first).</summary>
        internal int Resumes;
        /// <summary>The site the watchdog measures against (4f; the offer's room when last looked at; 0: none yet).</summary>
        internal int WatchSite;
        /// <summary>Game seconds it set out for <see cref="WatchSite"/> (the grant, a resume, or the site moving; NaN: not measured).</summary>
        internal double TravelSince = double.NaN;
        /// <summary>The walk (seconds) it had when it set out (the watchdog's ETA; NaN: unknown).</summary>
        internal float TravelEta = float.NaN;
        /// <summary>The shortest walk to the site seen since it set out.</summary>
        internal float WalkBest = float.NaN;
        /// <summary>Game seconds that shortest walk was seen (no nearer since then: no progress).</summary>
        internal double WalkBestAt = double.NaN;
        /// <summary>It reached its site once (the arrival ratio is sampled once per lease).</summary>
        internal bool Arrived;
        /// <summary>The first trip was interrupted (a park, or the site moved) before it arrived: its arrival ratio would measure the pause, not the walk.</summary>
        internal bool TripBroken;
        /// <summary>The watchdog's shadow line was written for it (once per lease).</summary>
        internal bool StallNoted;
        /// <summary>Why the watchdog last found it off the way for its work ("先拿裝備"; null: on its way), counted once per change.</summary>
        internal string DetourWhy;
        /// <summary>The watchdog counted its shared loop at work on this lease's own target (measured as usual; once per lease).</summary>
        internal bool OwnAimNoted;

        /// <summary>The kind.</summary>
        public WorkKind Kind => Key.Kind;

        /// <summary>The rules' view of it.</summary>
        public LeaseRow ToRow() => new LeaseRow(Key, Bot?.ID ?? 0, Class, Hold, State, GrantedAt, LastBeat, Worth, TetherHull?.ID ?? 0, Leash);

        /// <summary>Its label for the journal and the console ("砲位（下右）").</summary>
        internal string Label => string.IsNullOrEmpty(Offer.Label) ? WorkKinds.Label(Key.Kind) : Offer.Label;
    }
}
