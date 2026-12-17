using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1 (S1, &lt;DamageFixes openoffers&gt;): the damage-control threats nobody was sent to are on the work board's feed as
    /// open, read-only offers (WorkOffer.Advisory, key Sub WorkKey.OpenSub(duty)): a breach the dispatch found no hand for, a fire
    /// no team member holds. Nobody is granted them; the dispatch and the fire team still decide. The backlog and the
    /// clock watch see them, and the dispatch's plan line lists the jobs left without a hand. Off: 2.21.0 (only claimed
    /// work is on the feed).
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
        /// After the duties' leases: while the dispatch runs, each threat whose job has no hand now (no duty on it, hands
        /// needed: a job the seal guard defers or players weld needs none; the reactor's quota not taken), and each known fire
        /// no team member holds (damage control or not), is published as an open offer for 3 s with its clock;
        /// the ones published last second and not now are resolved (covered, or gone). "未派的威脅" is watched every second
        /// (the cases looked at, against the threats and fires there were) and sampled (the ones left open) while there is
        /// something to look at.
        /// </summary>
        private static void PublishOpen()
        {
            if (!Config.IsAuthority) { return; }
            openNow.Clear();
            openBuilt.Clear();
            if (Fixes.OpenOffers.On && WorkBoard.Active)
            {
                // The threats while the dispatch runs (it is the one that decides them; 2.22.2 damageboard: the board's own duty
                // offers stand for them); the fires whenever they burn.
                var covered = new HashSet<Job>(duties.Values.Select(a => a.Job));
                var threats = DamageControl.Threats;
                int count = On && !BoardDecides && threats.Count == openJobs.Count ? threats.Count : 0;
                for (int i = 0; i < count; i++)
                {
                    var job = openJobs[i];
                    if (covered.Contains(job) || job.Hands <= 0 || (job.Duty == Duty.Power && openOccupied > 0)) { continue; }
                    Build(OpenOffer(threats[i], job));
                }
                foreach (var hull in FireFighting.UncoveredFires()) { Build(FireOffer(hull)); }
                foreach (var offer in openBuilt.Values)
                {
                    WorkFeed.Publish(offer);
                    openNow.Add(offer.Key);
                }
                // Watched counts what was looked at (threats and burning rooms), not what was left open: a round where every
                // threat got a hand isn't "0 looked at"; how many were left open goes to the round's median and max.
                int looked = count + FireFighting.BurningRooms.Count;
                // The input is every threat and burning room: a calm round has none ("本回合沒有對象"); threats whose jobs
                // didn't line up (count 0) are flagged as miswired.
                Audit.Watched(Audit.Mechanism.Dispatch, "未派的威脅", looked, (On && !BoardDecides ? threats.Count : 0) + FireFighting.BurningRooms.Count);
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
        /// A threat's open offer: "破洞@壓載艙B" (sealing), "抽水@…", "製氧@…", "電力@…", "修理@…", with the threat's clock. Its
        /// sub-key names the duty (WorkKey.OpenSub): a pool and an idle pump in one room are two offers, not one.
        /// </summary>
        private static WorkOffer OpenOffer(DamageControl.Threat t, Job job)
        {
            var hull = t.Hull ?? t.Item?.CurrentHull ?? t.Gaps?.Select(g => g.linkedTo.OfType<Hull>().FirstOrDefault()).FirstOrDefault(h => h != null);
            int target = OpenTarget(t);
            string where = t.Item != null ? t.Item.Name : Awareness.RoomName(hull);
            string what = job.Duty switch
            {
                Duty.Seal => "破洞",
                Duty.Pumps => "抽水",
                Duty.Air => "製氧",
                Duty.Power => t.Kind == DamageControl.ThreatKind.Meltdown ? "反應爐過熱" : "電力",
                _ => "修理",
            };
            return new WorkOffer(new WorkKey(WorkKind.DamageDuty, target, WorkKey.OpenSub((int)job.Duty)), $"{what}@{where}", "Dispatch",
                LeaseRules.ClassValue(WorkClass.Ship), clock: float.IsNaN(t.Clock) ? float.PositiveInfinity : t.Clock, siteHull: hull?.ID ?? 0,
                cls: WorkClass.Ship, needs: job.Duty == Duty.Seal ? WorkNeeds.BothHands | WorkNeeds.Welder : WorkNeeds.None, ttl: 3f, floor: true, advisory: true);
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
        /// The plan line's jobs without a hand (openoffers on): sealing, pumps, oxygen and repairs the plan gave nobody
        /// ("封破洞→無人（壓載艙B 40 秒淹滿…）"), at most <see cref="UnassignedListed"/>.
        /// </summary>
        private static IEnumerable<string> Unassigned(List<Job> sorted, Dictionary<object, Job> plan)
        {
            if (!Fixes.OpenOffers.On) { return Enumerable.Empty<string>(); }
            var given = new HashSet<Job>(plan.Values);
            var left = sorted.Where(j => j.Duty is Duty.Seal or Duty.Pumps or Duty.Air or Duty.Device && j.Hands > 0 && !given.Contains(j)).ToList();
            var parts = left.Take(UnassignedListed).Select(j => $"{Name(j)}→無人（{j.Text}）").ToList();
            if (left.Count > UnassignedListed) { parts.Add($"另 {left.Count - UnassignedListed} 件沒人"); }
            return parts;
        }
    }
}
