// 2.22.6 K1 (SPEC-2.22.6 §3.1 "Deferred steps (B9)", D-6.8, APPROX A45): a temporary remedy's definitive treatment is not
// forgotten once the Treat task is gone. A plan whose patient no longer has a Treat task but still has a deferred step that is
// not the surgeon's stays as a follow-up plan, and while the ship is calm it is a CareFollowUp BoardJob (Sub = ErrandSource.
// CareFollowUp 34) in the Rest layer at Weights.CareFollowUpPoints: the granted bot walks to the patient and is given them as
// its rescue target (the Treat grant's own path, Patients.GrantCare), so vanilla's rescue with CWP's rules does the treatment
// or hands over to Surgery. A deferred step with a running clock is part of the Treat task itself (Build). A visit
// that changed nothing isn't repeated at once. Published from the board jobs'
// sources (PublishFollowUps, wired in App/BoardKinds.MedicalJobs).
// 2.22.6 review (APPROX A61): a follow-up is offered only while some managed bot's vanilla rescue would take the patient
// (AIObjectiveRescueAll.IsValidTarget with CWP's postfixes; Ref R79: AIObjectiveRescueAll.cs IsValidTarget, API use;
// asked quietly, cached VanillaEvery seconds), else the walk would end with nothing done. A visit
// counts as done only when its original deferred step is gone afterwards; a visit that changed nothing is checked again
// after a bounded interval since supplies or access may have changed without a change in afflictions.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The follow-up plans and their CareFollowUp jobs (2.22.6 §3.1 B9).</summary>
    internal static partial class CarePlan
    {
        /// <summary>Backoff after an unchanged visit. Interruptions and changes only need a short settling interval.</summary>
        private const double FollowUpRetry = 300.0;
        private const double FollowUpSettle = 15.0;
        /// <summary>The follow-up's walk ends this close to the patient (Patients.HandoffRange: "at the patient").</summary>
        private const float FollowUpClose = Patients.HandoffRange;

        /// <summary>The cached job per patient id (a fresh offer each second, the job object reused).</summary>
        private static Dictionary<int, BoardJob> followJobs => Mine.followJobs;
        /// <summary>Seconds a "vanilla's rescue would take this patient" answer is kept.</summary>
        private const double VanillaEvery = 10.0;
        /// <summary>Per patient: the last vanilla answer and when it was asked.</summary>
        private static Dictionary<int, (bool Takes, double At)> vanillaTakes => Mine.vanillaTakes;

        /// <summary>Follow-up jobs published this round (the round line's 延後治療 x).</summary>
        internal static int FollowUps { get => Mine.FollowUps; private set => Mine.FollowUps = value; }

        /// <summary>Visits whose original deferred step was subsequently cleared.</summary>
        internal static int FollowUpsDone { get => Mine.FollowUpsDone; private set => Mine.FollowUpsDone = value; }

        /// <summary>
        /// A plan whose Treat task is gone: kept as a follow-up while the patient lives, is ours, and has a deferred step that
        /// isn't the surgeon's (read again with the slow facts); its steps and its one reason are kept up as for any plan.
        /// </summary>
        private static bool KeepAsFollowUp(Plan plan, double now)
        {
            var p = plan.Patient;
            if (p == null || p.Removed || p.IsDead || Patients.KindOf(p) == PatientKind.None) { return false; }
            SlowFacts(plan, now);
            if (!AnyFollowUp(plan)) { return false; }
            if (!plan.FollowUp)
            {
                TaskEnded(p.ID);
                plan.FollowUp = true;
                plan.LifeSince = double.NaN;
                plan.Life = false;
                plan.Advisory = false;
                plan.Clock = float.PositiveInfinity;
                plan.Stake = FollowUpStake();
                plan.NoHolderSince = double.NaN;
            }
            Steps(plan, float.PositiveInfinity, false);
            var key = FollowUpKey(p);
            string reason = PrimaryCare(p) ?? (Leases.Holder(key)?.Bot != null ? null
                : !CalmNow() ? "等平靜再做"
                : FollowWaiting(plan, now) ? "剛處理過，稍後再看"
                : !VanillaTakes(p, now) ? "原版急救看不出要做什麼"
                : "還沒有人接");
            SetWhy(plan, reason == null ? CareBlock.None : CareBlock.Board, reason, now);
            Said(plan, now);
            return true;
        }

        /// <summary>A deferred step that a bot can do (not the surgeon's).</summary>
        private static bool AnyFollowUp(Plan plan)
        {
            for (int i = 0; i < plan.Deferred.Count; i++)
            {
                if (!plan.Deferred[i].Surgical) { return true; }
            }
            return false;
        }

        /// <summary>The first deferred step a bot can do. Track it through movement even if the list is reordered.</summary>
        private static (Identifier Affliction, string Then, LimbType Limb) FirstFollowUp(Plan plan)
        {
            for (int i = 0; i < plan.Deferred.Count; i++)
            {
                var d = plan.Deferred[i];
                if (!d.Surgical) { return (d.Affliction, d.Then, d.Limb); }
            }
            return default;
        }

        /// <summary>The follow-up's stake (§3.2's last row): Rest layer, no lives, CareFollowUpPoints, d = WorkTreat; stated.</summary>
        private static Stake FollowUpStake() =>
            new Stake(Layer.Rest, 0f, 0f, Weights.Default.WorkTreat, points: Weights.Default.CareFollowUpPoints);

        /// <summary>A patient's follow-up job key (Job, the patient, ErrandSource.CareFollowUp).</summary>
        internal static WorkKey FollowUpKey(Character p) => new WorkKey(WorkKind.Job, p?.ID ?? 0, (int)ErrandSource.CareFollowUp);

        /// <summary>
        /// Calm (D-6.8): 2.22.10 (§3.6, D-10.6) the ship gate <see cref="ShipGate.Calm"/> (docked or cruising, no incident, no dead
        /// letter), read from ShipMode once a second (A-10.2); while the mode is not live, ShipMode.Gate answers from the radio's
        /// flags (recheck 2, r2b-1: ShipSignalSource.FlagGate): 2.22.9's fallback (no combat, not boarded, not unsettled) and,
        /// stricter than 2.22.9 (recheck 4, r4b-2), no damage team or fire team at work, as the live gate's "no incident" asks.
        /// </summary>
        private static bool CalmNow() => ShipMode.Gate(ShipGate.Calm);

        /// <summary>Care already taking priority over a follow-up. Recheck independently of the ten-second vanilla cache.</summary>
        internal static string PrimaryCare(Character p)
        {
            if (Surgery.HandsOn(p)) { return SurgeryWaits; }
            if (Patients.PlayerHolds(p, out _)) { return PlayerTreats; }
            return WorkFeed.TryGet(Patients.TreatKey(p), out var entry) && entry.IsLive ? entry.Offer.Label : null;
        }

        /// <summary>
        /// Once a second from the board jobs' sources (calm): each eligible follow-up plan's CareFollowUp job.
        /// A job not republished is withdrawn by BoardJobs.
        /// </summary>
        internal static void PublishFollowUps(double now)
        {
            if (plans.Count == 0 || !CalmNow()) { return; }
            foreach (var plan in plans.Values)
            {
                var p = plan.Patient;
                if (!plan.FollowUp || p == null || p.Removed || p.IsDead) { continue; }
                if (FollowWaiting(plan, now)) { continue; }
                string then = FirstFollowUp(plan).Then;
                if (string.IsNullOrEmpty(then) || PrimaryCare(p) != null || !VanillaTakes(p, now)) { continue; }
                if (!followJobs.TryGetValue(p.ID, out var job))
                {
                    if (followJobs.Count > 32) { followJobs.Clear(); }
                    followJobs[p.ID] = job = NewFollowUp(p);
                }
                job.Offer = new WorkOffer(FollowUpKey(p), $"延後治療 {p.Name}：{then}", "急救計畫", Weights.Default.CareFollowUpPoints,
                    siteHull: p.CurrentHull?.ID ?? 0, cls: WorkClass.Support, needs: WorkNeeds.BothHands, ttl: 3f, stake: FollowUpStake());
                if (BoardJobs.Publish(job) && published.Add(p.ID)) { FollowUps++; }
            }
        }

        /// <summary>The patients whose follow-up job was counted this round (once each until it ends).</summary>
        private static HashSet<int> published => Mine.published;

        /// <summary>A patient's follow-up job: the Treat appraisal for this patient, the walk to them as the act, wanted while the plan is a follow-up and calm.</summary>
        private static BoardJob NewFollowUp(Character p) => new BoardJob
        {
            Appraise = Patients.AppraiseCare,
            Act = lease => FollowUpAct(lease, p),
            Wanted = () => PendingVisit(p) != null,
            Ended = (lease, end, why) => FollowUpEnded(p, lease, end),
            Group = "延後治療",
            OwnWait = true,
        };

        /// <summary>A queued visit and a new grant must both yield when the patient's primary care changes.</summary>
        private static Plan PendingVisit(Character p) =>
            p != null && !p.Removed && !p.IsDead && Of(p) is Plan plan && plan.FollowUp && AnyFollowUp(plan) &&
            CalmNow() && !FollowWaiting(plan, GameClock.Now) && PrimaryCare(p) == null ? plan : null;

        /// <summary>
        /// A follow-up grant: the patient becomes the bot's rescue target (the Treat grant's path), the bot says so (chatter, calm
        /// only), and walks to them; done at the patient, stopped when the ship is no longer calm.
        /// </summary>
        private static Actuation FollowUpAct(BoardLease lease, Character p)
        {
            var bot = lease?.Bot;
            if (bot == null || PendingVisit(p) is not Plan plan) { return null; }
            var step = FirstFollowUp(plan);
            string then = step.Then;
            plan.FollowLease = lease;
            plan.Visit = null;
            Patients.GrantCare(lease);
            // 2.22.6 recheck 3 (r3b-1): medical.xml's then= is zh-TW only, so only the zh-TW care.deferred names it ([then]);
            // the English and zh-CN lines say "the treatment we put off" and the log line keeps the step.
            Speech.Say(bot, Talk.Chatter, Topic.Medic, Lines.Get("care.deferred", "我來幫[patient]做之前延後的[then]。", ("patient", p.Name), ("then", then)),
                $"cwpcaredeferred{p.ID}", 120f);
            Log.Key(LogArea.Medical, $"[CWP 急救] {p.Name} 的延後治療：{then} → {bot.Name} 去（休息層 {Weights.Default.CareFollowUpPoints:0} 點）", Microsoft.Xna.Framework.Color.LightBlue);
            return new Actuation
            {
                Make = (l, manager) => new AIObjectiveGoTo(p, bot, manager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f,
                    minimumCloseEnoughDistance: FollowUpClose) { PriorityGetter = FollowUpPriority },
                Done = l => Reached(bot, p, l, step),
                Abort = l => p.Removed || p.IsDead ? "病人不在了" : CalmNow() ? null : "船上有狀況，延後治療等平靜",
            };
        }

        /// <summary>Arrival finishes the walk. The patient's next fresh assessment verifies the original step separately.</summary>
        private static bool Reached(Character bot, Character p, BoardLease lease, (Identifier Affliction, string Then, LimbType Limb) step)
        {
            if (bot == null || p == null || p.Removed || p.IsDead || Of(p) is not Plan plan || plan.FollowLease != lease) { return false; }
            if (Microsoft.Xna.Framework.Vector2.Distance(bot.WorldPosition, p.WorldPosition) > FollowUpClose) { return false; }
            plan.Visit = step;
            return true;
        }

        /// <summary>The follow-up walk's priority: the ward round's (a calm medical chore).</summary>
        private static float FollowUpPriority() => Rounds.Priority;

        /// <summary>
        /// Ignore callbacks from a replaced grant. No stale wait or visit can carry over to a new patient.
        /// </summary>
        private static void FollowUpEnded(Character p, BoardLease lease, LeaseEnd end)
        {
            if (p == null || Of(p) is not Plan plan || plan.FollowLease != lease) { return; }
            plan.FollowLease = null;
            plan.FollowEnded = GameClock.Now;
            published.Remove(p.ID);
            if (end != LeaseEnd.Done) { plan.Visit = null; }
            if (plan.Visit == null) { return; }
            plan.VisitPrint = MedStock.Fingerprint(p);
            plan.FactsAt = double.NegativeInfinity;
        }

        /// <summary>Another step at the head of the list is not evidence that the visited one cleared.</summary>
        internal static bool VisitCleared(Plan plan)
        {
            if (plan.FollowLease != null || plan.VisitConditionActive || plan.Visit is not { } visit) { return false; }
            foreach (var d in plan.Deferred)
            {
                if (d.Affliction == visit.Affliction && d.Limb == visit.Limb) { return false; }
            }
            return true;
        }

        /// <summary>Accept each confirmed visit only once.</summary>
        private static void VisitResult(Plan plan)
        {
            if (plan.Patient?.CharacterHealth == null || plan.Patient.Removed || plan.Patient.IsDead || !VisitCleared(plan)) { return; }
            string then = plan.Visit.Value.Then;
            plan.Visit = null;
            FollowUpsDone++;
            Log.Detail(LogArea.Medical, $"[CWP 急救] {plan.Patient.Name} 的延後治療做完了：{then}", Microsoft.Xna.Framework.Color.LightBlue);
        }

        /// <summary>Changed conditions, interruption or a cleared step all permit the next visit after the short delay.</summary>
        internal static bool FollowWaiting(Plan plan, double now) =>
            plan.FollowLease == null && now - plan.FollowEnded < (plan.Visit.HasValue && plan.VisitPrint == plan.Print ? FollowUpRetry : FollowUpSettle);

        /// <summary>
        /// Some managed bot's vanilla rescue would take <paramref name="p"/> (IsValidTarget with CWP's postfixes, asked
        /// quietly); the answer is kept VanillaEvery seconds (vanilla's test allocates; this is no per-tick path).
        /// </summary>
        private static bool VanillaTakes(Character p, double now)
        {
            if (vanillaTakes.TryGetValue(p.ID, out var known) && now - known.At < VanillaEvery) { return known.Takes; }
            bool takes = false;
            RescueGate.Quiet = true;
            try
            {
                foreach (var bot in Character.CharacterList)
                {
                    if (bot == p || bot.IsDead || bot.IsIncapacitated || !Config.IsManagedBot(bot)) { continue; }
                    if (AIObjectiveRescueAll.IsValidTarget(p, bot, out _)) { takes = true; break; }
                }
            }
            catch (Exception e) { ModLog.Error("CarePlan.VanillaTakes", e); }
            finally { RescueGate.Quiet = false; }
            if (vanillaTakes.Count > 64) { vanillaTakes.Clear(); }
            vanillaTakes[p.ID] = (takes, now);
            return takes;
        }
    }
}
