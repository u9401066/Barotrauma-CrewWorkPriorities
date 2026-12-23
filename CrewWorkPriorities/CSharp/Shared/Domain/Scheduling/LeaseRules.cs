// target: CrewWorkPriorities/CSharp/Shared/Domain/Scheduling/LeaseRules.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP1 core-domain. Pure: BCL only, no game type, no clock.
// The class tables are the design's starting values (DESIGN F.1, F.4); Worth and Admit are IMPL.md 3.4 (rev 2).
using System;

namespace CrewWorkPriorities
{
    /// <summary>Where a lease is in its life.</summary>
    internal enum LeaseState
    {
        /// <summary>Granted, the holder is on its way.</summary>
        Travelling,
        /// <summary>The holder is at it.</summary>
        Working,
        /// <summary>Suspended (a reflex, an order, more urgent work): resumed when the holder is free again, or it expires.</summary>
        Parked,
        /// <summary>An incoming relief that hasn't taken over yet (make before break).</summary>
        Relieving,
    }

    /// <summary>Why a lease ended (the journal's words come from here and Managed's endings).</summary>
    internal enum LeaseEnd
    {
        /// <summary>The work is done (the publisher resolved it).</summary>
        Done,
        /// <summary>Its owner let it go (the plan changed).</summary>
        Released,
        /// <summary>No presence for its class's limit.</summary>
        Expired,
        /// <summary>Taken for more urgent work and not resumed.</summary>
        Preempted,
        /// <summary>A player order took the holder.</summary>
        Ordered,
        /// <summary>The holder became unfit.</summary>
        Unfit,
        /// <summary>A player took the station or the patient.</summary>
        Player,
        /// <summary>Given up to vanilla (nobody could hold it; 2.22.9 D1: no CWP old path takes it).</summary>
        Fallback,
        /// <summary>Handed to a relief.</summary>
        Relieved,
        /// <summary>The round ended or the board was switched off.</summary>
        Reset,
    }

    /// <summary>What the board answers when an owner asks for a lease.</summary>
    internal enum AdmitVerdict
    {
        /// <summary>Granted.</summary>
        Grant,
        /// <summary>Granted; the bot's current exclusive lease is parked (park and resume).</summary>
        GrantAndPark,
        /// <summary>Granted by the life floor beyond a tether's leash: the tether ends with its owner's fallback (the warden goes to save a life).</summary>
        GrantAndDropTether,
        /// <summary>Refused, with a reason.</summary>
        Refuse,
    }

    /// <summary>One lease as the rules see it.</summary>
    internal readonly struct LeaseRow
    {
        /// <summary>The task.</summary>
        public readonly WorkKey Key;
        /// <summary>The holder's entity id.</summary>
        public readonly int MemberId;
        /// <summary>The task's class.</summary>
        public readonly WorkClass Class;
        /// <summary>What holding it does.</summary>
        public readonly LeaseHold Hold;
        /// <summary>Where it is in its life.</summary>
        public readonly LeaseState State;
        /// <summary>When it was granted (game seconds).</summary>
        public readonly double GrantedAt;
        /// <summary>Its last heartbeat (game seconds).</summary>
        public readonly double LastBeat;
        /// <summary>Its worth when granted (<see cref="LeaseRules.Worth"/>).</summary>
        public readonly float Worth;
        /// <summary>For a tether: the room it keeps the holder near (entity id), else 0.</summary>
        public readonly int TetherHull;
        /// <summary>For a tether: the most walking seconds allowed from there, else +infinity.</summary>
        public readonly float Leash;

        /// <summary>Builds a row.</summary>
        public LeaseRow(WorkKey key, int memberId, WorkClass cls, LeaseHold hold, LeaseState state, double grantedAt, double lastBeat, float worth,
            int tetherHull = 0, float leash = float.PositiveInfinity)
        {
            Key = key;
            MemberId = memberId;
            Class = cls;
            Hold = hold;
            State = state;
            GrantedAt = grantedAt;
            LastBeat = lastBeat;
            Worth = worth;
            TetherHull = tetherHull;
            Leash = leash;
        }
    }

