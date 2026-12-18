// 2.22.4 K1 (SPEC-2.22.4 §3.6 task 6, §11 T5; <RuntimeFixes slicer>): the medical report's look at the crew in steps. The
// 2.22.0 round measured 132.9 ms in one 「醫療回報」 call (the medic's assessment of each patient asks vanilla once per
// finding). With the frame driver running, the look is a spread job, one crewmate per step, only reading; what it found is
// acted on (deaths, diagnoses, the standby objective, the report) at the module's next beat (MedBrief.Update, a safe point in
// Heartbeat). A look older than the report's own step (2 s) is not acted on; the next one is.
// APPROX (A28, 2.22.4 review runtime-2): one crewmate is the smallest step. EntryOf asks vanilla once per finding and is not
// split, so one patient with many Neurotrauma afflictions can take a few ms past the frame cap (the cap is checked before a
// step, never inside one).
using Barotrauma;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The medical report's look at the crew as a spread job (2.22.4).</summary>
    internal static partial class MedBrief
    {
        /// <summary>The spread job's name: its time counts where the module's did (「醫療回報」).</summary>
        private const string LookJob = "醫療回報";

        /// <summary>The finished look (null: none ready), whose it is, and when it finished.</summary>
        private static List<Entry> looked;
        /// <summary>The caregiver the finished look was made for.</summary>
        private static Character lookedBy;
        /// <summary>Game seconds the look finished.</summary>
        private static double lookedAt = double.NegativeInfinity;

        /// <summary>Starts a look for <paramref name="medic"/> when none runs.</summary>
        private static void StartLook(Character medic)
        {
            if (Spread.Running(LookJob)) { return; }
            Spread.Add(LookJob, () => LookPass(medic), 0f, Step);
        }

        /// <summary>The spread job: the crew copied, then one crewmate per step; the sorted list kept for the next beat.</summary>
        private static IEnumerator LookPass(Character medic)
        {
            var crew = new List<Character>(Character.CharacterList);
            var list = new List<Entry>();
            foreach (var c in crew)
            {
                if (c == null || !Listed(c)) { continue; }
                list.Add(EntryOf(c, medic));
                yield return null;
            }
            looked = Sorted(list);
            lookedBy = medic;
            lookedAt = Timing.TotalTime;
        }

        /// <summary>The finished look, when its caregiver can still speak for it and it is recent; taken once.</summary>
        private static bool TakeLooked(double now, out List<Entry> patients, out Character medic)
        {
            patients = looked;
            medic = lookedBy;
            if (looked == null) { return false; }
            looked = null;
            lookedBy = null;
            if (medic == null || medic.Removed || medic.IsDead || now < lookedAt || now - lookedAt > Step) { return false; }
            // A patient gone since the look (removed, dead) is left out, as the next look would.
            patients.RemoveAll(e => e.Patient == null || e.Patient.Removed || e.Patient.IsDead);
            return true;
        }

        /// <summary>A crewmate the report looks at: alive, human, crew, with health, not held by another rule, and worth a place.</summary>
        private static bool Listed(Character c) =>
            !c.Removed && !c.IsDead && c.IsHuman && global::CrewWorkPriorities.Patients.IsCrew(c) && c.CharacterHealth != null && !Triage.Held(c) && Reportable(c);

        /// <summary>The report's order: the downed first, then the gravest, then by triage rank.</summary>
        private static List<Entry> Sorted(List<Entry> list) =>
            list.OrderByDescending(e => e.Down).ThenByDescending(e => e.Level).ThenBy(e => Triage.Rank(e.Patient)).ToList();

        /// <summary>Round start: no look carried over.</summary>
        private static void ResetLook()
        {
            looked = null;
            lookedBy = null;
            lookedAt = double.NegativeInfinity;
        }
    }
}
