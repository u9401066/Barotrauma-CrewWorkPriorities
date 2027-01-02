// target: CrewWorkPriorities/CSharp/Shared/Domain/Scheduling/WorkOffer.cs
// contract 2.21.0 (base commit, revision 2). Owner after fan-out: WP1 core-domain. Pure: BCL only, no game type, no clock.
using System;

namespace CrewWorkPriorities
{
    /// <summary>What a task asks of whoever takes it (a capability, not a job title).</summary>
    [Flags]
    internal enum WorkNeeds
    {
        /// <summary>Nothing special.</summary>
        None = 0,
        /// <summary>Both hands free (vanilla's rule for first aid, leaks, fires, carrying).</summary>
        BothHands = 1,
        /// <summary>A caregiver (the best medical skill aboard that is free, or a medic: Medical decides).</summary>
        Caregiver = 2,
        /// <summary>Carries or can fetch a welding tool.</summary>
        Welder = 4,
        /// <summary>Carries a weapon.</summary>
        Armed = 8,
        /// <summary>Must wear a diving suit to get there.</summary>
        Suit = 16,
        /// <summary>Far work: outside, an escort, another sub or station, a long trip. A tethered bot (the ship's watch) refuses it.</summary>
        Far = 32,
        /// <summary>A player is the one helped (a wounded player, a player to carry or cover): a mind never declines it (floor F-player).</summary>
        ForPlayer = 64,
        /// <summary>One patient's direct medicine batch or its collection, pinned to the attending medic.</summary>
        PatientMedicine = 128,
        /// <summary>Direct bedside surgery for the patient named by the job, after the surgeon's appraisal.</summary>
        PatientSurgery = 256,
    }

    /// <summary>How a task behaves when its holder leaves.</summary>
    internal enum Continuity
    {
        /// <summary>Done in one go; left, it simply reopens.</summary>
        Discrete,
        /// <summary>A station: a successor should arrive before the holder leaves (on a small crew: park and resume).</summary>
        Continuous,
        /// <summary>Not interruptible once begun (an opened limb): its owner finishes or aborts it.</summary>
        Committed,
    }

    /// <summary>
    /// One task as its publisher offers it to the crew (immutable; published again every scan with the same key). The
    /// feed keeps the latest offer per key; urgency is the clock, never a rank.
    /// </summary>
    internal readonly struct WorkOffer
    {
        /// <summary>The task's identity.</summary>
        public readonly WorkKey Key;
        /// <summary>How important it is.</summary>
        public readonly WorkClass Class;
        /// <summary>What getting it done is worth, in points (Life 400, Ship 300, Station 100, Support 40, Upkeep 10, Chore 3 by default; a publisher may scale it within its class).</summary>
        public readonly float Value;
        /// <summary>Seconds until the loss happens (a death, the reactor dark, a flood); +infinity: no running clock.</summary>
        public readonly float Clock;
        /// <summary>Going after the clock is pointless (a meltdown): a member who can't make it in time is infeasible.</summary>
        public readonly bool Hard;
        /// <summary>Entity id of the room the work is in (0: outside or no fixed room; a pinned task: the bot's own).</summary>
        public readonly int SiteHull;
        /// <summary>How many hands it can use (1 for every 2.21.0 kind; the damage reserve publishes k keys instead).</summary>
        public readonly int MaxHands;
        /// <summary>What the taker needs.</summary>
        public readonly WorkNeeds Needs;
        /// <summary>What happens when the holder leaves.</summary>
        public readonly Continuity Continuity;
        /// <summary>Entity id of the one member who may take it (its own needs); 0: anyone.</summary>
        public readonly int PinnedTo;
        /// <summary>Seconds without a republish before the feed expires it (twice that while it is being worked).</summary>
        public readonly float Ttl;
        /// <summary>The publishing feature (its module name), for the journal.</summary>
        public readonly string Source;
        /// <summary>What it is, in Traditional Chinese, for the console and the journal ("砲塔（下右）", "救治 Carlton Carey").</summary>
        public readonly string Label;
        /// <summary>
        /// 2.21.1 (5a): the publisher marks the task as never declined by a mind although it has no running clock (a repair or a
        /// door job without the fake 60 s clock); <see cref="NoDecline"/> includes it, <see cref="Critical"/> doesn't.
        /// </summary>
        public readonly bool Floor;
        /// <summary>
        /// 2.21.1 (S1): an open, read-only offer: on the feed so the backlog and the clock watch see it (a damage-control threat
        /// nobody was sent to, key Sub <see cref="WorkKey.OpenSub"/>), but nobody is granted it; its owner's 2.20 code decides.
        /// </summary>
        public readonly bool Advisory;
        /// <summary>
        /// 2.22.2 (C0, 禮4.2): what the offer is worth in the cost model, stated by its publisher (default: not stated; read it
        /// through <see cref="Stakes.Resolve"/>).
        /// </summary>
        public readonly Stake Stake;

        /// <summary>Builds an offer; the class defaults to the kind's (<see cref="WorkKinds.DefaultClass"/>) when not given.</summary>
        public WorkOffer(WorkKey key, string label, string source, float value, float clock = float.PositiveInfinity, int siteHull = 0,
            WorkClass? cls = null, WorkNeeds needs = WorkNeeds.None, Continuity continuity = Continuity.Discrete, int pinnedTo = 0,
            int maxHands = 1, float ttl = 3f, bool hard = false, bool floor = false, bool advisory = false, Stake? stake = null)
        {
            Key = key;
            Class = cls ?? WorkKinds.DefaultClass(key.Kind);
            Value = value;
            Clock = clock;
            Hard = hard;
            SiteHull = siteHull;
            MaxHands = Math.Max(1, maxHands);
            Needs = needs;
            Continuity = continuity;
            PinnedTo = pinnedTo;
            Ttl = Math.Max(1f, ttl);
            Source = source ?? "";
            Label = label ?? "";
            Floor = floor;
            Advisory = advisory;
            Stake = stake ?? default;
        }

        /// <summary>A clock is running (finite and not past).</summary>
        public bool HasClock => !float.IsInfinity(Clock) && !float.IsNaN(Clock);

        /// <summary>Life work, or Ship work with a running clock: never left because of personal declines (the floor, I15).</summary>
        public bool Critical => Class == WorkClass.Life || (Class == WorkClass.Ship && HasClock);

        /// <summary>No mind may decline it: <see cref="Critical"/>, marked <see cref="Floor"/> by its publisher, or a player is the beneficiary (Reluctant at most).</summary>
        public bool NoDecline => Critical || Floor || (Needs & WorkNeeds.ForPlayer) != 0;

        /// <summary>The same offer with another clock (publishers refresh clocks every scan).</summary>
        public WorkOffer WithClock(float clock) => new WorkOffer(Key, Label, Source, Value, clock, SiteHull, Class, Needs, Continuity, PinnedTo, MaxHands, Ttl, Hard, Floor, Advisory, Stake);

        /// <summary>2.22.7 (C0, SPEC-2.22.7 §3.7): the same offer pinned to one bot's entity id (0: open to every bot); BoardJobs.Pinned.</summary>
        public WorkOffer WithPinnedTo(int bot) => new WorkOffer(Key, Label, Source, Value, Clock, SiteHull, Class, Needs, Continuity, bot, MaxHands, Ttl, Hard, Floor, Advisory, Stake);
    }
}
