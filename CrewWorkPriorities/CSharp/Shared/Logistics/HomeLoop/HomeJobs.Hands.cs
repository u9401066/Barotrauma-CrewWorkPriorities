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
                Appraise = (who, offer) => AppraiseTidy(who, offer),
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

        /// <summary>A resident may put this thing away: he may touch it, a cabinet of the station takes it and opens for him, and he can walk there.</summary>
        private static Appraisal AppraiseTidy(Character who, WorkOffer offer)
        {
            if (Entity.FindEntityByID((ushort)offer.Key.Target) is not Item item || !StationHands.MayTouch(item)) { return Appraisal.Blocked("居民不碰這個"); }
            if (Storage.ContainerFor(who, item) is not Item to || to.Submarine != HomeScope.Station || !to.HasAccess(who)) { return Appraisal.Blocked("沒有他打得開的櫃子"); }
            return BoardJobs.ChoreAppraisal(who, item.CurrentHull, Weights.Default.DefaultWork, offer.Class);
        }
    }
}
