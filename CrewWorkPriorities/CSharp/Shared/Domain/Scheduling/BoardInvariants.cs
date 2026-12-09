// target: CrewWorkPriorities/CSharp/Shared/Domain/Scheduling/BoardInvariants.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP1 core-domain. Pure: BCL only, no game type, no clock.
// The checks here are real (not stubs): they are the referee every package's smoke check and the board's own
// production self-check call. WP1 may add checks; it must not weaken these. WP1 added: a pinned lease is held by the
// member its offer is pinned to; at most one incoming relief per task.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The board's state on plain values at one moment: what the smoke checks, the dumps and the self-check look at.</summary>
    internal sealed class BoardSnapshot
    {
        /// <summary>Game seconds when it was taken.</summary>
        public double Now;
        /// <summary>The effective minds strength (setting x Few(n)) at that moment.</summary>
        public float Strength;
        /// <summary>The open and leased tasks.</summary>
        public readonly List<WorkOffer> Offers = new List<WorkOffer>();
        /// <summary>The crew: managed bots and observed players.</summary>
        public readonly List<MemberRow> Members = new List<MemberRow>();
        /// <summary>The live leases.</summary>
        public readonly List<LeaseRow> Leases = new List<LeaseRow>();
        /// <summary>The last clearing's bids.</summary>
        public readonly List<BidRow> Bids = new List<BidRow>();
    }

    /// <summary>
    /// The board's invariants on a snapshot (DESIGN B.4): no bot holds two exclusive leases or two tethers, a player never
    /// holds a lease, one holder per task slot, every lease's holder is on the roster, an own need is held by its own
    /// member, at most one incoming relief per task, and at strength 0 no bid carries a personal term. Each violation is
    /// one line in Traditional Chinese naming who and what.
    /// </summary>
    internal static class BoardInvariants
    {
        /// <summary>Every violation in <paramref name="s"/>; empty when the board is sound.</summary>
        public static List<string> Check(BoardSnapshot s)
        {
            var problems = new List<string>();
            if (s == null) { return problems; }
            var members = new Dictionary<int, MemberRow>();
            foreach (var m in s.Members) { members[m.Id] = m; }
            var exclusive = new Dictionary<int, WorkKey>();
            var tether = new Dictionary<int, WorkKey>();
            var slots = new HashSet<(WorkKey, int)>();
            var relieving = new HashSet<WorkKey>();
            var pinnedTo = new Dictionary<WorkKey, int>();
            foreach (var o in s.Offers) { if (o.PinnedTo != 0 && !pinnedTo.ContainsKey(o.Key)) { pinnedTo[o.Key] = o.PinnedTo; } }
            foreach (var l in s.Leases)
            {
                // WP1 additions (never weakening the checks below): an own need is held only by its own member, one relief per task.
                if (l.Hold == LeaseHold.Pinned && pinnedTo.TryGetValue(l.Key, out int owner) && owner != l.MemberId)
                {
                    problems.Add($"{l.MemberId} 拿著別人自己的事 {l.Key}（只能是 {owner} 的）");
                }
                if (l.State == LeaseState.Relieving && !relieving.Add(l.Key)) { problems.Add($"工作 {l.Key} 同時有兩個接班的人"); }
                if (!members.TryGetValue(l.MemberId, out var m)) { problems.Add($"租約 {l.Key} 的持有者 {l.MemberId} 不在名冊上"); }
                else if (m.IsPlayer) { problems.Add($"玩家 {l.MemberId} 拿到了租約 {l.Key}（玩家只能被觀察，不能被指派）"); }
                if (l.Hold == LeaseHold.Exclusive && l.State != LeaseState.Parked && l.State != LeaseState.Relieving)
                {
                    if (exclusive.TryGetValue(l.MemberId, out var other)) { problems.Add($"{l.MemberId} 同時有兩個獨占租約：{other} 和 {l.Key}"); }
                    else { exclusive[l.MemberId] = l.Key; }
                }
                if (l.Hold == LeaseHold.Tether)
                {
                    if (tether.TryGetValue(l.MemberId, out var other)) { problems.Add($"{l.MemberId} 同時被兩處拴住：{other} 和 {l.Key}"); }
                    else { tether[l.MemberId] = l.Key; }
                }
                if (l.Hold != LeaseHold.Pinned && l.State != LeaseState.Relieving && !slots.Add((l.Key, 0)))
                {
                    problems.Add($"工作 {l.Key} 有兩個持有者");
                }
            }
            if (s.Strength <= 0f)
            {
                foreach (var b in s.Bids)
                {
                    if (b.Personal != 0f || b.Declined) { problems.Add($"性格強度 0 但 {b.MemberId} 對 {b.Key} 有個人加減 {b.Personal:0.##}{(b.Declined ? "（還拒絕了）" : "")}"); }
                }
            }
            return problems;
        }
    }
}