    /// <summary>The answer to a lease request, with its reason in words.</summary>
    internal readonly struct AdmitResult
    {
        /// <summary>Granted, granted with a park, or refused.</summary>
        public readonly AdmitVerdict Verdict;
        /// <summary>Why (Traditional Chinese, for the journal and the minds' lines).</summary>
        public readonly string Reason;
        /// <summary>The lease parked by a GrantAndPark, or the tether dropped by a GrantAndDropTether (empty otherwise).</summary>
        public readonly WorkKey Parked;

        /// <summary>Builds an answer.</summary>
        public AdmitResult(AdmitVerdict verdict, string reason, WorkKey parked = default)
        {
            Verdict = verdict;
            Reason = reason ?? "";
            Parked = parked;
        }

        /// <summary>Granted (with or without a park).</summary>
        public bool Granted => Verdict != AdmitVerdict.Refuse;
    }

    /// <summary>
    /// The lease rules on plain values: how long a lease may go without presence, how long it is kept before it may be
    /// moved, what a task is worth against the one a bot holds, and whether a new one is admitted.
    /// </summary>
    internal static class LeaseRules
    {
        /// <summary>Seconds a lease of this class may go without presence before it is parked (DESIGN F.1).</summary>
        public static float ParkAfter(WorkClass cls) => cls switch
        {
            WorkClass.Life => 3f,
            WorkClass.Ship => 5f,
            WorkClass.Station => 5f,
            WorkClass.Support => 10f,
            _ => 30f,
        };

        /// <summary>Seconds a parked lease is kept before it expires and its slot reopens.</summary>
        public static float ExpireAfter(WorkClass cls) => cls switch
        {
            WorkClass.Life => 3f,
            WorkClass.Ship => 10f,
            WorkClass.Station => 10f,
            WorkClass.Support => 15f,
            _ => 30f,
        };

        /// <summary>Seconds a lease is kept before a better bot may take it over outside emergencies (anti ping-pong).</summary>
        public static float MinTenure(WorkClass cls) => cls switch
        {
            WorkClass.Life => 0f,
            WorkClass.Ship => 10f,
            WorkClass.Station => 20f,
            _ => 15f,
        };

        /// <summary>
        /// 2.22.8 K5 (FIXPLAN-1218 8C-5, &lt;IncidentFixes covertenure&gt;): seconds a Boarding or Extract holder keeps its cover
        /// before another bot may be granted it. The Life class has no tenure and every cover is an emergency, so on 12-18 the
        /// cover of one player changed hands every solve; 30 s keeps it to at most two holders a minute (APPROX).
        /// </summary>
        public const float CoverTenure = 30f;

        /// <summary>
        /// 2.22.8 K5 (8C-5): seconds a cover holder still fetching its kit keeps it (the escort's reinforcement preparation,
        /// AIObjectiveEscort.RushPrepare, 40 s): a relief would start the same preparation over.
        /// </summary>
        public const float CoverPrepareTenure = 40f;

        /// <summary>
        /// 2.22.8 K5 (8C-5): the holder of a cover (Boarding, Extract) granted at <paramref name="grantedAt"/> keeps it at
        /// <paramref name="now"/> against another bot: within <see cref="CoverTenure"/>, or <see cref="CoverPrepareTenure"/>
        /// while it prepares; never once it is down (<paramref name="holderDown"/>: the cover must move on at once).
        /// </summary>
        public static bool KeepsCover(double grantedAt, double now, bool preparing, bool holderDown) =>
            !holderDown && now - grantedAt < (preparing ? CoverPrepareTenure : CoverTenure);

        /// <summary>A class's default worth in points (Life 400 ... Chore 3).</summary>
        public static float ClassValue(WorkClass cls) => cls switch
        {
            WorkClass.Life => 400f,
            WorkClass.Ship => 300f,
            WorkClass.Station => 100f,
            WorkClass.Support => 40f,
            WorkClass.Upkeep => 10f,
            _ => 3f,
        };

        /// <summary>The share a holder's cell is raised by (hysteresis): 15 % while travelling, 30 % at work, none parked.</summary>
        public static float Stick(LeaseState state) => state switch
        {
            LeaseState.Travelling => 0.15f,
            LeaseState.Working => 0.30f,
            _ => 0f,
        };

        /// <summary>The most a clock adds to a task's worth within its class (as the clock runs out).</summary>
        public const float ClockWorth = 500f;
        /// <summary>Seconds beyond the planning horizon a clock starts to raise a task's worth.</summary>
        public const float ClockLead = 60f;
        /// <summary>The walk (seconds) a tether allows when the caller has no leash of its own for a tether offer (&lt;ReactorFuel leash&gt;'s default).</summary>
        public const float DefaultLeash = 45f;

