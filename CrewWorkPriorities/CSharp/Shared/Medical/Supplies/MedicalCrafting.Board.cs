// 2.22.6 K4 (SPEC-2.22.6 §3.7, design B10, D4): medical crafting on the work board. The normal job (Rest layer, Support 40
// points, only when quiet: the 2.22.5 gate) is published from the module's ten-second look (Survey) and granted by the board;
// the old medic pick becomes its appraisal (a medic at home, not hurt, its standby or ward round only for a patient's
// medicine; seconds = the walk to the nearest fabricator + the top medicine's batch time at the bot's skill). The crisis job
// is MedicalCrafting.Crisis.cs, only with <CareFixes craftincrisis> on. Both only with the board's jobs on (OnBoard); 2.22.9
// (D1, rescueboard retired): the old pick is deleted, so with the board's jobs off the crew makes no medicine (vanilla).
// Wiring (C0, integrator): BoardJobs.Sources via App/BoardKinds.MedicalJobs.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Medical crafting on the board (2.22.6 §3.7, C8): the normal job and the crisis craft of the one missing remedy.</summary>
    internal static partial class MedicalCrafting
    {
        /// <summary>The crafting runs on the board: the board's jobs on (2.22.9 D1: else no crafting, vanilla).</summary>
        internal static bool OnBoard => BoardJobs.On;

        /// <summary>The report's group of the crafting jobs.</summary>
        private const string BoardGroup = "做藥";
        /// <summary>A grant that found nothing to start: the normal job is not offered again for this long.</summary>
        private const double IdleAfterEmptyGrant = 30.0;

        /// <summary>The last ten-second look found work for the normal job.</summary>
        private static ref bool normalWanted => ref Mine.normalWanted;
        /// <summary>Some of that work is a patient's medicine now (a medic standing by or on its round may take it).</summary>
        private static ref bool normalPatient => ref Mine.normalPatient;
        /// <summary>The most urgent medicine's recipe (the appraisal's batch time; null: only something to take out).</summary>
        private static ref FabricationRecipe normalRecipe => ref Mine.normalRecipe;
        /// <summary>The fabricators of the last look (the grant uses them).</summary>
        private static ref List<Fabricator> boardFabs => ref Mine.boardFabs;
        /// <summary>The deconstructors of the last look.</summary>
        private static ref List<Deconstructor> boardDecons => ref Mine.boardDecons;
        /// <summary>The normal job is not offered before this (a grant found nothing to start).</summary>
        private static ref double idleUntil => ref Mine.idleUntil;

        /// <summary>Once a second from the board jobs' sources: the normal job while it is wanted and quiet, and the crisis jobs.</summary>
        internal static void Publish(double now)
        {
            if (!OnBoard || !MedicalKnowledge.Settings.Craft || !Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            if (normalWanted && job == null && now >= idleUntil && MayCraft()) { PublishNormal(); }
            if (Fixes.CareCraftInCrisis.On) { PublishCrisis(now); }
        }

        /// <summary>
        /// The module's ten-second look on the board (quiet, no job under way): what is short or waiting in a machine. Only
        /// what the old pick's loop would start counts (not waiting out a retry, a device not over its round's count).
        /// </summary>
        private static void Survey(double now)
        {
            normalWanted = normalPatient = false;
            normalRecipe = null;
            Mine.direct = null;
            var (fabs, decons) = Fabrication.Machines();
            boardFabs = fabs;
            boardDecons = decons;
            if (now < idleUntil || (fabs.Count == 0 && decons.Count == 0)) { return; }
            normalWanted = Waiting(fabs, decons, now, out normalPatient);
            var targets = ingredient == null ? Targets(fabs) : new List<Target>();
            foreach (var t in targets)
            {
                if (!RoutineAllowed(t)) { continue; }
                if ((skip.TryGetValue(t.Item, out double until) && now < until) || !MayStart(started.GetValueOrDefault(t.Item), t.Need, MedicalKnowledge.IsReusable(t.Item))) { continue; }
                normalWanted = true;
                normalPatient |= t.Patient;
                if (normalRecipe == null && ItemPrefab.Prefabs.TryGet(t.Item, out var prefab))
                {
                    foreach (var r in prefab.FabricationRecipes.Values) { normalRecipe ??= r; }
                }
            }
            if (normalPatient) { SurveyDirect(targets, now); }
            else { Mine.directNote = null; }
        }

        /// <summary>
        /// Medicine in a machine that isn't running that the old pick would take out now (what our job left, or a remedy that
        /// sat <see cref="LeftFor"/> seconds with nobody at the machine); <paramref name="patient"/>: one is for a patient.
        /// The first-seen times are TryCollect's own (<see cref="sitting"/>).
        /// </summary>
        private static bool Waiting(List<Fabricator> fabs, List<Deconstructor> decons, double now, out bool patient)
        {
            patient = false;
            bool any = false;
            foreach (var f in fabs)
            {
                if (f.fabricatedItem == null) { any |= WaitingIn(f.Item, f.OutputContainer.Inventory, now, ref patient); }
            }
            foreach (var d in decons)
            {
                if (!d.IsActive) { any |= WaitingIn(d.Item, d.OutputContainer.Inventory, now, ref patient); }
            }
            return any;
        }

        /// <summary>One machine's output for <see cref="Waiting"/>.</summary>
        private static bool WaitingIn(Item machine, ItemInventory output, double now, ref bool patient)
        {
            if (output == null || output.Locked) { return false; }
            expected.TryGetValue(machine, out var left);
            if (left != null && now >= left.Until) { left = null; }
            bool any = false;
            foreach (var item in output.AllItems)
            {
                if (item.Removed || item.Condition <= 0f || !Fabrication.Ours(item)) { continue; }
                bool medicine = Remedy(item.Prefab);
                bool ours = left != null && (left.Prefab == null ? medicine : item.Prefab == left.Prefab);
                if (!ours && !medicine) { continue; }
                if (!sitting.TryGetValue(item, out double since)) { sitting[item] = since = now; }
                if (leftAlone.TryGetValue(item, out double until) && now < until) { continue; }
                if (!TakenOut(ours, medicine, machineInUse: false, now - since)) { continue; }
                any = true;
                patient |= ours && left.Patient;
            }
            return any;
        }

        /// <summary>The normal job (key: the main sub's stock): Rest layer, Support 40 points, sited at the first fabricator.</summary>
        private static void PublishNormal()
        {
            var key = new WorkKey(WorkKind.Job, Submarine.MainSub.ID, (int)ErrandSource.Crafting);
            int site = boardFabs != null && boardFabs.Count > 0 ? boardFabs[0].Item.CurrentHull?.ID ?? 0 : 0;
            var offer = NormalOffer(key, site, Mine.direct);
            BoardJobs.Publish(new BoardJob
            {
                Offer = offer,
                Appraise = AppraiseNormal,
                Act = ActNormal,
                Wanted = () => OnBoard && MayCraft() && (job == null || (job.CrisisFor == null && job.Lease != null && job.Lease.Key.Equals(key))),
                Ended = Ended,
                Group = BoardGroup,
                OwnWait = true, // 2.25.0: one key for every medicine; an empty grant waits IdleAfterEmptyGrant
            });
        }

        /// <summary>The medic's duty as the board sees it: standing by a patient, on its ward round, or free (the board leased it).</summary>
        private static Duty BoardDuty(Character c) =>
            (c.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective switch
            {
                AIObjectiveStandBy => Duty.Standby,
                AIObjectiveRounds => Duty.Round,
                _ => Duty.Free,
            };

        /// <summary>
        /// The old pick as an appraisal: a managed medic at home, able, not hurt and not needing care; while one carries what it
        /// salvaged, only that one; standing by or on its round only for a patient's medicine (<see cref="Takes"/>). Seconds: the
        /// running walk to the nearest fabricator plus the top medicine's batch time at this bot's skill (the skill preference).
        /// </summary>
        private static Appraisal AppraiseNormal(Character bot, WorkOffer offer)
        {
            if (!bot.IsBot || !bot.IsMedic || !Config.IsManagedBot(bot) || !WorldState.IsAvailable(bot) || !HomeScope.IsHome(bot.Submarine)) { return Appraisal.Blocked("不是在船上的醫官"); }
            // A held personal pickup rejects another GetItem and would put every medic on the empty-grant cooldown.
            if (job == null && !normalPatient && StockTargets.AwaitingMedicine && bot.AIController is HumanAIController ai &&
                Executor.Trips.Kept<AIObjectiveGetItem>(ai.ObjectiveManager, Priority)) { return Appraisal.Blocked("手上那趟先拿完"); }
            if (carrier != null && carrier != bot && GameClock.Now < carrierUntil) { return Appraisal.Blocked("材料在另一位醫官身上"); }
            if (Casualty.IsWounded(bot) || MedicalKnowledge.NeedsCare(bot)) { return Appraisal.Blocked("自己受傷"); }
            if (offer.Needs == WorkNeeds.PatientMedicine && !ReadyForDirect(bot, offer)) { return Appraisal.Blocked("指定醫官或病患用藥需求已變更"); }
            if (!Takes(BoardDuty(bot), normalPatient, indirect: false)) { return Appraisal.Blocked("在顧病人或巡房（不是病人現在要的藥）"); }
            if (boardFabs == null || boardFabs.Count == 0) { return Appraisal.Blocked("沒有製造機"); }
            float walk = float.PositiveInfinity;
            bool exact = false;
            foreach (var f in boardFabs)
            {
                if (f.Item.CurrentHull == null) { continue; }
                float s = HullChart.Seconds(bot, f.Item.CurrentHull, running: true, out bool e);
                if (s < walk) { (walk, exact) = (s, e); }
            }
            if (float.IsInfinity(walk) || float.IsNaN(walk)) { return Appraisal.Blocked("走不到製造機"); }
            float batch = normalRecipe != null ? CraftSeconds(normalRecipe, null, bot, GameClock.Now) : 0f;
            if (float.IsNaN(batch) || float.IsInfinity(batch)) { batch = Weights.Default.DefaultWork; }
            return new Appraisal(walk + batch, exact, 0f, default, 0f, 0f);
        }

        /// <summary>
        /// The grant: the old pick's tail for the granted medic (take something out, else the most urgent medicine it may start).
        /// Nothing to start: no actuation (the lease is let go) and the job isn't offered for <see cref="IdleAfterEmptyGrant"/> s.
        /// </summary>
        private static Actuation ActNormal(BoardLease lease)
        {
            var bot = lease.Bot;
            double now = GameClock.Now;
            if (!OnBoard || job != null || boardFabs == null || bot?.AIController is not HumanAIController ai || !MayCraft()) { return null; }
            if (lease.Offer.Needs == WorkNeeds.PatientMedicine)
            {
                return StartDirect(lease, ai, now);
            }
            if (!StartFor(bot, ai, BoardDuty(bot), boardFabs, boardDecons, now) || job == null)
            {
                idleUntil = now + IdleAfterEmptyGrant;
                normalWanted = false;
                Log.Detail(LogArea.Medical, $"[CWP 醫療] {bot.Name} 接到做藥工作，但現在沒有能開始的（{IdleAfterEmptyGrant:0} 秒內不再派）", Color.LightBlue);
                return null;
            }
            return Bind(lease, job);
        }

        /// <summary>The started job is the lease's: the actuator watches the objective the job already added.</summary>
        private static Actuation Bind(BoardLease lease, Job j)
        {
            j.Lease = lease;
            var objective = j.Objective;
            return new Actuation { Make = (l, m) => objective, StallAfter = (float)Timeout };
        }

        /// <summary>
        /// A crafting lease ended. Done or failed by its objective: the module's next look settles the job (Follow: made, failed
        /// with its reason). Taken by the board (withdrawn when no longer quiet or needed, preempted, an order): put down, not
        /// a failure; the medicine is looked at again after <see cref="ShortRetry"/> seconds.
        /// </summary>
        private static void Ended(BoardLease lease, LeaseEnd end, string why)
        {
            var j = job;
            if (j == null || j.Lease != lease) { return; }
            double now = GameClock.Now;
            if (j.Objective.IsCompleted || lease.EndCause is EndCause.Failed or EndCause.Unreachable or EndCause.Stalled or EndCause.NoShow)
            {
                nextUpdate = now;
                return;
            }
            job = null;
            Wait(j, now + ShortRetry);
            Log.Detail(LogArea.Medical, $"[CWP 醫療] {j.Bot.Name} 先放下「{Verb(j.Kind)} {Name(j.Item)}」：工作板收回（{why}），{ShortRetry:0} 秒後再看", Color.LightBlue);
        }
    }
}
