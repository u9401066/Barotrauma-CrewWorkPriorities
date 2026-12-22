// 2.22.7 (K4, SPEC-2.22.7 §3.7 W1): the ammo keeper's last claim (ErrandSource.AmmoKeeper, 2) as a shared wave-2 board job.
// The keeper's work (collect what our batches made, top up, merge, make boxes, shelve empties, scrap crates) stays its own
// chain, one job at a time, in the same peace-or-after-battle gate; the board picks who does it. One job "彈藥庫存" is
// offered while nothing is under way and there is something to do (2.23.1: HasWork); the grant runs the chain for the granted bot (PickBot returns it), the started job's
// objective is the lease's. A grant that finds nothing to start idles the offer for KeeperIdle seconds (MedicalCrafting's
// rule). Rest layer, Support class, the keeper's priority as points. The loader swaps stay the 2.22.2 pilot (AmmoStock.Board).
// Published from PublishJobs (App/BoardKinds.Jobs, the ammo pilot's slot): no App edit.
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K4): the ammo keeper's work as one shared board job.</summary>
    internal static partial class AmmoStock
    {
        /// <summary>A grant that found nothing to start: the keeper's job is not offered again for this long (s).</summary>
        private const double KeeperIdle = 30.0;
        /// <summary>A caregiver is this much farther on the appraisal (s; APPROX: the old pick's -20 for the medic).</summary>
        private const float KeeperCaregiverBias = 20f;
        /// <summary>A bot whose profile loads or cleans up is this much nearer (s; APPROX: the old pick's +15).</summary>
        private const float KeeperProfileBias = 10f;

        /// <summary>The bot a board grant runs the chain for (PickBot returns it; null: the old pick).</summary>
        private static Character granted;
        /// <summary>The grant's lease while the chain runs (Start takes it as the job's lease).</summary>
        private static BoardLease grantLease;
        /// <summary>The keeper's job is not offered before this (a grant found nothing).</summary>
        private static double keeperIdleUntil;
        /// <summary>2.23.1: the chain only looks whether it would start something (<see cref="HasWork"/>): nothing is started or said.</summary>
        private static bool probing;
        /// <summary>The keeper's board job (made once).</summary>
        private static BoardJob keeperJob;

        /// <summary>The keeper's work runs on the board (&lt;BoardFixes jobswave2&gt; and the board's jobs on).</summary>
        private static bool KeeperOnBoard => ChoreBoard.On;

        /// <summary>
        /// Once a second (from <see cref="PublishJobs"/>): the keeper's job while nothing is under way, the calm holds and the
        /// last grant didn't come back empty.
        /// </summary>
        private static void PublishKeeper(double now)
        {
            if (!KeeperOnBoard || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null || job != null || now < keeperIdleUntil || CalmOver()) { return; }
            keeperJob ??= new BoardJob
            {
                Appraise = (bot, offer) => AppraiseKeeper(bot),
                Act = ActKeeper,
                Wanted = KeeperWanted,
                Ended = (lease, end, why) => KeeperEnded(lease),
                Group = "砲彈", // 2.22.7 merge: the round line 雜務's group (NOTES-K2 §3)
                Closed = ChoreBoard.Counted,
            };
            var key = new WorkKey(WorkKind.Job, Submarine.MainSub.ID, (int)ErrandSource.AmmoKeeper);
            // 2.23.1 (play 12-22: 176 grants, one about every 30 s, came back with "現在沒有能做的"): looked before it is offered.
            if (!BoardJobs.Busy(key) && BoardJobs.Of(key) == null && !HasWork(now))
            {
                keeperIdleUntil = now + KeeperIdle;
                return;
            }
            keeperJob.Offer = new WorkOffer(key, "彈藥庫存：整理、補箱、做彈藥", "AmmoStock", LeaseRules.ClassValue(WorkClass.Support), cls: WorkClass.Support, ttl: 3f,
                stake: ChoreBoard.Rest(Settings.Priority));
            BoardJobs.Publish(keeperJob);
        }

        /// <summary>
        /// The keeper's chain would start something now, asked with the first bot that could take the job (none: not offered).
        /// Asked when the job is about to be offered, at most every <see cref="KeeperIdle"/> s while there is nothing to do.
        /// </summary>
        private static bool HasWork(double now)
        {
            Character bot = null;
            foreach (var c in Character.CharacterList)
            {
                if (AppraiseKeeper(c).Feasible) { bot = c; break; }
            }
            if (bot == null) { return false; }
            granted = bot;
            probing = true;
            try { return Chain(Submarine.MainSub, now); }
            finally
            {
                granted = null;
                probing = false;
            }
        }

        /// <summary>
        /// The old pick's test as an appraisal: able, aboard the main sub, not a gunner, no other CWP fetch going. Seconds: the
        /// old pick's preferences only (the work's place is chosen at the grant; APPROX).
        /// </summary>
        private static Appraisal AppraiseKeeper(Character bot)
        {
            if (!ChoreBoard.Able(bot) || !WorldState.IsAboard(bot, Submarine.MainSub) || Gunnery.IsGunner(bot)) { return Appraisal.Blocked("不在船上或在砲位"); }
            if (job != null && job.Bot != bot) { return Appraisal.Blocked("別人在做"); }
            if (job == null && Executor.Trips.Active(ManagerOf(bot), out _) != null) { return Appraisal.Blocked("在拿別的東西"); }
            float seconds = (WorldState.IsCaregiver(bot) ? KeeperCaregiverBias : 0f) + (KeeperProfile(bot) ? 0f : KeeperProfileBias);
            return new Appraisal(seconds, false, 0f, default, 0f, 0f);
        }

        /// <summary>The bot's profile loads or cleans up (the old pick's +15).</summary>
        private static bool KeeperProfile(Character bot)
        {
            var profile = Config.GetProfile(bot);
            if (profile == null) { return false; }
            foreach (var t in profile.Tasks)
            {
                if (t.Order == LoadItems || t.Order == CleanupItems) { return true; }
            }
            return false;
        }

        /// <summary>The grant: the keeper's chain for the granted bot. Nothing to start: no actuation, the offer idles.</summary>
        private static Actuation ActKeeper(BoardLease lease)
        {
            double now = Timing.TotalTime;
            var mainSub = Submarine.MainSub;
            if (!KeeperOnBoard || job != null || lease.Bot == null || mainSub == null || CalmOver()) { return null; }
            granted = lease.Bot;
            grantLease = lease;
            try { Chain(mainSub, now); }
            finally
            {
                granted = null;
                grantLease = null;
            }
            if (job == null || job.Lease != lease)
            {
                keeperIdleUntil = now + KeeperIdle;
                CrewWorkPriorities.Log.Detail(LogArea.Logistics, $"[CWP 彈藥庫存] {lease.Bot.Name} 接到彈藥庫存工作，但現在沒有能做的（{KeeperIdle:0} 秒內不再派）", Color.LightBlue);
                return null;
            }
            return ChoreBoard.Bound(job.Objective, (float)JobLimit);
        }

        /// <summary>Still wanted: the job under way is the lease's, or nothing is under way, the calm holds and the offer isn't idling.</summary>
        private static bool KeeperWanted()
        {
            if (!KeeperOnBoard || !Settings.Enabled) { return false; }
            if (job != null) { return job.Lease != null; }
            return Timing.TotalTime >= keeperIdleUntil && !CalmOver();
        }

        /// <summary>A keeper's lease ended: the job is settled now (its objective is out of the bot's list: done, failed or interrupted).</summary>
        private static void KeeperEnded(BoardLease lease)
        {
            if (job == null || job.Lease != lease) { return; }
            job.Lease = null;
            SettleJob(Timing.TotalTime);
        }

        /// <summary>A settled job's board lease, if still live, is let go (out of <see cref="job"/> next, so its Ended finds nothing).</summary>
        private static void KeeperLetGo(Job j)
        {
            var lease = j?.Lease;
            if (lease == null || !lease.Live) { return; }
            j.Lease = null;
            Leases.Release(lease, LeaseEnd.Released, "彈藥庫存工作結束");
        }

        /// <summary>Round start: the keeper's board side forgotten.</summary>
        private static void ResetKeeper()
        {
            granted = null;
            grantLease = null;
            probing = false;
            keeperIdleUntil = 0;
            keeperJob = null;
        }
    }
}
