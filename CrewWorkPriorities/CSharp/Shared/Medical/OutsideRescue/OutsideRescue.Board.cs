// 2.22.6 K3 (SPEC-2.22.6 §3.6, §4.3, design A7; contract C0). With the board's jobs on, a
// crewmate down in the water is one Life BoardJob (Sub = ErrandSource.OutsideRescue 24, Target = the patient): S = 1 (every
// life the same), the patient's q (CarePlan.LifeOf), d = WorkCarry, the patient's clock (CarePlan.ClockOf). The appraisal is
// the 2.22.5 pick's rules as blocks (managed, both hands, not hurt, no escort order, a suit worn or to be had: "沒有潛水衣")
// and the way as seconds: the walk to the exit (a retry's chosen one, else the best one not failed this run) and the straight
// swim to the patient (HullChart, as the water party's way, APPROX A30), plus the suit-up, with the outside risk
// (HazardMap.AppraiseOutside) within the Life cap. The act is the existing AIObjectiveOutsideRescue (OutsideRescue.Grant.cs;
// run mode with <CareFixes outsideretry> on: its failures go to the run, OutsideRescue.Run.cs). 2.22.9 (D1): rescueboard is
// retired; the 2.22.5 own pick and its RosterSweep claim are deleted. Wiring (C0, integrator): App/BoardKinds.MedicalJobs.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The outside rescue on the board (2.22.6 §3.6, C7): its job, its run machine and the round's counts.</summary>
    internal static partial class OutsideRescue
    {
        /// <summary>Retries (another exit, or an approach from outside) this round (the round line's r).</summary>
        internal static int Retries { get => Mine.Retries; private set => Mine.Retries = value; }

        /// <summary>Runs given up this round, each with a line and a reason (the round line's g).</summary>
        internal static int GaveUp { get => Mine.GaveUp; private set => Mine.GaveUp = value; }

        /// <summary>Runs that ended without a line or a reason this round (self-check 出艙救援 (a): must stay 0).</summary>
        internal static int Silent { get => Mine.Silent; private set => Mine.Silent = value; }

        /// <summary>
        /// Putting on a suit aboard before the exit (APPROX, as Boarding.Water's SuitUpSeconds: the fetch is a walk the chart
        /// does not know).
        /// </summary>
        private const float SuitUpSeconds = 10f;
        /// <summary>Two exits whose outside risks differ by less than this rank by time alone (APPROX A54).</summary>
        private const float RiskBand = 0.05f;

        /// <summary>The rescue goes through the board: the board's jobs on (2.22.9, D1: off or isolated, nobody is sent by CWP: vanilla).</summary>
        private static bool OnBoard => BoardJobs.On;

        /// <summary>The ways out of the crew subs with an opening to the sea, read each second while a run is live.</summary>
        private static List<Hull> exits => Mine.exits;

        /// <summary>
        /// Once a second from the board jobs' sources (only while they are on: the off or isolated case is Update's, r4b-1):
        /// new runs for crewmates down outside, each run's second, the jobs.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!OnBoard || !Config.Enabled || !Settings.Enabled || !Config.IsAuthority || Submarine.MainSub == null)
            {
                if (runList.Count > 0) { CancelRuns("出艙救援不經工作板了"); }
                PruneQuiet(false);
                return;
            }
            bool machine = Fixes.CareOutsideRetry.On;
            PruneQuiet(machine);
            foreach (var patient in Character.CharacterList)
            {
                if (runs.ContainsKey(patient) || jobs.ContainsKey(patient) || !IsCandidate(patient, out _)) { continue; }
                if (cooldowns.TryGetValue(patient, out var cooldown) && now < cooldown.Until) { continue; }
                // Only what the crew knows about; someone dragging the patient already has them; escorts out there handle it.
                if (!CrewKnows(patient) || patient.SelectedBy != null || Escort.Handles(patient)) { continue; }
                Begin(patient, machine, now);
            }
            if (runList.Count == 0) { return; }
            ReadExits();
            stepping.Clear();
            stepping.AddRange(runList);
            foreach (var run in stepping)
            {
                if (!run.Ended) { Step(run, machine, now); }
            }
            stepping.Clear();
        }

        /// <summary>The crew subs' exits with a sea opening (Escort.IsExit, AIObjectiveLeaveSub.SeaGap).</summary>
        private static void ReadExits()
        {
            exits.Clear();
            foreach (var hull in Hull.HullList)
            {
                if (hull == null || hull.Removed || !WorldState.IsCrewSub(hull.Submarine) || !Escort.IsExit(hull)) { continue; }
                if (AIObjectiveLeaveSub.SeaGap(hull) != null) { exits.Add(hull); }
            }
        }

        /// <summary>
        /// One run's second: the patient's own changes end it (dead, up, inside, taken by someone else); then the machine
        /// (Waiting's cover, Grip, Threat with nobody out, the horizons as Lost) or the 2.22.5 waits; then the job.
        /// </summary>
        private static void Step(Run run, bool machine, double now)
        {
            var patient = run.Patient;
            if (run.Machine != machine) { End(run, RunEnd.Cancelled, "出艙救援換路的設定改了"); return; }
            if (patient.Removed || patient.IsDead) { End(run, RunEnd.Over, "傷患已經死亡"); return; }
            if (!Players.Helpless(patient)) { End(run, RunEnd.Over, "傷患已經恢復行動"); return; }
            // Consolidation review walk-1/fresh-1: a rescuer knocked down has its lease's end taken now (the spot where it went
            // down, back to Waiting with a hostile near), not 2+ s later while the board grants the next one into the hostile.
            Settle(run);
            if (run.Ended) { return; }
            bool live = run.Lease != null && run.Lease.Live;
            bool holding = live && run.Objective != null && run.Objective.Holding;
            if (!holding && !IsCandidate(patient, out _) && !StillBringing(run, live))
            {
                bool inside = patient.Submarine != null || (patient.CurrentHull ?? patient.AnimController?.CurrentHull) != null;
                if (inside && run.Machine && StateOf(run) == RescueRunState.Bringing && Fire(run, RescueRunEvent.Inside, now, "人在船內了") == RescueRunState.Done)
                {
                    End(run, RunEnd.Done, "已在船內");
                }
                else { End(run, RunEnd.Over, inside ? "已經回到船內" : "漂出救援範圍"); }
                return;
            }
            if (!live && patient.SelectedBy != null) { End(run, RunEnd.Over, $"{patient.SelectedBy.Name} 已經抓著人"); return; }
            if (!live && Escort.Handles(patient)) { End(run, RunEnd.Over, "船外的護送隊在處理"); return; }
            run.Stake = LifeStake(patient);
            run.Clock = CarePlan.ClockOf(patient);
            if (!run.Machine)
            {
                if (!live && LegacyHolds(patient, now)) { return; }
                PublishRun(run);
                return;
            }
            var state = RunMachine(now).Step(patient.ID, null, now).State;
            if (state == RescueRunState.Waiting)
            {
                Wait(run, now);
                if (run.Ended) { return; }
                state = StateOf(run);
                if (state == RescueRunState.Waiting) { return; }
            }
            if (state == RescueRunState.Going || state == RescueRunState.Retry)
            {
                if (holding) { state = Fire(run, RescueRunEvent.Grip, now, $"{run.Objective.Rescuer.Name} 抓到人了"); }
                // 2.22.6 review (rescue-1), recheck 3 (r3a-1), recheck 4 (r4a-1): the abort gap (§3.6 Threat) of the patient or of
                // the let-go spot, by the one hold (Held: Waiting's is never under the band), so the run does not flip. Not while
                // the water party's cover is out; a spot with no hostile left is forgotten here too.
                else if (!live && Held(run, state, out var enemy, out float gap, out _, out _))
                {
                    Fire(run, RescueRunEvent.Threat, now, $"{enemy.DisplayName} 靠近了（{gap / 100f:0} 公尺）");
                    return;
                }
                else if (state == RescueRunState.Going && InState(run, now) >= Hysteresis.RescueGoing)
                {
                    // 2.22.7 review rescue-3: no grant in this Going stint means nobody could go, not 'too long'; said once
                    // while the same block lasts (NobodyGiveUp), so a follow-up run does not repeat the line every 210 s.
                    if (!live && !(run.GrantAt >= now - InState(run, now))) { NobodyGiveUp(run, now); }
                    else { GiveUp(run, RescueRunEvent.Lost, $"出艙 {Hysteresis.RescueGoing:0} 秒還沒抓到人{Nobody(run, live)}", SayWhy("time"), now); }
                    return;
                }
            }
            if (state == RescueRunState.Bringing)
            {
                // Nobody holds them and an enemy is near: no new grant until it leaves (Bringing ignores Threat). 2.22.6 recheck 7
                // (rescue7-1): the one hold (Held: Waiting's berth at the patient, HoldFloor at the let-go spot, not while the water
                // party's cover is out unless it was beaten there; the spot forgotten once no hostile is there; its hostile for
                // the status and the plan, rescue8-3).
                // Else a grip lost or a holder downed by the monster re-granted into it every second until the Bringing limit.
                Character enemy = null;
                float gap = 0f;
                bool spot = false;
                bool held = !live && Held(run, state, out enemy, out gap, out spot, out _);
                // Consolidation review walk-3, final review walk-2: two clocks. Held, the cover give-up at the limit of the held
                // seconds (a hold that begins after a long working stint gets its own wait); not held, the "time" give-up at
                // the limit of the seconds not held. I2 excuses the state's seconds past its horizon by the held ones
                // (BringingExcused, walk-1).
                double working = BringingSeconds(run, held, now, out double heldFor);
                if (held ? heldFor >= Hysteresis.RescueBringing : working >= Hysteresis.RescueBringing)
                {
                    // Recheck 8 (rounds8-1): a give-up for want of cover, so the follow-up is quiet and keeps the spot (GiveUp's quiet).
                    if (held)
                    {
                        run.Cause = HostileCause;
                        run.CauseEnemy = enemy;
                        GiveUp(run, RescueRunEvent.Lost, $"帶回途中等掩護 {Hysteresis.RescueBringing:0} 秒（{enemy.DisplayName} {gap / 100f:0} 公尺{(spot ? SpotWords : "")}）", SayWhy("cover", enemy.DisplayName), now, cover: true);
                    }
                    else { GiveUp(run, RescueRunEvent.Lost, $"帶回 {Hysteresis.RescueBringing:0} 秒還沒進船{Nobody(run, live)}", SayWhy("time"), now); }
                    return;
                }
                if (held) { return; }
            }
            PublishRun(run);
        }

        /// <summary>
        /// The granted rescuer lost the grip for a moment at the hatch with the patient already in a hull that is neither
        /// settled nor livable (an airlock): the objective decides the end (its Accepts), not this second's look (rescue-4).
        /// </summary>
        private static bool StillBringing(Run run, bool live)
        {
            if (!live || run.Objective == null || run.Objective.Finished) { return false; }
            var hull = run.Patient.CurrentHull ?? run.Patient.AnimController?.CurrentHull;
            return hull != null && !Settled(hull) && !Livable(hull);
        }

        /// <summary>"（沒有人能去：…）" when no grant is live and some bot was refused, else "".</summary>
        private static string Nobody(Run run, bool live) => live || string.IsNullOrEmpty(run.LastBlock) ? "" : $"（沒有人能去：{run.LastBlock}）";

        /// <summary>
        /// The 2.22.5 waits with outsideretry off (no grant meanwhile): a hostile within the gap (500 while bleeding out), or a
        /// turret's lane; the same lines as 2.22.5 at most once a minute. True: wait.
        /// </summary>
        private static bool LegacyHolds(Character patient, double now)
        {
            bool bleeding = BleedingOut(patient);
            float hold = bleeding ? Math.Min(Settings.HostileGap, CriticalHostileGap) : Settings.HostileGap;
            if (NearestHostile(patient.WorldPosition, hold, out var enemy, out float gap))
            {
                waits[patient] = ($"等待：附近還有 {enemy.DisplayName}", now + WaitRecheck);
                if (!waitNoted.TryGetValue(patient, out double noted) || now - noted > WaitNote)
                {
                    waitNoted[patient] = now;
                    Log.Key(LogArea.Medical, $"[CWP 出艙救援] 等待：{patient.Name} 附近還有 {enemy.DisplayName}（{gap / 100f:0} 公尺{(bleeding ? "，傷患在失血，只等貼身的敵人" : "")}）", Color.Orange);
                }
                return true;
            }
            waitNoted.Remove(patient);
            if (FiringLanes.RescueHold(patient) is string inLane)
            {
                waits[patient] = (inLane, now + WaitRecheck);
                if (!waitNoted.TryGetValue(patient, out double laneNoted) || now - laneNoted > WaitNote)
                {
                    waitNoted[patient] = now;
                    Log.Key(LogArea.Medical, $"[CWP 出艙救援] {inLane}（lanerescue）", Color.Orange);
                }
                return true;
            }
            waits.Remove(patient);
            return false;
        }

        /// <summary>The patient's stake for the rescue: S = 1 (every life the same), the patient's q (CarePlan.LifeOf), d = WorkCarry.</summary>
        private static Stake LifeStake(Character patient)
        {
            var w = Weights.Default;
            var of = CarePlan.LifeOf(patient);
            float q = of.Layer == Layer.Life && of.Q > 0f ? of.Q : w.LifeQ;
            return new Stake(Layer.Life, 1f, q, w.WorkCarry);
        }

        /// <summary>The run's offer this second (Life, far work, both hands; a player patient: no mind declines it).</summary>
        private static void PublishRun(Run run)
        {
            var needs = WorkNeeds.Far | WorkNeeds.BothHands | (run.Patient.IsBot ? WorkNeeds.None : WorkNeeds.ForPlayer);
            run.Job.Offer = new WorkOffer(run.Key, run.Label, "OutsideRescue", LeaseRules.ClassValue(WorkClass.Life), clock: run.Clock,
                cls: WorkClass.Life, needs: needs, ttl: 3f, stake: run.Stake);
            BoardJobs.Publish(run.Job);
        }

        /// <summary>The run's job and its callbacks, built once (Publish only refreshes the offer).</summary>
        private static BoardJob NewJob(Run run) => new BoardJob
        {
            Appraise = (bot, offer) => Appraise(run, bot),
            Act = lease => Act(run, lease),
            Wanted = () => !run.Ended && OnBoard && Settings.Enabled,
            Ended = (lease, end, why) => Ended(run, lease, why),
            Group = RunGroup,
        };

        /// <summary>
        /// One bot's appraisal: the 2.22.5 pick's rules as blocks, the way (the walk to the exit and the swim, the suit-up) as
        /// seconds, the outside risk within the Life cap. The last refusal is kept for the give-up's reason, unless a bot was
        /// found fit in the same solve (then nobody's refusal is the reason).
        /// </summary>
        private static Appraisal Appraise(Run run, Character bot)
        {
            // Final review fresh-2: the bot holding this run's live lease is not held to the grant-time rules (the tank, its
            // wounds; the objective's own limits end it) and its risk is read as the risk watch reads a holder's (the cap ×
            // Actuator.AbortMargin), so a working rescuer is not handed over to the next bot (a Life offer keeps no tenure).
            bool holder = run.Lease != null && run.Lease.Live && run.Lease.Bot == bot;
            string why = Unfit(run, bot, holder, out bool suited, out bool home);
            if (why == null)
            {
                var patient = run.Patient;
                int exit = 0;
                float seconds = home ? ExitSeconds(run, bot, out exit) : HullChart.Seconds(bot.WorldPosition, patient.WorldPosition, suited: true);
                if (holder && (float.IsInfinity(seconds) || float.IsNaN(seconds))) { seconds = 0f; }
                if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { why = "走不到"; }
                else
                {
                    if (!suited) { seconds += SuitUpSeconds; }
                    var parts = HazardMap.AppraiseOutside(bot, exit, patient.WorldPosition, Weights.Default.WorkCarry, out string block);
                    float risk = Risk.Combine(parts);
                    if (holder) { risk /= Actuator.AbortMargin; }
                    if (block != null) { why = block; }
                    else if (!Risk.WithinCap(WorkClass.Life, risk, run.Stake.Lives * run.Stake.Q, Weights.Default, out string over)) { why = over ?? "自身風險太高"; }
                    else
                    {
                        // Consolidation review fresh-6: someone can go, so no refusal is "nobody can go" (in this solve either).
                        run.LastBlock = null;
                        run.FitAt = GameClock.Now;
                        return new Appraisal(seconds, false, risk, parts, 0f, 0f);
                    }
                }
            }
            if (run.FitAt != GameClock.Now) { run.LastBlock = why; }
            return Appraisal.Blocked(why);
        }

        /// <summary>
        /// Why this bot can't take the run now (null: it can); <paramref name="suited"/>: a suit with air worn. <paramref name="holder"/>:
        /// the bot holds the run's live lease (fresh-2): not refused for being hurt, nor for a suit or tank the objective
        /// still accepts (its own tank and air limits end it).
        /// </summary>
        private static string Unfit(Run run, Character bot, bool holder, out bool suited, out bool home)
        {
            suited = false;
            home = false;
            var patient = run.Patient;
            if (run.Ended) { return "不需要了"; }
            // The run is held (Waiting, or Bringing with nobody holding and a hostile near): no bot may take it (table: grant no).
            if (run.Machine && (Covering(run) || Pending(run))) { return CoverBlock; }
            if (bot == null || bot == patient || !Config.IsManagedBot(bot) || bot.AIController is not HumanAIController ai) { return "不歸 CWP 管"; }
            if (bot.IsIncapacitated || !WorldState.HasHands(bot, both: true)) { return "雙手不能用"; }
            if (!holder && (Casualty.IsWounded(bot) || Triage.OffDuty(bot))) { return "自己受傷"; }
            if (Escort.HasActiveOrders(ai.ObjectiveManager)) { return "有護送命令"; }
            if (patient.SelectedBy != null && patient.SelectedBy != bot) { return $"{patient.SelectedBy.Name} 抓著人"; }
            home = HomeScope.IsAtHome(bot);
            bool outside = bot.Submarine == null && bot.CurrentHull == null;
            if (!home && !outside) { return "不在船上，也不在船外"; }
            suited = HumanAIController.HasDivingSuit(bot, MinTank, true, true) || (holder && HumanAIController.HasDivingSuit(bot, 0f, false, false));
            if (suited || holder) { return null; }
            if (outside) { return "在船外，潛水衣的氧氣不夠"; }
            if (HumanAIController.HasDivingSuit(bot, 0f, false, false)) { return "穿著的潛水衣不夠用"; }
            return SuitObtainable(bot) ? null : "沒有潛水衣";
        }

        /// <summary>
        /// Seconds aboard → patient by the run's exit (a retry's choice) or the best exit it has not given up: the walk to it at
        /// the running speed and the straight swim (APPROX A30); the straight line when the sub has no exit the rule knows.
        /// </summary>
        private static float ExitSeconds(Run run, Character bot, out int exitHull)
        {
            exitHull = 0;
            var target = run.Patient.WorldPosition;
            if (exits.Count == 0) { return HullChart.Seconds(bot.WorldPosition, target, suited: true); }
            float best = float.PositiveInfinity;
            foreach (var exit in exits)
            {
                if (run.Failed.Contains(exit) || (run.Exit != null && exit != run.Exit)) { continue; }
                float walk = bot.CurrentHull == exit ? 0f : HullChart.Seconds(bot, exit, running: true, out _);
                if (float.IsInfinity(walk) || float.IsNaN(walk) || walk >= best) { continue; }
                float total = walk + HullChart.Seconds(exit.WorldPosition, target, suited: true);
                if (total < best)
                {
                    best = total;
                    exitHull = exit.ID;
                }
            }
            return best;
        }

        /// <summary>
        /// The retry's exit (§3.6): not given up this run, with a known way, no hard rule broken and the outside risk within the
        /// Life cap (HazardMap.AppraiseOutside), the lowest risk first, then the shortest time (APPROX A54). Holding the patient
        /// (or out already): the swim to the exit from where the rescuer is; aboard: the walk to it and the swim to the patient.
        /// </summary>
        private static Hull PickExit(Run run, Character bot, bool holding)
        {
            if (bot == null) { return null; }
            if (exits.Count == 0) { ReadExits(); }
            bool fromOutside = holding || !HomeScope.IsAtHome(bot);
            var w = Weights.Default;
            Hull best = null;
            float bestRisk = float.PositiveInfinity, bestSeconds = float.PositiveInfinity;
            foreach (var exit in exits)
            {
                if (run.Failed.Contains(exit)) { continue; }
                float seconds;
                RiskParts parts;
                string block;
                if (fromOutside)
                {
                    seconds = HullChart.Seconds(bot.WorldPosition, exit.WorldPosition, suited: true);
                    parts = HazardMap.AppraiseOutside(bot, 0, exit.WorldPosition, w.WorkCarry, out block);
                }
                else
                {
                    float walk = bot.CurrentHull == exit ? 0f : HullChart.Seconds(bot, exit, running: true, out _);
                    seconds = walk + HullChart.Seconds(exit.WorldPosition, run.Patient.WorldPosition, suited: true);
                    parts = HazardMap.AppraiseOutside(bot, exit.ID, run.Patient.WorldPosition, w.WorkCarry, out block);
                }
                if (block != null || float.IsInfinity(seconds) || float.IsNaN(seconds)) { continue; }
                float risk = Risk.Combine(parts);
                if (!Risk.WithinCap(WorkClass.Life, risk, run.Stake.Lives * run.Stake.Q, w, out _)) { continue; }
                bool better = best == null || risk < bestRisk - RiskBand || (risk <= bestRisk + RiskBand && seconds < bestSeconds);
                if (!better) { continue; }
                best = exit;
                bestRisk = risk;
                bestSeconds = seconds;
            }
            return best;
        }
    }
}
