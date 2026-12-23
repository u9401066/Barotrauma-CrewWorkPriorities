// 2.22.7 (K4, SPEC-2.22.7 §3.7 W1): the husk cure's crafting as a shared wave-2 board job (ErrandSource.HuskCure, 3). When
// to craft is the old rule (Craft, every stock look: a husk threat lately or someone infected, nothing under way, not
// waiting out a retry); who crafts is the board's (the old Crafter pick is the appraisal: an available medic, else the
// acting medic; the better medical skill is nearer, APPROX). Life when an infected crew member waits for the cure (the
// infection is a clock: one life at stake, APPROX as 2.22.6's explicit medical stakes S=1), else Rest with the stock
// priority as points. The dosing logic is unchanged (HuskMeds). Wiring (C0): App/BoardKinds.Logistics calls PublishCures.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K4): crafting husk cures as a shared wave-2 board job.</summary>
    internal static partial class Husks
    {
        /// <summary>The report's group of the cure job.</summary>
        private const string CureGroup = "解藥"; // 2.22.7 merge: the round line 雜務's group word (NOTES-K2 §3; was "屍化解藥")
        /// <summary>Seconds of appraisal per medical skill point short of 100 (APPROX: the old pick took the best medic).</summary>
        private const float SkillSeconds = 0.2f;

        /// <summary>The last stock look found the cure wanted (on the board; the grant decides what is made).</summary>
        private static ref bool cureDue => ref Mine.cureDue;
        /// <summary>2.22.7 recheck 3 (r3b-1): the last stock look (Count) found a finished cure waiting in one of our fabricators.</summary>
        private static ref bool cureWaiting => ref Mine.cureWaiting;
        /// <summary>The cure job (made once).</summary>
        private static ref BoardJob cureJob => ref Mine.cureJob;

        /// <summary>
        /// Once a second (BoardJobs.Sources): the cure job while the last look wanted it and nothing is under way. Key: the main
        /// sub (one crafting at a time, as before).
        /// </summary>
        internal static void PublishCures(double now)
        {
            if (!ChoreBoard.On || !Settings.Craft || !Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null || !CureWanted(now)) { return; }
            cureJob ??= new BoardJob
            {
                Appraise = (bot, offer) => AppraiseCure(bot),
                Can = IsCrafter,
                Act = ActCure,
                Wanted = () => ChoreBoard.On && (job != null ? job.Lease != null : fetch != null ? fetch.Lease != null : CureWanted(GameClock.Now)),
                Ended = (lease, end, why) => CureEnded(lease),
                Group = CureGroup,
                Closed = ChoreBoard.Counted, // 2.22.7 merge: a wave-2 job (capped, counted in 雜務, end refined)
            };
            bool life = needsCure.Count > 0;
            var key = new WorkKey(WorkKind.Job, Submarine.MainSub.ID, (int)ErrandSource.HuskCure);
            cureJob.Offer = life
                ? new WorkOffer(key, "合成屍化解藥（有人感染）", "Husks", LeaseRules.ClassValue(WorkClass.Life), cls: WorkClass.Life, ttl: 3f,
                    floor: true, stake: ChoreBoard.Life())
                : new WorkOffer(key, "合成屍化解藥（備用）", "Husks", LeaseRules.ClassValue(WorkClass.Support), cls: WorkClass.Support, ttl: 3f,
                    stake: ChoreBoard.Rest(Settings.StockPriority));
            BoardJobs.Publish(cureJob);
        }

        /// <summary>The cure is wanted and nothing of it is under way (no craft, batch or fetch), the retry wait over.</summary>
        private static bool CureWanted(double now) => cureDue && job == null && running == null && fetch == null && now >= nextCraft;

        /// <summary>
        /// The old Crafter test as an appraisal: an available medic, or the acting medic; managed, able. Seconds: the
        /// medical skill short of 100 (<see cref="SkillSeconds"/>), so the best medic is chosen first.
        /// </summary>
        private static Appraisal AppraiseCure(Character bot)
        {
            if (!ChoreBoard.Able(bot)) { return Appraisal.Blocked("不能去"); }
            if (job != null && job.Bot != bot) { return Appraisal.Blocked("別人在合成"); }
            if (!IsCrafter(bot)) { return Appraisal.Blocked("不是醫官"); }
            // 2.22.7 recheck 3 (r3b-1): the grant's own test (CraftFor): a managed trip at or above the cure's rank starts nothing.
            bool holder = (job != null && job.Bot == bot) || (fetch != null && fetch.Bot == bot);
            if (!holder && BusierThanCure((bot.AIController as HumanAIController)?.ObjectiveManager)) { return Appraisal.Blocked("在做更急的事"); }
            float skill = bot.GetSkillLevel(Tags.MedicalSkill);
            return new Appraisal(System.Math.Max(0f, 100f - skill) * SkillSeconds, false, 0f, default, 0f, 0f);
        }

        /// <summary>The cure's trip priority: the medical trips' while someone is infected, else the stock priority.</summary>
        private static float CurePriority => needsCure.Count > 0 ? Executor.Trips.MedicalTripPriority : Settings.StockPriority;

        /// <summary>2.22.7 recheck 3 (r3b-1): the bot's managed trip ranks at or above the cure's (CraftFor would start nothing).</summary>
        private static bool BusierThanCure(AIObjectiveManager manager) =>
            manager != null && Executor.Trips.Active(manager, out var busy) != null && Executor.Trips.PriorityFor(busy) >= CurePriority;

        /// <summary>The bot may craft the cure: one of the available medics, or the acting medic when there is none.</summary>
        private static bool IsCrafter(Character bot)
        {
            foreach (var c in WorldState.AvailableMedics)
            {
                if (c == bot) { return true; }
            }
            return bot == WorldState.ActingMedic && WorldState.IsAvailable(bot);
        }

        /// <summary>The grant: the crafter's part for the granted medic (collect, or make). Nothing started: no actuation (the plan's own wait applies).</summary>
        private static Actuation ActCure(BoardLease lease)
        {
            double now = GameClock.Now;
            if (!ChoreBoard.On || lease.Bot == null || !CureWanted(now)) { return null; }
            if (!CraftFor(lease.Bot, now, lease)) { return null; }
            cureDue = false;
            if (job != null && job.Lease == lease) { return ChoreBoard.Bound(job.Objective, (float)CraftRetry); }
            if (fetch != null && fetch.Lease == lease) { return ChoreBoard.Bound(fetch.Objective, (float)CraftRetry); }
            return null;
        }

        /// <summary>A cure lease ended: the craft or fetch is settled now (its objective is out of the medic's list).</summary>
        private static void CureEnded(BoardLease lease)
        {
            double now = GameClock.Now;
            if (job != null && job.Lease == lease)
            {
                job.Lease = null;
                SettleJob(now);
            }
            else if (fetch != null && fetch.Lease == lease)
            {
                fetch.Lease = null;
                SettleFetch(now);
            }
        }

        /// <summary>A settled craft's or fetch's board lease, if still live, is let go.</summary>
        private static void CureLetGo(BoardLease lease, string why)
        {
            if (lease != null && lease.Live) { Leases.Release(lease, LeaseEnd.Released, why); }
        }

        /// <summary>Round start: the board's side forgotten.</summary>
        private static void ResetCureBoard()
        {
            cureDue = false;
            cureWaiting = false;
            cureJob = null;
        }
    }
}
