// target: CrewWorkPriorities/CSharp/Shared/Domain/Scheduling/Sequencer.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP1 core-domain. Pure: BCL only, no game type, no clock.
// IMPL.md 3.5 and DESIGN Q.2: the agenda search (Sequencer.Search.cs) and the backlog forecast.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Whether an open task will be reached in time.</summary>
    internal enum BacklogStatus
    {
        /// <summary>Someone is on it or will be in time.</summary>
        Staffed,
        /// <summary>Someone will get to it, after its clock.</summary>
        Late,
        /// <summary>No bot's agenda reaches it (a player could).</summary>
        Unstaffed,
        /// <summary>It can't be done now (a missing tool, a hostile in the room, nobody with the skill), with the reason.</summary>
        Blocked,
        /// <summary>No clock: it ages and waits.</summary>
        Waiting,
    }

    /// <summary>One step of one bot's agenda: what it does when, in seconds from now.</summary>
    internal readonly struct AgendaRow
    {
        /// <summary>The bot.</summary>
        public readonly int MemberId;
        /// <summary>The task.</summary>
        public readonly WorkKey Key;
        /// <summary>Its place in the agenda (0 = now).</summary>
        public readonly int Step;
        /// <summary>Seconds from now it starts.</summary>
        public readonly float Start;
        /// <summary>Seconds from now it is done.</summary>
        public readonly float Finish;
        /// <summary>A task it left for something more urgent and comes back to (park and resume).</summary>
        public readonly bool Resume;

        /// <summary>Builds a step.</summary>
        public AgendaRow(int memberId, WorkKey key, int step, float start, float finish, bool resume = false)
        {
            MemberId = memberId;
            Key = key;
            Step = step;
            Start = start;
            Finish = finish;
            Resume = resume;
        }
    }

    /// <summary>One open task's forecast.</summary>
    internal readonly struct BacklogRow
    {
        /// <summary>The task.</summary>
        public readonly WorkKey Key;
        /// <summary>Its status.</summary>
        public readonly BacklogStatus Status;
        /// <summary>Seconds after its clock it will be reached (Late), else 0.</summary>
        public readonly float LateBy;
        /// <summary>Who reaches it first (0: nobody).</summary>
        public readonly int By;
        /// <summary>Why it is blocked or unstaffed (Traditional Chinese).</summary>
        public readonly string Reason;

        /// <summary>Builds a row.</summary>
        public BacklogRow(WorkKey key, BacklogStatus status, float lateBy = 0f, int by = 0, string reason = "")
        {
            Key = key;
            Status = status;
            LateBy = lateBy;
            By = by;
            Reason = reason ?? "";
        }
    }

    /// <summary>
    /// The small-crew sequence search (six bots or fewer): each bot's best eight tasks, every order of up to three of them,
    /// each scored with later tasks' clocks at their projected finish and the walks between sites, "come back and finish"
    /// as an ordinary candidate; bots plan in order of their best bid, each seeing what earlier ones reserved; then the
    /// backlog forecast (what is staffed, late, unstaffed, blocked) that the crew says out loud.
    /// </summary>
    internal static partial class Sequencer
    {
        /// <summary>Tasks per bot looked at.</summary>
        public const int Candidates = 8;
        /// <summary>Steps per agenda.</summary>
        public const int Depth = 3;
        /// <summary>Planning rounds (the second sees every reservation of the first).</summary>
        public const int Rounds = 2;
        /// <summary>More bots than this: no agenda (the board calls the search for small crews only).</summary>
        public const int MaxBots = 16;

        /// <summary>
        /// The agendas of the bots (advisory in 2.21.0: cwp_board who, the backlog). <paramref name="travel"/>(fromHull,
        /// toHull) gives walking seconds between rooms (the chart); <paramref name="work"/>(memberId, key) the seconds of
        /// work (+infinity: a station held until relieved, which can only be the last step). Each bot's candidates are its
        /// best <see cref="Candidates"/> bids that aren't declined, aren't someone else's own need and aren't held by another
        /// bot, plus its parked leases ("come back and finish"); a step scores its value, urgency and personal term minus
        /// the bot's time (walk and work) and what arriving after its clock loses, its own current task raised by its stick.
        /// Bots plan in order of their best candidate, <see cref="Rounds"/> rounds, each seeing the others' reservations.
        /// </summary>
        public static List<AgendaRow> Plan(IReadOnlyList<WorkOffer> offers, IReadOnlyList<MemberRow> members, IReadOnlyList<BidRow> bids,
            IReadOnlyList<LeaseRow> leases, Func<int, int, float> travel, Func<int, WorkKey, float> work)
        {
            var agenda = new List<AgendaRow>();
            if (offers == null || members == null || bids == null || offers.Count == 0) { return agenda; }
            var offerOf = new Dictionary<WorkKey, WorkOffer>();
            foreach (var o in offers) { if (!o.Key.IsEmpty && !offerOf.ContainsKey(o.Key)) { offerOf[o.Key] = o; } }
            var bots = new List<MemberRow>();
            var seen = new HashSet<int>();
            foreach (var m in members) { if (m.Assignable && seen.Add(m.Id)) { bots.Add(m); } }
            if (bots.Count == 0 || bots.Count > MaxBots) { return agenda; }
            bots.Sort((a, b) => a.Id.CompareTo(b.Id));
            var holders = new Dictionary<WorkKey, List<int>>();
            if (leases != null)
            {
                foreach (var l in leases)
                {
                    if (l.State == LeaseState.Parked || l.State == LeaseState.Relieving) { continue; }
                    if (!holders.TryGetValue(l.Key, out var list)) { holders[l.Key] = list = new List<int>(); }
                    if (!list.Contains(l.MemberId)) { list.Add(l.MemberId); }
                }
            }
            var plans = new List<Bot>();
            foreach (var m in bots)
            {
                var bot = new Bot(m, Choices(m, offerOf, bids, leases, holders));
                if (bot.Choices.Count > 0) { plans.Add(bot); }
            }
            plans.Sort((a, b) => a.Best != b.Best ? b.Best.CompareTo(a.Best) : a.Member.Id.CompareTo(b.Member.Id));
            for (int round = 0; round < Rounds; round++)
            {
                foreach (var bot in plans)
                {
                    var reserved = new Dictionary<WorkKey, int>();
                    foreach (var pair in holders)
                    {
                        foreach (int h in pair.Value) { if (h != bot.Member.Id) { Count(reserved, pair.Key); } }
                    }
                    foreach (var other in plans)
                    {
                        if (other == bot) { continue; }
                        foreach (int i in other.Chosen) { if (!Holds(holders, other.Choices[i].Offer.Key, other.Member.Id)) { Count(reserved, other.Choices[i].Offer.Key); } }
                    }
                    bot.Chosen = Search(bot, reserved, travel, work);
                }
            }
            foreach (var bot in plans) { Rows(bot, travel, work, agenda); }
            return agenda;
        }

        /// <summary>
        /// The forecast for every open task: Staffed when a lease (not parked) holds it, an agenda reaches it inside its
        /// clock or a player is observed doing that kind of work at its target or site; Late by how much an agenda misses the clock; a parked
        /// lease's task without a clock stays Staffed (its holder comes back), with a clock it is Unstaffed until an agenda
        /// resumes it; Waiting without a clock; Unstaffed otherwise. Blocked rows are the board's (the feed's Blocked
        /// entries, left out of <paramref name="offers"/>).
        /// </summary>
        public static List<BacklogRow> Forecast(IReadOnlyList<WorkOffer> offers, IReadOnlyList<AgendaRow> agenda, IReadOnlyList<LeaseRow> leases,
            IReadOnlyList<MemberRow> members)
        {
            var rows = new List<BacklogRow>();
            if (offers == null) { return rows; }
            var done = new HashSet<WorkKey>();
            foreach (var offer in offers)
            {
                if (!done.Add(offer.Key)) { continue; }
                rows.Add(ForecastOne(offer, agenda, leases, members));
            }
            return rows;
        }

        /// <summary>One task's forecast (see <see cref="Forecast"/>).</summary>
        private static BacklogRow ForecastOne(in WorkOffer offer, IReadOnlyList<AgendaRow> agenda, IReadOnlyList<LeaseRow> leases, IReadOnlyList<MemberRow> members)
        {
            int parkedBy = 0;
            if (leases != null)
            {
                foreach (var l in leases)
                {
                    if (!l.Key.Equals(offer.Key)) { continue; }
                    if (l.State != LeaseState.Parked) { return new BacklogRow(offer.Key, BacklogStatus.Staffed, 0f, l.MemberId); }
                    if (parkedBy == 0) { parkedBy = l.MemberId; }
                }
            }
            // A player already at it (now, so inside any clock): what it does must be this kind of work, at this target
            // (a player welding in a room doesn't staff the patient lying there).
            if (members != null)
            {
                foreach (var m in members)
                {
                    if (!m.IsPlayer || m.DoingTarget == 0 || !Serves(m.Doing, offer.Key.Kind)) { continue; }
                    if (m.DoingTarget == offer.Key.Target || m.DoingTarget == offer.SiteHull) { return new BacklogRow(offer.Key, BacklogStatus.Staffed, 0f, m.Id, "玩家在做"); }
                }
            }
            bool found = false;
            AgendaRow first = default;
            if (agenda != null)
            {
                foreach (var a in agenda)
                {
                    if (a.Key.Equals(offer.Key) && (!found || a.Start < first.Start || (a.Start == first.Start && a.MemberId < first.MemberId))) { first = a; found = true; }
                }
            }
            if (found)
            {
                if (!offer.HasClock || first.Start <= offer.Clock) { return new BacklogRow(offer.Key, BacklogStatus.Staffed, 0f, first.MemberId); }
                return new BacklogRow(offer.Key, BacklogStatus.Late, first.Start - offer.Clock, first.MemberId, "趕不上");
            }
            if (parkedBy != 0)
            {
                return offer.HasClock ? new BacklogRow(offer.Key, BacklogStatus.Unstaffed, 0f, 0, "做的人暫停中")
                    : new BacklogRow(offer.Key, BacklogStatus.Staffed, 0f, parkedBy, "暫停中，會回來");
            }
            return offer.HasClock ? new BacklogRow(offer.Key, BacklogStatus.Unstaffed, 0f, 0, "沒有人排到") : new BacklogRow(offer.Key, BacklogStatus.Waiting);
        }

        /// <summary>Whether what a player is observed doing is this kind of work (the helm, a gun or the watch, the reactor, a patient, a breach).</summary>
        private static bool Serves(PlayerDoing doing, WorkKind kind) => doing switch
        {
            PlayerDoing.Helm => kind == WorkKind.Helm,
            PlayerDoing.Turret => kind == WorkKind.Gun || kind == WorkKind.Watch,
            PlayerDoing.Reactor => kind == WorkKind.Fuel,
            PlayerDoing.Patient => kind == WorkKind.Treat || kind == WorkKind.Carry || kind == WorkKind.Help,
            PlayerDoing.Welding or PlayerDoing.Repairing => kind == WorkKind.DamageDuty,
            _ => false,
        };
    }
}
