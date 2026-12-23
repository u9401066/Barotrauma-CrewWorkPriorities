// 2.22.2 K4 (SPEC-2.22.2.md §3.4 lint R19, §2.7): PriorityRules.Rank's per-sort LINQ replaced by these allocation-free tests
// (the tests themselves are 2.22.1's, unchanged), and the count of labelled CWP objectives Rank skipped. Split from
// PriorityRules.cs to keep it under 400 lines.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The work priority rules' patient tests without allocation, and the labelled-objective skip count.</summary>
    internal static partial class PriorityRules
    {
        /// <summary>What <see cref="AnyOther"/> looks for in a patient (2.22.1's tests, unchanged).</summary>
        private enum PatientTest { Down, Urgent, DownReachable, Serious }
        /// <summary>A rescue's targets other than the bot (reused: Rank runs per objective per sort, lint R19).</summary>
        private static readonly List<Character> others = new List<Character>();

        /// <summary>2.22.2 (K4, R19): the targets other than <paramref name="self"/>, into the reused list (read before the next call).</summary>
        private static List<Character> Others(HashSet<Character> targets, Character self)
        {
            others.Clear();
            foreach (var t in targets) { if (t != self) { others.Add(t); } }
            return others;
        }

        /// <summary>
        /// 2.22.2 (K4, R19): a target other than <paramref name="self"/> is down; urgent; down outside a stasis bag and the
        /// flames; or seriously ill or urgent outside a bag (no allocation).
        /// </summary>
        private static bool AnyOther(HashSet<Character> targets, Character self, PatientTest test)
        {
            foreach (var t in targets)
            {
                if (t != self && (test switch
                {
                    PatientTest.Down => t.IsIncapacitated,
                    PatientTest.Urgent => Patients.IsUrgentPatient(t),
                    PatientTest.DownReachable => t.IsIncapacitated && !Triage.Held(t) && (!FireSafety.On || !FireSafety.Exposed(t)),
                    _ => !Triage.Held(t) && (Triage.Serious(t) || Patients.IsUrgentPatient(t)),
                })) { return true; }
            }
            return false;
        }

        /// <summary>2.22.2 (K4): labelled CWP objectives the rules skipped as no profile task this round (group 執行器 compares it with the stamps).</summary>
        internal static int LabelledSkips { get => Mine.LabelledSkips; private set => Mine.LabelledSkips = value; }

        /// <summary>Counts a skipped CWP objective that carries a crew-list label.</summary>
        private static void CountSkip(AIObjective objective)
        {
            if (Labels.IsStamped(objective)) { LabelledSkips++; }
        }

        /// <summary>Round start: the reused list and the count.</summary>
        private static void ResetPatients()
        {
            others.Clear();
            LabelledSkips = 0;
        }
    }
}