        /// <summary>
        /// What a task is worth for comparing it with another: class first ((6 - class) x 1000), then within the class the
        /// value (at most 999) plus a clock term that rises linearly from 0 at <paramref name="horizon"/> + 60 s to
        /// <see cref="ClockWorth"/> at 0 s; the part within the class stays below 1000, so no clock or value reaches the next class.
        /// </summary>
        public static float Worth(WorkClass cls, float value, float clock, float horizon)
        {
            float within = float.IsNaN(value) ? 0f : Math.Max(0f, Math.Min(value, 999f));
            float lead = Math.Max(1f, (float.IsNaN(horizon) ? 0f : horizon) + ClockLead);
            if (!float.IsNaN(clock) && !float.IsPositiveInfinity(clock))
            {
                within += ClockWorth * Math.Max(0f, Math.Min(1f, 1f - Math.Max(0f, clock) / lead));
            }
            return (6 - (int)cls) * 1000f + Math.Min(within, 999f);
        }

        /// <summary>The worth of an offer (its class, value and clock) on the board's horizon.</summary>
        public static float WorthOf(in WorkOffer offer, float horizon) => Worth(offer.Class, offer.Value, offer.Clock, horizon);

        /// <summary>An emergency may take a bot inside its tenure and beyond the churn cap: Life, or Ship with a running clock.</summary>
        public static bool Emergency(in WorkOffer offer) => offer.Critical;

        /// <summary>
        /// The minimum tenure doesn't keep a bot from this offer: an emergency, or a publisher's floor (2.21.1, 5a: a repair or
        /// a door without a clock, undeclinable but no emergency, as the fake 60 s clock let it before). Only the tenure: its
        /// worth and the churn cap are an emergency's alone. Floor offers exist only with &lt;DamageFixes realclocks&gt; on.
        /// </summary>
        public static bool SkipsTenure(in WorkOffer offer) => offer.Critical || offer.Floor;

        /// <summary>
        /// The current lease's minimum tenure keeps its bot from this offer. Never from an emergency or a floor
        /// (<see cref="SkipsTenure"/>), and since 2.26.0 not from a gun, or from the watch with something known out there
        /// (<see cref="QuietWatch"/>), while the lease is a chore of the board (a job of class
        /// Support or lower: tidying, fetching a pistol, loading a rack): on 12-23 the best gunner sat out 15 s over a uniform
        /// while crawlers came in. The worth is still compared, and care, life and ship work keep their tenure.
        /// </summary>
        public static bool TenureHolds(in WorkOffer offer, in LeaseRow current, double now) =>
            !SkipsTenure(offer)
            && !(AtTheGuns(offer) && current.Key.Kind == WorkKind.Job && current.Class >= WorkClass.Support)
            && now - current.GrantedAt < MinTenure(current.Class);

        /// <summary>What a watch is worth while nothing is known out there (its publisher raises it on a contact): a change of shift waits for a chore.</summary>
        public const float QuietWatch = 5f;

        private static bool AtTheGuns(in WorkOffer offer) => offer.Key.Kind == WorkKind.Gun || (offer.Key.Kind == WorkKind.Watch && offer.Value > QuietWatch);

        /// <summary>
        /// A bot kept back on standby (a reserve) is taken off it for Life and Ship work, for work a player waits on
        /// (WorkNeeds.ForPlayer: the helm held while a player is outside) and for care (Treat, Carry, Help, any class: in
        /// 2.20.7 the damage reserve was only a number and a medic standing by its patients still answered a new one): the
        /// reserve is for the ship, not against the crew.
        /// </summary>
        public static bool BreaksReserve(in WorkOffer offer) =>
            offer.Class <= WorkClass.Ship || (offer.Needs & WorkNeeds.ForPlayer) != 0 || offer.Key.Kind is WorkKind.Treat or WorkKind.Carry or WorkKind.Help;

