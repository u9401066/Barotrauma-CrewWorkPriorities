// 2.26.2: the home jobs a resident of the station can do exactly as the crew's bot does: the job's own Start makes the
// objective, its own Ended tidies up. The station's tidying (Harbor.Tidy) is one: the station's loose things into the
// station's cabinets. A feature that needs more says so itself (HomeJob.Hand: Cleaning).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.26.2: the residents' share of the home jobs.</summary>
    internal static partial class HomeJobs
    {
        /// <summary>The feed's words while the residents are asked, and while one has the job.</summary>
        private const string AskWords = "先問哨站的居民", HandWords = "哨站的居民在做";

        /// <summary>How a resident does this job as it stands (null: he doesn't).</summary>
        private static HandPart HandFor(HomeJob job)
        {
            if (job.Place != HomePlace.Station || job.Start == null || HomeTasks.Of(job.Offer.Key) != HomeTask.Tidy) { return null; }
            return new HandPart
            {
                Open = () => ItemOf(job) is Item item && StationHands.MayTouch(item),
                Able = who => ItemOf(job) is Item item && Storage.ContainerFor(who, item) is Item to && to.Submarine == HomeScope.Station && to.HasAccess(who),
                Appraise = (who, offer) => BoardJobs.ChoreAppraisal(who, ItemOf(job)?.CurrentHull, Weights.Default.DefaultWork, offer.Class),
                Make = (who, manager) => job.Start(who),
                Ended = (who, run, done, why) =>
                {
                    if (done) { Finished++; }
                    if (done && job.Owner.Length > 0) { doneBy[job.Owner] = DoneBy(job.Owner) + 1; }
                    job.Ended?.Invoke(null, done ? LeaseEnd.Done : run?.Abandon == true && why == GaveUpWords ? LeaseEnd.Released : LeaseEnd.Preempted, why);
                },
            };
        }

        /// <summary>StationHands' words for a run that gave up by itself (a failure of the job, not of the moment).</summary>
        internal const string GaveUpWords = "做不下去";

        /// <summary>The thing a tidying job is about (null: gone).</summary>
        private static Item ItemOf(HomeJob job) => Entity.FindEntityByID((ushort)job.Offer.Key.Target) as Item;
    }
}
