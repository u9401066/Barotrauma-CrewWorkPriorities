// target: CrewWorkPriorities/CSharp/Shared/Domain/Mind/MindState.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP7 minds. Pure: BCL only, no game type, no clock.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What a mind may do about a task (DESIGN P.4).</summary>
    internal enum MindAct
    {
        /// <summary>Nothing to say: takes it like a neutral bot.</summary>
        Accept,
        /// <summary>Takes it, grumbling (a decline overruled by the floor or by having no alternative).</summary>
        Reluctant,
        /// <summary>Doesn't bid, with a reason from the closed list and an expiry.</summary>
        Decline,
        /// <summary>Bids with an initiative bonus on work nobody took, and says so.</summary>
        Volunteer,
        /// <summary>Asks for someone to come along into a room with a known hostile.</summary>
        AskCover,
        /// <summary>Asks for someone to bring or do something it can't leave for.</summary>
        AskHelp,
        /// <summary>Asks to be relieved of its continuous task.</summary>
        ProposeRelief,
        /// <summary>Given a life-critical task without a bid (announced).</summary>
        Drafted,
        /// <summary>Acknowledges a player's order (the line only; the order is always obeyed at once).</summary>
        AckOrder,
    }

    /// <summary>The only reasons a mind may decline for (anything else is "later", never "no").</summary>
    internal enum DeclineReason
    {
        /// <summary>No reason (not a decline).</summary>
        None,
        /// <summary>A known hostile or hazard where the work is.</summary>
        Danger,
        /// <summary>Hurt (a rule reason when Casualty / Neurotrauma says so).</summary>
        Unfit,
        /// <summary>Fatigue over its limit.</summary>
        Exhausted,
        /// <summary>Stress over 85 after a fright.</summary>
        Shaken,
        /// <summary>A crewmate it distrusts has a gun drawn there.</summary>
        Distrust,
        /// <summary>Not its trade and someone better is free.</summary>
        NotMyTrade,
        /// <summary>A rule, not a personality: a lease holds it (the reactor warden won't go far). Logged as 規則.</summary>
        Rule,
    }

    /// <summary>Events a mind appraises (each perceived only by the NPCs who saw, heard or were told it).</summary>
    internal enum MindEvent
    {
        /// <summary>A hostile seen or reported near.</summary>
        HostileNear,
        /// <summary>A boss contact.</summary>
        Boss,
        /// <summary>A crewmate down nearby.</summary>
        CrewDown,
        /// <summary>A crewmate died.</summary>
        CrewDead,
        /// <summary>Hit by a crewmate (InjuryLog).</summary>
        FriendlyHit,
        /// <summary>Its own task ended as failed.</summary>
        TaskFailed,
        /// <summary>Its own task ended as done.</summary>
        TaskDone,
        /// <summary>A kill (Kills).</summary>
        Kill,
        /// <summary>A player order received.</summary>
        Ordered,
        /// <summary>A reflex (fire, blast, suit run) ended alive.</summary>
        ReflexEnded,
        /// <summary>Treated, covered or relieved by a crewmate.</summary>
        Helped,
        /// <summary>A crewmate declined its request.</summary>
        Refused,
    }

    /// <summary>The thresholds a mind may shift (each a neutral number from its owner, shifted within bounds and never on a running clock).</summary>
    internal enum MindDial
    {
        /// <summary>Casualty's vitality below which a bot goes to the caregiver (30): fearful earlier, tough later.</summary>
        SeekCareAt,
        /// <summary>SelfCare's ceiling.</summary>
        SelfCareAt,
        /// <summary>How long a bot keeps its suit on after the danger (fearful longer).</summary>
        SuitHold,
        /// <summary>How long stowing a suit waits.</summary>
        StowDelay,
        /// <summary>The watch's shift length (joker, laid-back shorter; professional longer).</summary>
        WatchShift,
        /// <summary>How long a caregiver keeps standing by.</summary>
        StandbyKeep,
        /// <summary>How fast a chore ages (diligence).</summary>
        ChoreAge,
    }

    /// <summary>A mind's answer about one task: what it does, why, and the line key it speaks.</summary>
    internal readonly struct MindVerdict
    {
        /// <summary>The act.</summary>
        public readonly MindAct Act;
        /// <summary>The reason (for Decline; Rule for a lease's refusal).</summary>
        public readonly DeclineReason Reason;
        /// <summary>The line's key in the catalog ("mind.decline.danger"), empty: nothing to say.</summary>
        public readonly string Line;

        /// <summary>Builds a verdict.</summary>
        public MindVerdict(MindAct act, DeclineReason reason = DeclineReason.None, string line = "")
        {
            Act = act;
            Reason = reason;
            Line = line ?? "";
        }

        /// <summary>Takes it, nothing to say (the answer at strength 0).</summary>
        public static readonly MindVerdict Neutral = new MindVerdict(MindAct.Accept);

        /// <summary>It will not take it.</summary>
        public bool Declines => Act == MindAct.Decline;
    }

    /// <summary>
    /// One NPC's state (DESIGN P.2, trimmed by refresh-minds 5): four numbers 0..100 and two small tables, reset each round,
    /// never saved. No "pain": Casualty and Triage own being hurt.
    /// </summary>
    internal sealed class MindState
    {
        /// <summary>0..100; risk aversion rises above 50, "shaken" at 85.</summary>
        public float Stress;
        /// <summary>0..100; from tenure on a continuous lease.</summary>
        public float Fatigue;
        /// <summary>0..100, 60 at rest; scales initiative and helpfulness 0.8..1.2.</summary>
        public float Morale = 60f;
        /// <summary>Per kind 0.8..1.1 (1 at rest): its own estimate of success.</summary>
        public readonly Dictionary<WorkKind, float> Confidence = new Dictionary<WorkKind, float>();
        /// <summary>Per crewmate id -1..1 (0 at rest).</summary>
        public readonly Dictionary<int, float> Trust = new Dictionary<int, float>();
        /// <summary>What it declined and until when (game seconds), so it isn't asked again at once.</summary>
        public readonly Dictionary<WorkKey, double> DeclinedUntil = new Dictionary<WorkKey, double>();
        /// <summary>Why it declined each task in <see cref="DeclinedUntil"/> (a decline keeps its first reason until it expires).</summary>
        public readonly Dictionary<WorkKey, DeclineReason> DeclinedWhy = new Dictionary<WorkKey, DeclineReason>();
        /// <summary>The seed of its variation (hash of the level seed and its name), so a round replays.</summary>
        public int Seed;

        /// <summary>Back to rest (round start).</summary>
        public void Clear()
        {
            Stress = 0f;
            Fatigue = 0f;
            Morale = 60f;
            Confidence.Clear();
            Trust.Clear();
            DeclinedUntil.Clear();
            DeclinedWhy.Clear();
        }

        /// <summary>Its trust toward a crewmate bot (0 when none was recorded).</summary>
        public float TrustIn(int id) => Trust.TryGetValue(id, out float t) ? t : 0f;

        /// <summary>The task is declined now (its expiry not reached).</summary>
        public bool HasDeclined(WorkKey key, double now) => DeclinedUntil.TryGetValue(key, out double until) && until > now;
    }
}