        /// <summary>
        /// Whether a bot holding <paramref name="current"/> (if <paramref name="hasCurrent"/>: its live exclusive or reserve
        /// lease) may take <paramref name="offer"/> (IMPL.md 3.4 rev 2, in order): asking again for a held key is a heartbeat;
        /// 1 a pinned task (the bot's own need) is granted; 2 a tether (the reactor warden) is refused to a bot already
        /// tethered, parks a current lease of a less important class that lies beyond the leash and is refused for one of the
        /// same or a more important class there ("正在做更急的"; for a tether offer <paramref name="siteSeconds"/> is the walk
        /// between the current lease's site and the offer's, compared with <paramref name="tetherLeash"/>, the tether kind's configured leash (NaN: <see cref="DefaultLeash"/>); siteSeconds NaN: unknown = beyond);
        /// 3 a tethered bot refuses far work and work beyond the leash (<paramref name="siteSeconds"/>: the walk from the
        /// task's site to the tethered room; NaN: unknown = beyond) in the tether's words, except Life work no untethered bot can
        /// take (<paramref name="alternatives"/> 0), which drops the tether (never a cover request: a guard for someone else's
        /// work saves no life by itself); 4 a reserve (standby) needs a free bot, and a reserve
        /// yields only to Life, Ship, care and work for a player (<see cref="BreaksReserve"/>; "留著待命"); 5 no current lease: granted; 6 outside an emergency a lease inside its
        /// minimum tenure is kept ("剛接手"; <see cref="TenureHolds"/>), else the task must be worth more than the current one with its stick
        /// (GrantAndPark; <see cref="HeldWorth"/>: the stick never crosses a class) or it is refused ("正在做更要緊的（X）").
        /// </summary>
        public static AdmitResult Admit(in WorkOffer offer, bool hasCurrent, in LeaseRow current, double now, float horizon,
            bool hasTether, in LeaseRow tether, float siteSeconds, int alternatives, float tetherLeash)
        {
            LeaseHold hold = WorkKinds.HoldOf(offer.Key.Kind);
            bool hasC = hasCurrent && (current.Hold == LeaseHold.Exclusive || current.Hold == LeaseHold.Reserve);
            if (hasC && current.Key.Equals(offer.Key)) { return new AdmitResult(AdmitVerdict.Grant, "已經在做"); }
            if (hasTether && tether.Key.Equals(offer.Key)) { return new AdmitResult(AdmitVerdict.Grant, "已經在顧"); }
            // 1. The bot's own needs never compete for exclusivity.
            if (hold == LeaseHold.Pinned) { return new AdmitResult(AdmitVerdict.Grant, "自己的事"); }
            string currentLabel = hasC ? WorkKinds.Label(current.Key.Kind) : "";
            // 2. A tether: one per bot; it parks only less important work beyond its leash.
            if (hold == LeaseHold.Tether)
            {
                if (hasTether) { return new AdmitResult(AdmitVerdict.Refuse, $"已經在顧{WorkKinds.Label(tether.Key.Kind)}"); }
                if (!hasC) { return new AdmitResult(AdmitVerdict.Grant, "有空"); }
                bool beyond = !(siteSeconds <= (float.IsNaN(tetherLeash) ? DefaultLeash : tetherLeash));
                if (!beyond) { return new AdmitResult(AdmitVerdict.Grant, $"就在附近，{currentLabel}照做"); }
                if (offer.Class < current.Class) { return new AdmitResult(AdmitVerdict.GrantAndPark, $"先顧{WorkKinds.Label(offer.Key.Kind)}，{currentLabel}暫停", current.Key); }
                return new AdmitResult(AdmitVerdict.Refuse, "正在做更急的");
            }
            // 3. A tethered bot stays within its leash; only a life nobody else can save drops the tether.
            if (hasTether)
            {
                bool far = (offer.Needs & WorkNeeds.Far) != 0 || !(siteSeconds <= tether.Leash);
                if (far)
                {
                    if (offer.Class == WorkClass.Life && alternatives <= 0 && offer.Key.Kind != WorkKind.Cover)
                    {
                        return new AdmitResult(AdmitVerdict.GrantAndDropTether, $"沒有別人能去，先去救人（{WorkKinds.Label(tether.Key.Kind)}交出去）", tether.Key);
                    }
                    return new AdmitResult(AdmitVerdict.Refuse, TetherWords(tether));
                }
            }
            // 4. Reserves.
            if (hold == LeaseHold.Reserve && hasC) { return new AdmitResult(AdmitVerdict.Refuse, "在做別的"); }
            if (hasC && current.Hold == LeaseHold.Reserve)
            {
                if (BreaksReserve(offer)) { return new AdmitResult(AdmitVerdict.GrantAndPark, $"先去{WorkKinds.Label(offer.Key.Kind)}，待命暫停", current.Key); }
                return new AdmitResult(AdmitVerdict.Refuse, "留著待命");
            }
            // 5. Nothing held.
            if (!hasC) { return new AdmitResult(AdmitVerdict.Grant, "有空"); }
            // 6. Tenure, then worth against the current lease with its stick.
            if (TenureHolds(offer, current, now)) { return new AdmitResult(AdmitVerdict.Refuse, "剛接手"); }
            if (WorthOf(offer, horizon) > HeldWorth(current))
            {
                return new AdmitResult(AdmitVerdict.GrantAndPark, $"{WorkKinds.Label(offer.Key.Kind)}比較要緊，{currentLabel}暫停", current.Key);
            }
            return new AdmitResult(AdmitVerdict.Refuse, $"正在做更要緊的（{currentLabel}）");
        }

