using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The medic tests the crew's blood in peace: whoever aboard (players too) nobody has tested yet, one at a time,
    /// nearest first, if there is a blood analyser aboard (<see cref="AIObjectiveBloodTest"/>). Someone it couldn't
    /// test is tried again after a while.
    /// </summary>
    internal static partial class BloodTypes
    {
        private const double TestInterval = 15.0;
        private const double TestTimeout = 120.0;
        private const double RetryAfter = 300.0;
        private const float TestPriority = 22f;

        private static (Character Medic, AIObjectiveBloodTest Objective, double Started) test;
        private static readonly Dictionary<Character, double> notBefore = new Dictionary<Character, double>();
        private static double nextTest;

        private static void ResetTesting()
        {
            test = default;
            notBefore.Clear();
            nextTest = 0;
            ResetBoard();
        }

        /// <summary>
        /// A medic is out testing someone for this module (the blood bank then doesn't send one of its own: vanilla keeps
        /// one objective of a type per bot, and a second test would replace the first).
        /// </summary>
        internal static bool TestRunning => test.Objective != null && !test.Objective.IsCompleted && !test.Objective.Abandon;

        private static void Testing()
        {
            if (!MedicalKnowledge.Settings.SafeBlood || !MedicalKnowledge.HasBloodTypes || !Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = Timing.TotalTime;
            if (now < nextTest) { return; }
            nextTest = now + TestInterval;
            if (test.Objective != null)
            {
                var manager = (test.Medic.AIController as HumanAIController)?.ObjectiveManager;
                bool running = manager != null && !test.Objective.IsCompleted && !test.Objective.Abandon && manager.Objectives.Contains(test.Objective);
                if (running && now - test.Started < TestTimeout) { return; }
                if (running) { test.Objective.Abandon = true; }
                if (Known(test.Objective.Target) == null)
                {
                    notBefore[test.Objective.Target] = now + RetryAfter;
                    Log.Line($"[CWP 醫療] {test.Medic.Name} 沒驗成 {test.Objective.Target.Name} 的血型（{test.Objective.Failure ?? "太久"}）", Color.Orange);
                }
                EndTestLease(test.Objective.IsCompleted ? "驗完了" : "驗血型結束");
                test = default;
            }
            typingTarget = null;
            // 2.22.6 (§3.5, <CareFixes rescueboard>): on the board the gate is the ship mode's Calm while it is live; else the old flags.
            if (!(OnBoard && ShipMode.Live ? ShipMode.Calm : WorldState.Holds(Cond.Peace) && !DamageControl.Active && !WorldState.Boarded)) { return; }
            if (!Item.ItemList.Any(i => !i.Removed && i.Prefab.Identifier == Analyser && WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine))) { return; }
            if (OnBoard)
            {
                typingTarget = NextUntested(now);
                return;
            }
            // The medic stands aboard: it fetches the analyser and a cartridge by name, and vanilla looks only on its side of
            // the dock (our station's are the station's). Whom it tests may be in our station while it is home, the sub's first.
            // 2.21: the common part (available, busy at the test's rank or above) through the roster.
            var need = FreeNeed.Legacy(TestPriority, FreeClaims.None, FreeFlags.MainSub | FreeFlags.AllowOrdered, null, WorkClass.Support);
            var medic = Character.CharacterList.FirstOrDefault(c => c.IsBot && c.IsMedic && Config.IsManagedBot(c) && c.AIController is HumanAIController ai &&
                RosterSweep.Free(c, need, "BloodTypes.Testing", WorldState.IsAvailable(c) &&
                    (ai.ObjectiveManager.CurrentObjective is not AIObjective current || current is AIObjectiveIdle || current.Priority < TestPriority)) &&
                Loadout.OnOwnSub(c) && !Casualty.IsWounded(c) && !MedicalKnowledge.NeedsCare(c));
            if (medic?.AIController is not HumanAIController medicAi) { return; }
            var target = Character.CharacterList
                .Where(c => c.IsHuman && Patients.IsCrew(c) && !c.IsDead && !c.IsUnconscious && c.CurrentHull != null && HomeScope.IsHome(c.Submarine) &&
                    Known(c) == null && !(notBefore.TryGetValue(c, out double until) && now < until))
                .OrderByDescending(c => WorldState.IsCrewSub(c.Submarine)).ThenBy(c => Vector2.DistanceSquared(c.WorldPosition, medic.WorldPosition)).FirstOrDefault();
            if (target == null) { return; }
            var objective = new AIObjectiveBloodTest(medic, medicAi.ObjectiveManager, target, TestPriority);
            medicAi.ObjectiveManager.AddObjective(objective);
            test = (medic, objective, now);
            // 2.21: an Errand lease; its expiry is the test's own timeout, now. Only off the board (<CareFixes rescueboard> off).
            // R23 legacy rescueboard
            RosterSweep.Claim(medic, ErrandSource.BloodTyping, target.ID, $"驗血型@{target.Name}", "BloodTypes", WorkClass.Support, target.CurrentHull, objective,
                held: () => test.Objective == objective, lapse: () => test.Started = double.NegativeInfinity);
            Log.Detail(LogArea.Medical, $"[CWP 醫療] {medic.Name} 去幫 {target.Name} 驗血型", Color.LightBlue);
            Speech.Say(medic, Talk.Chatter, Topic.Medic, target == medic ? "我先驗一下自己的血型。" : $"{target.DisplayName}，我幫你驗一下血型，輸血時用得到。", "cwpbloodtest", 60f);
        }
    }
}
