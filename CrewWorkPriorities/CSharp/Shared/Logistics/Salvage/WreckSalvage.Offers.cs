// 2.22.7 recheck 2 (r2b-3, SPEC-2.22.7 §11 "no allocations in the publishers' per-second paths"): the salvage jobs, cached per
// key (the lead item's or the item's id) as the other wave-2 sources do (BoardJobs.JobCache): the board job and its closures
// are built once, the bundle is taken over in place, the label is rebuilt only when the bundle's size changes, and each
// republish only gives the job a new offer (a struct). Moved here from WreckSalvage.Sites.cs (OfferSite) and
// WreckSalvage.Jobs.cs (Offer).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (§3.9): the salvage jobs' offers, cached per key.</summary>
    internal static partial class WreckSalvage
    {
        /// <summary>One cached salvage job: its board job (built once) and what it carries.</summary>
        private sealed class SalvageOffer
        {
            /// <summary>The board job (closures built once, over this state).</summary>
            public BoardJob Job;
            /// <summary>The wreck or ruin (a site job; null: an enemy vessel's item).</summary>
            public Submarine Site;
            /// <summary>The lead item (the key's).</summary>
            public Item Lead;
            /// <summary>An enemy vessel's item: the vessel's incident key.</summary>
            public int Vessel;
            /// <summary>A site job's bundle (the lead first), taken over in place.</summary>
            public readonly List<Item> Items = new List<Item>();
            /// <summary>The offer's label.</summary>
            public string Label;
            /// <summary>The bundle size the label was made for (-1: none yet).</summary>
            public int LabelFor = -1;
        }

        /// <summary>The site jobs by lead item id.</summary>
        private static BoardJobs.JobCache<SalvageOffer> siteOffers => Mine.siteOffers;
        /// <summary>The enemy vessels' item jobs by item id.</summary>
        private static BoardJobs.JobCache<SalvageOffer> itemOffers => Mine.itemOffers;

        /// <summary>One bundle's job (keyed by its lead item); <paramref name="bundle"/> is the publisher's scratch, copied in place.</summary>
        private static void OfferSite(Submarine site, List<Item> bundle)
        {
            var lead = bundle[0];
            if (!siteOffers.TryGet(lead.ID, out _, out var s) || s.Site != site || s.Lead != lead)
            {
                s = new SalvageOffer { Site = site, Lead = lead };
                var state = s;
                s.Job = new BoardJob
                {
                    Appraise = (bot, o) => AppraiseSite(bot, state.Site, state.Items),
                    Act = lease => ActSite(lease, state.Site, state.Items),
                    Wanted = () => SitesOn && !state.Lead.Removed && SalvageSites.Visited(state.Site),
                    Ended = (lease, end, why) => SiteEnded(lease, end, why),
                    Group = Group,
                };
                siteOffers.Add(lead.ID, s.Job, s);
            }
            if (!Same(s.Items, bundle))
            {
                s.Items.Clear();
                s.Items.AddRange(bundle);
            }
            if (s.LabelFor != s.Items.Count)
            {
                s.LabelFor = s.Items.Count;
                s.Label = $"拾回：{lead.Name}{(s.Items.Count > 1 ? $" 等 {s.Items.Count} 件" : "")}";
            }
            var key = new WorkKey(WorkKind.Job, lead.ID, (int)ErrandSource.WreckSalvage);
            float value = LeaseRules.ClassValue(WorkClass.Upkeep);
            // 2.22.7 review (ledger-7): the price points per item, the ledger's lives once per missing unit of the bundle.
            float points = 0f;
            foreach (var item in s.Items) { points += Points(item); }
            float lives = GapLives(s.Items);
            var stake = new Stake(Layer.Rest, 0f, 0f, Weights.Default.DefaultWork, prevented: lives, points: value + points + lives * PointsPerLife);
            s.Job.Offer = new WorkOffer(key, s.Label, "WreckSalvage", value, siteHull: HullOf(lead)?.ID ?? 0, cls: WorkClass.Upkeep, ttl: 3f, stake: stake);
            BoardJobs.Publish(s.Job);
        }

        /// <summary>One enemy vessel item's job (keyed by the item).</summary>
        private static void Offer(Item item, int vessel)
        {
            if (!itemOffers.TryGet(item.ID, out _, out var s) || s.Lead != item || s.Vessel != vessel)
            {
                s = new SalvageOffer { Lead = item, Vessel = vessel, Label = $"拾回：{item.Name}" };
                var state = s;
                s.Job = new BoardJob
                {
                    Appraise = (bot, o) => Appraise(bot, state.Lead),
                    Act = lease => Act(lease, state.Lead, state.Vessel),
                    Wanted = () => On && IncidentBook.State(IncidentKind.EnemyVessel, state.Vessel) == IncidentState.Closed && !state.Lead.Removed,
                    Ended = (lease, end, why) => Ended(lease, state.Lead, state.Vessel, end, why),
                    Group = Group,
                };
                itemOffers.Add(item.ID, s.Job, s);
            }
            var key = new WorkKey(WorkKind.Job, item.ID, (int)ErrandSource.WreckSalvage);
            float value = LeaseRules.ClassValue(WorkClass.Upkeep);
            var stake = new Stake(Layer.Rest, 0f, 0f, Weights.Default.DefaultWork, points: value + Points(item));
            s.Job.Offer = new WorkOffer(key, s.Label, "WreckSalvage", value, siteHull: (item.GetRootInventoryOwner() as Character)?.CurrentHull?.ID ?? item.CurrentHull?.ID ?? 0,
                cls: WorkClass.Upkeep, ttl: 3f, stake: stake);
            BoardJobs.Publish(s.Job);
        }

        /// <summary>Group bundles by the source site even after the lead item is picked up.</summary>
        internal static int SourceSite(WorkKey key)
        {
            var job = BoardJobs.Of(key);
            if (siteOffers.TryGet(key.Target, out var siteJob, out var site) && job == siteJob && site.Site != null) { return site.Site.ID; }
            if (itemOffers.TryGet(key.Target, out var itemJob, out var item) && job == itemJob) { return item.Vessel; }
            return 0;
        }

        /// <summary>The two lists hold the same items in the same order.</summary>
        private static bool Same(List<Item> a, List<Item> b)
        {
            if (a.Count != b.Count) { return false; }
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i]) { return false; }
            }
            return true;
        }
    }
}