        /// <summary>
        /// A held lease's worth with its stick (what a new task must beat to take the bot): the stick raises only the part
        /// within the class (value and clock, capped at 999), so a held task never outranks a task of a more important
        /// class (the whole worth times 1.3 would let a working Ship lease beat every Life task).
        /// </summary>
        public static float HeldWorth(in LeaseRow lease)
        {
            float floor = (6 - (int)lease.Class) * 1000f;
            float worth = float.IsNaN(lease.Worth) ? floor : lease.Worth;
            float within = Math.Max(0f, Math.Min(999f, worth - floor));
            return floor + Math.Min(999f, within * (1f + Stick(lease.State)));
        }

        /// <summary>What a tethered bot says when it refuses work beyond its leash ("在顧燃料留守，不能走遠").</summary>
        public static string TetherWords(in LeaseRow tether) => $"在顧{WorkKinds.Label(tether.Key.Kind)}，不能走遠";

        /// <summary>No presence for longer than the class allows (or <paramref name="parkAfter"/> when the kind sets its own): park it.</summary>
        public static bool ShouldPark(in LeaseRow lease, double now, float parkAfter = float.NaN) =>
            lease.State != LeaseState.Parked && now - lease.LastBeat > (float.IsNaN(parkAfter) ? ParkAfter(lease.Class) : parkAfter);

        /// <summary>
        /// 2.21.1 (4d): the seconds of an absence spell [<paramref name="from"/>, <paramref name="to"/>] that fall in the window
        /// of the last <paramref name="window"/> seconds before <paramref name="now"/> (0 when it ended before the window).
        /// </summary>
        public static double AbsentWithin(double from, double to, double now, float window)
        {
            if (double.IsNaN(from) || double.IsNaN(to)) { return 0.0; }
            double start = Math.Max(from, now - Math.Max(0f, window));
            double end = Math.Min(to, now);
            return end > start ? end - start : 0.0;
        }

        /// <summary>
        /// 2.21.1 (4d): a holder that came back at least once (<paramref name="resumes"/> ≥ 1) and was still absent more than
        /// <paramref name="budget"/> seconds in the window has overdrawn its absence budget: the lease is handed over (Stalled).
        /// One long absence without a resume is the class's park and expiry, as in 2.21.0.
        /// </summary>
        public static bool Overdrawn(double absentSeconds, int resumes, float budget) => resumes >= 1 && absentSeconds > budget;

        /// <summary>
        /// 2.21.1 (4f): the arrival watchdog's limit for a lease travelling to its site: <paramref name="factor"/> times the walk
        /// it had when it set out plus <paramref name="slack"/> seconds (+infinity: no walk known).
        /// </summary>
        public static float ArrivalLimit(float eta, float factor, float slack) =>
            float.IsNaN(eta) || float.IsInfinity(eta) ? float.PositiveInfinity : Math.Max(1f, factor) * Math.Max(0f, eta) + Math.Max(0f, slack);

        /// <summary>
        /// 2.21.1 (4f): travelling past the limit and no nearer for <paramref name="still"/> seconds (the chart's walk didn't
        /// shrink), while still more than <paramref name="near"/> seconds away (a fire hose or a welder works from the next room).
        /// </summary>
        public static bool Stuck(double travelled, float limit, double still, float walkNow, float near, float stillFor) =>
            travelled > limit && still >= stillFor && !(walkNow <= near);

        /// <summary>Parked (or never present) for longer than the class allows: it expires and the slot reopens.</summary>
        public static bool ShouldExpire(in LeaseRow lease, double now, float parkAfter = float.NaN, float expireAfter = float.NaN) =>
            now - lease.LastBeat > (float.IsNaN(parkAfter) ? ParkAfter(lease.Class) : parkAfter) + (float.IsNaN(expireAfter) ? ExpireAfter(lease.Class) : expireAfter);
    }
}
