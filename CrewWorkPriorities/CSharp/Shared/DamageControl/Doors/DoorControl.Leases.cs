using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.0 (phase 3): the door jobs (flood and fire doors) as leases. DoorControl still picks the bot; with &lt;Board
    /// claims&gt; on, the bot also holds a DoorJob lease on the door while its close-door objective is alive, so the board
    /// sees it (Admit parks a less important lease); the board ending the lease drops the job at the next pass (the door
    /// is given out again after the short wait). A refusal keeps the 2.20.7 job (journalled). Off: 2.20.7.
    /// </summary>
    internal static partial class DoorControl
    {
        /// <summary>A door against a flood or a fire is ship damage under way: the claim's offer carries a clock, so no mind declines it.</summary>
        private const float ClaimClock = 60f;

        /// <summary>The door jobs' leases.</summary>
        private static readonly ClaimBook book = new ClaimBook(WorkKind.DoorJob, Dropped);

        /// <summary>The door jobs' leases (the smoke check compares them with the jobs).</summary>
        internal static ClaimBook DoorClaims => book;

        /// <summary>The bot has a door job now (the smoke check).</summary>
        internal static bool HasJob(Character bot) => bot != null && jobs.Values.Any(j => j.Bot == bot && !j.LeaseEnded);

        /// <summary>Forgets the leases (round start: the board forgets its own).</summary>
        private static void ResetLeases() => book.Clear();

        /// <summary>After the jobs' pass: every job's bot holds its lease (claims on), the others' are released; off: nothing (2.20.7).</summary>
        private static void SyncLeases()
        {
            if (!Config.IsAuthority) { return; }
            if (!WorkBoard.IsOn(WorkKind.DoorJob))
            {
                if (book.Count > 0) { book.ReleaseAll(LeaseEnd.Reset, "關門不再登記租約"); }
                return;
            }
            WorkBoard.Guard(WorkKind.DoorJob, HoldJobs, book.Clear);
        }

        /// <summary>Asks for (or beats) each job's lease; releases the leases of bots whose job is over.</summary>
        private static void HoldJobs()
        {
            book.ReleaseUnless(HasJob, LeaseEnd.Done, "門的工作結束");
            foreach (var pair in jobs.ToList())
            {
                var door = pair.Key;
                var job = pair.Value;
                if (job.LeaseEnded || door?.Item == null || door.Item.Removed || !Config.IsManagedBot(job.Bot)) { continue; }
                var bot = job.Bot;
                var objective = job.Objective;
                var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
                var hull = door.Item.CurrentHull;
                var offer = new WorkOffer(new WorkKey(WorkKind.DoorJob, door.Item.ID), $"關門@{Doorways.Label(door)}", "DoorControl",
                    LeaseRules.ClassValue(WorkClass.Ship), clock: ClaimClock, siteHull: hull?.ID ?? 0, ttl: 3f);
                var need = new FreeNeed(WorkKind.DoorJob, WorkClass.Ship, float.NaN, hull, FreeFlags.Aboard, FreeClaims.Leased);
                book.Hold(bot, offer, need, "關門（照 2.20.7 的挑選）", objective, () => Executor.Alive(manager, objective));
            }
        }

        /// <summary>The board ended a door job's lease: the job is dropped at the next pass (as one no longer alive).</summary>
        private static void Dropped(Character bot, LeaseEnd end, string why)
        {
            foreach (var job in jobs.Values)
            {
                if (job.Bot == bot) { job.LeaseEnded = true; }
            }
        }
    }
}
