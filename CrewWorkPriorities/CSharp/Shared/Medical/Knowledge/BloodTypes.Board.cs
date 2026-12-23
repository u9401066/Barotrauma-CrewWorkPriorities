// 2.22.6 K4 (SPEC-2.22.6 §3.5, C6): blood typing on the work board. The module's 15-second look (Testing) keeps its gate
// (ShipMode.Calm while the ship mode is live, else the old flags) and its analyser check, and names whom to test next (the
// old target rule: the crew's untested, the sub's first, then the nearest to an able medic); this publishes that one test as
// a Rest job (Sub ErrandSource.BloodTyping 6, 10 points), the old medic rules are the appraisal, and the grant starts the
// same AIObjectiveBloodTest (P3, the merge into AIObjectiveDrawBlood's test mode, is cut: SPEC §7.2 item 1). 2.22.9 (D1): the
// old pick and its RosterSweep.Claim are deleted with rescueboard. Wiring (C0, integrator): BoardJobs.Sources via
// App/BoardKinds.MedicalJobs.
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Blood typing on the board (2.22.6 §3.5, C6).</summary>
    internal static partial class BloodTypes
    {
        /// <summary>Typing runs on the board: the board's jobs on (2.22.9: off or isolated, no CWP typing: vanilla).</summary>
        internal static bool OnBoard => BoardJobs.On;

        /// <summary>The Rest points of one blood test (§3.5).</summary>
        private const float TypingPoints = 10f;

        /// <summary>Whom the last look would test next (null: nobody, or not calm).</summary>
        private static ref Character typingTarget => ref Mine.typingTarget;
        /// <summary>Scratch: the medics able to test (<see cref="NextUntested"/>).</summary>
        private static readonly System.Collections.Generic.List<Character> testers = new System.Collections.Generic.List<Character>();
        /// <summary>The board lease the running test carries out (null: none).</summary>
        private static ref BoardLease testLease => ref Mine.testLease;

        /// <summary>Once a second from the board jobs' sources: the one typing job while calm and nobody is being tested.</summary>
        internal static void Publish(double now)
        {
            var target = typingTarget;
            if (!OnBoard || target == null || test.Objective != null || !MedicalKnowledge.Settings.SafeBlood || !MedicalKnowledge.HasBloodTypes) { return; }
            if (target.Removed || target.IsDead || Known(target) != null || (ShipMode.Live && !ShipMode.Calm))
            {
                typingTarget = null;
                return;
            }
            var key = new WorkKey(WorkKind.Job, target.ID, (int)ErrandSource.BloodTyping);
            var offer = new WorkOffer(key, $"驗血型：{target.Name}", "BloodTypes", TypingPoints, siteHull: target.CurrentHull?.ID ?? 0, cls: WorkClass.Support, ttl: 3f,
                stake: new Stake(Layer.Rest, 0f, 0f, Weights.Default.DefaultWork, points: TypingPoints));
            BoardJobs.Publish(new BoardJob
            {
                Offer = offer,
                Appraise = (bot, o) => AppraiseTest(bot, target),
                Act = lease => ActTest(lease, target),
                Wanted = () => OnBoard && !target.Removed && !target.IsDead && (test.Objective == null ? Known(target) == null : test.Objective.Target == target),
                Ended = EndedTest,
                Group = "驗血型",
            });
        }

        /// <summary>The old target rule: the crew's untested at home (awake), not waiting out a retry; the sub's first, then the nearest to an able medic.</summary>
        private static Character NextUntested(double now)
        {
            testers.Clear();
            foreach (var m in Character.CharacterList)
            {
                if (WhyNotTester(m) == null) { testers.Add(m); }
            }
            Character best = null;
            float bestDistance = float.MaxValue;
            bool bestAboard = false;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsHuman || !Patients.IsCrew(c) || c.IsDead || c.IsUnconscious || c.CurrentHull == null || !HomeScope.IsHome(c.Submarine) || Known(c) != null) { continue; }
                if (notBefore.TryGetValue(c, out double until) && now < until) { continue; }
                bool aboard = WorldState.IsCrewSub(c.Submarine);
                float distance = float.MaxValue;
                foreach (var m in testers) { distance = System.Math.Min(distance, Vector2.DistanceSquared(m.WorldPosition, c.WorldPosition)); }
                if (distance == float.MaxValue) { continue; }
                if (best == null || (aboard && !bestAboard) || (aboard == bestAboard && distance < bestDistance)) { (best, bestDistance, bestAboard) = (c, distance, aboard); }
            }
            return best;
        }

        /// <summary>The old pick's medic rules (busy-ness aside: the board decides that): why this one may not test (null: it may).</summary>
        private static string WhyNotTester(Character m)
        {
            if (m == null || !m.IsBot || !m.IsMedic || !Config.IsManagedBot(m) || m.AIController is not HumanAIController) { return "不是醫官"; }
            if (!WorldState.IsAvailable(m) || !Loadout.OnOwnSub(m)) { return "不在船上或不能動"; }
            return Casualty.IsWounded(m) || MedicalKnowledge.NeedsCare(m) ? "自己受傷" : null;
        }

        /// <summary>One medic's cell: its rules, then the running walk to whom it tests (the analyser and cartridge it fetches by name).</summary>
        private static Appraisal AppraiseTest(Character bot, Character target)
        {
            if (WhyNotTester(bot) is string why) { return Appraisal.Blocked(why); }
            if (target.CurrentHull == null) { return Appraisal.Blocked("不在船艙裡"); }
            float seconds = HullChart.Seconds(bot, target.CurrentHull, running: true, out bool exact);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return Appraisal.Blocked("走不到"); }
            return new Appraisal(seconds + Weights.Default.DefaultWork, exact, 0f, default, 0f, 0f);
        }

        /// <summary>The grant: the same test objective the old pick started, for the granted medic (no claim: the lease is the claim).</summary>
        private static Actuation ActTest(BoardLease lease, Character target)
        {
            var medic = lease.Bot;
            if (!OnBoard || test.Objective != null || target.Removed || target.IsDead || Known(target) != null || WhyNotTester(medic) != null) { return null; }
            var manager = ((HumanAIController)medic.AIController).ObjectiveManager;
            var objective = new AIObjectiveBloodTest(medic, manager, target, TestPriority);
            // V1 grant: the blood test the board granted (ActTest)
            manager.AddObjective(objective);
            if (!manager.Objectives.Contains(objective)) { return null; }
            test = (medic, objective, GameClock.Now);
            testLease = lease;
            typingTarget = null;
            Log.Detail(LogArea.Medical, $"[CWP 醫療] {medic.Name} 去幫 {target.Name} 驗血型（工作板）", Color.LightBlue);
            Speech.Say(medic, Talk.Chatter, Topic.Medic, target == medic ? "我先驗一下自己的血型。" : $"{target.DisplayName}，我幫你驗一下血型，輸血時用得到。", "cwpbloodtest", 60f);
            return new Actuation { Make = (l, m) => objective, StallAfter = (float)TestTimeout };
        }

        /// <summary>
        /// A typing lease ended. Done or failed by its objective: the next look settles it as before (known, or tried again after
        /// <see cref="RetryAfter"/>). Taken by the board (no longer calm, preempted, an order): the test is put down, not a failure.
        /// </summary>
        private static void EndedTest(BoardLease lease, LeaseEnd end, string why)
        {
            if (lease != testLease) { return; }
            testLease = null;
            var o = test.Objective;
            if (o == null || o.IsCompleted || lease.EndCause is EndCause.Failed or EndCause.Unreachable or EndCause.Stalled or EndCause.NoShow)
            {
                nextTest = GameClock.Now;
                return;
            }
            Log.Detail(LogArea.Medical, $"[CWP 醫療] {test.Medic.Name} 先放下幫 {o.Target.Name} 驗血型：工作板收回（{why}）", Color.LightBlue);
            test = default;
        }

        /// <summary>The running test ended in the module's look: its board lease ends with it.</summary>
        private static void EndTestLease(string why)
        {
            var lease = testLease;
            testLease = null;
            if (lease != null && lease.Live) { Leases.Release(lease, LeaseEnd.Released, why); }
        }

        /// <summary>Round start: the board's side forgotten.</summary>
        private static void ResetBoard()
        {
            typingTarget = null;
            testLease = null;
            testers.Clear();
        }
    }
}
