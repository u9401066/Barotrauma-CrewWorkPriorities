using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1 (S1): the fires no team member holds are on the work board's feed as open, read-only offers (WorkOffer.Advisory,
    /// key Sub WorkKey.OpenSub(0)); nobody is granted them, the fire team still decides. The backlog and the clock watch see
    /// them, and the dispatch's plan line lists the jobs left without a hand. 2.22.9 (D-9.1): &lt;DamageFixes openoffers&gt; is
    /// retired (always on), and the threats' open offers, which stood only for P1's own dispatch (the board's duty offers
    /// stand for them), are deleted with it.
    /// </summary>
    internal static partial class Dispatch
    {
        /// <summary>The unassigned jobs the plan line lists at most.</summary>
        private const int UnassignedListed = 4;

        /// <summary>The open offers published at the last refresh (resolved when no longer published).</summary>
        private static readonly HashSet<WorkKey> openKeys = new HashSet<WorkKey>();
        /// <summary>The keys published this refresh (reused).</summary>
        private static readonly HashSet<WorkKey> openNow = new HashSet<WorkKey>();
        /// <summary>The open offers being built this refresh, one per key (two threats on one room: the sooner one).</summary>
        private static readonly Dictionary<WorkKey, WorkOffer> openBuilt = new Dictionary<WorkKey, WorkOffer>();
        /// <summary>This second's jobs, in the order of DamageControl.Threats (one per threat).</summary>
        private static List<Job> openJobs = new List<Job>();
        /// <summary>Players and ordered bots on the reactor this second (its quota is taken: the power job is covered).</summary>
        private static int openOccupied;

        /// <summary>Forgets the open offers (round start; the feed forgets its own entries).</summary>
        private static void ResetOpen()
        {
            openKeys.Clear();
            openNow.Clear();
            openBuilt.Clear();
            openJobs = new List<Job>();
            openOccupied = 0;
        }

        /// <summary>Keeps this second's jobs (one per threat, in its order) for the open offers.</summary>
        private static void KeepJobs(List<Job> jobs, int occupied)
        {
            openJobs = jobs;
            openOccupied = occupied;
        }

        /// <summary>
        /// After the duties' leases: each known fire no team member holds (damage control or not) is published as an open offer
        /// for 3 s with its clock; the ones published last second and not now are resolved (covered, or gone). "未派的威脅" is
        /// watched every second (the burning rooms looked at) and sampled (the ones left open) while there is something to look at.
        /// </summary>
        private static void PublishOpen()
        {
            if (!Config.IsAuthority) { return; }
            openNow.Clear();
            openBuilt.Clear();
            if (WorkBoard.Active)
            {
                foreach (var hull in FireFighting.UncoveredFires()) { Build(FireOffer(hull)); }
                foreach (var offer in openBuilt.Values)
                {
                    WorkFeed.Publish(offer);
                    openNow.Add(offer.Key);
                }
                // Watched counts what was looked at (burning rooms), not what was left open: a round where every fire got a hand
                // isn't "0 looked at"; how many were left open goes to the round's median and max. A calm round has none.
                int looked = FireFighting.BurningRooms.Count;
                Audit.Watched(Audit.Mechanism.Dispatch, "未派的威脅", looked, looked);
                if (looked > 0) { Audit.Sample(Audit.Mechanism.Dispatch, "未派的威脅", openNow.Count); }
            }
            foreach (var key in openKeys)
            {
                if (!openNow.Contains(key)) { WorkFeed.Resolve(key, WorkOutcome.Gone, "有人去了，或威脅沒了"); }
            }
            openKeys.Clear();
            openKeys.UnionWith(openNow);
        }

        /// <summary>Keeps the sooner of two open offers on one key.</summary>
        private static void Build(WorkOffer offer)
        {
            if (offer.Key.IsEmpty) { return; }
            if (openBuilt.TryGetValue(offer.Key, out var other) && !(offer.Clock < other.Clock)) { return; }
            openBuilt[offer.Key] = offer;
        }

        /// <summary>
        /// The target of a threat's open offer: its item, else its room, else the main sub (a buoyancy threat has only gaps).
        /// The clock watch uses the same rule, so it sees one candidate per threat.
        /// </summary>
        internal static int OpenTarget(DamageControl.Threat t) => t.Item?.ID ?? t.Hull?.ID ?? Submarine.MainSub?.ID ?? 0;

        /// <summary>
        /// A fire no team member holds: "火@引擎室", with the fire's clock (the proxy clock, or 60 s with fireclock off). Its source
        /// is the fire team's ("FireFighting"), which decides who goes, so the clock watch names 滅火隊 as the mechanism.
        /// </summary>
        private static WorkOffer FireOffer(Hull hull) =>
            new WorkOffer(new WorkKey(WorkKind.FireTeam, hull.ID, WorkKey.OpenSub(0)), $"火@{(HomeScope.PlaceOf(hull.Submarine) == HomePlace.Station ? "哨站" : "")}{Awareness.RoomName(hull)}",
                "FireFighting", LeaseRules.ClassValue(WorkClass.Ship), clock: FireFighting.ClockFor(hull), siteHull: hull.ID, cls: WorkClass.Ship,
                needs: WorkNeeds.BothHands, ttl: 3f, floor: true, advisory: true);

        /// <summary>
        /// The plan line's jobs without a hand: sealing, pumps, oxygen and repairs the plan gave nobody
        /// ("封破洞→無人（壓載艙B 40 秒淹滿…）"), at most <see cref="UnassignedListed"/>.
        /// </summary>
        private static IEnumerable<string> Unassigned(List<Job> sorted, Dictionary<object, Job> plan)
        {
            var given = new HashSet<Job>(plan.Values);
            var left = sorted.Where(j => j.Duty is Duty.Seal or Duty.Pumps or Duty.Air or Duty.Device && j.Hands > 0 && !given.Contains(j)).ToList();
            var parts = left.Take(UnassignedListed).Select(j => $"{Name(j)}→無人（{j.Text}）").ToList();
            if (left.Count > UnassignedListed) { parts.Add($"另 {left.Count - UnassignedListed} 件沒人"); }
            return parts;
        }
    }
}
