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

        private static ref (Character Medic, AIObjectiveBloodTest Objective, double Started) test => ref Mine.test;
        private static Dictionary<Character, double> notBefore => Mine.notBefore;
        private static ref double nextTest => ref Mine.nextTest;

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
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextTest, now, TestInterval)) { return; }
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
            // 2.22.6 (§3.5): the gate is the ship mode's Calm while it is live, else the old flags. 2.22.9 (D1, rescueboard
            // retired): only on the board's jobs; the board grants the medic (BloodTypes.Board.cs). Off or isolated: nobody is
            // sent (vanilla); the 2.22.5 own pick and its RosterSweep claim are deleted.
            if (!OnBoard || !(ShipMode.Live ? ShipMode.Calm : WorldState.Holds(Cond.Peace) && !DamageControl.Active && !WorldState.Boarded)) { return; }
            if (!Item.ItemList.Any(i => !i.Removed && i.Prefab.Identifier == Analyser && WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine))) { return; }
            typingTarget = NextUntested(now);
        }
    }
}
