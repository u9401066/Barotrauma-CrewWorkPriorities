// 2.22.4 K1 (SPEC-2.22.4 §3.6 task 6, §11 T5; <RuntimeFixes slicer>): the medical report's look at the crew in steps. The
// 2.22.0 round measured 132.9 ms in one 「醫療回報」 call (the medic's assessment of each patient asks vanilla once per
// finding). With the frame driver running, the look is a spread job, one crewmate per step, only reading; what it found is
// acted on (deaths, diagnoses, the standby objective, the report) at the module's next beat (MedBrief.Update, a safe point in
// Heartbeat). A look older than the report's own step (2 s) is not acted on; the next one is.
// 2.22.6 K2 (SPEC-2.22.6 §3.12, P5): a crewmate's brief is made in sub-steps, one affliction per step
// (MedicalKnowledge.BriefSteps), so no step asks vanilla more than once; the longest step is measured for the live check
// 醫藥 (g). A brief is kept (5 s, as BriefOf keeps it) only when complete and the patient's afflictions are as at its first
// step; otherwise it serves this look only (APPROX A49). The console's cwp_medreport (Patients) still makes it in one call.
// 2.22.8 K6 (FIXPLAN-1218 §3.3 8M-12, no switch: measurement only): the 12-18 check 醫藥 (g) said 16.6 ms and nothing more.
// The slowest step now keeps its patient and affliction, a step during which the runtime collected garbage (gen 0 count
// changed) is counted apart and not measured (the pause is the collector's, not ours), and an over-cap step says which it was.
using Barotrauma;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The medical report's look at the crew as a spread job (2.22.4).</summary>
    internal static partial class MedBrief
    {
        /// <summary>The spread job's name: its time counts where the module's did (「醫療回報」).</summary>
        private const string LookJob = "醫療回報";

        /// <summary>The finished look (null: none ready), whose it is, and when it finished.</summary>
        private static ref List<Entry> looked => ref Mine.looked;
        /// <summary>The caregiver the finished look was made for.</summary>
        private static ref Character lookedBy => ref Mine.lookedBy;
        /// <summary>Game seconds the look finished.</summary>
        private static ref double lookedAt => ref Mine.lookedAt;

        /// <summary>Starts a look for <paramref name="medic"/> when none runs.</summary>
        private static void StartLook(Character medic)
        {
            if (Spread.Running(LookJob)) { return; }
            Spread.Add(LookJob, () => LookPass(medic), 0f, Step);
        }

        /// <summary>The longest step of the look this round, in ms (醫藥 (g): under &lt;RuntimeFixes framecap&gt;).</summary>
        internal static double LongestStepMs { get => Mine.LongestStepMs; private set => Mine.LongestStepMs = value; }
        /// <summary>Steps of the look this round that took longer than the frame cap (醫藥 (g): 0).</summary>
        internal static int StepsOverCap { get => Mine.StepsOverCap; private set => Mine.StepsOverCap = value; }
        /// <summary>Stopwatch ticks to ms.</summary>
        private static readonly double msPerTick = 1000.0 / Stopwatch.Frequency;

        /// <summary>
        /// The spread job: the crew copied, then for each crewmate its brief (kept, or made one affliction per step) and its
        /// entry; the sorted list kept for the next beat. Never yields inside one of vanilla's look-ups (F28).
        /// </summary>
        private static IEnumerator LookPass(Character medic)
        {
            long begun = Stopwatch.GetTimestamp();
            int gc = System.GC.CollectionCount(0);
            var crew = new List<Character>(Character.CharacterList);
            var list = new List<Entry>();
            foreach (var c in crew)
            {
                if (c == null || !Listed(c)) { continue; }
                if (!CachedBrief(c, medic, out var brief))
                {
                    var info = new MedicalKnowledge.BriefInfo();
                    long print = MedStock.Fingerprint(c);
                    var steps = MedicalKnowledge.BriefSteps(c, medic, info);
                    while (steps.MoveNext())
                    {
                        StepTaken(begun, gc, c, info.Conditions.Count > 0 ? info.Conditions[info.Conditions.Count - 1] : Identifier.Empty);
                        yield return null;
                        begun = Stopwatch.GetTimestamp();
                        gc = System.GC.CollectionCount(0);
                    }
                    brief = info.Text != null ? info : null;
                    if (info.Done && !c.Removed && MedStock.Fingerprint(c) == print) { KeepBrief(c, medic, brief); }
                }
                // Gone since (removed, dead): left out, as TakeLooked would.
                if (c.Removed || c.IsDead) { continue; }
                list.Add(EntryFrom(c, brief));
                StepTaken(begun, gc, c, Identifier.Empty);
                yield return null;
                begun = Stopwatch.GetTimestamp();
                gc = System.GC.CollectionCount(0);
            }
            looked = Sorted(list);
            lookedBy = medic;
            lookedAt = GameClock.Now;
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

        /// <summary>2.22.8 (8M-12): the slowest step's patient and what it looked at ("Name／affliction"; null: none yet).</summary>
        internal static string SlowestStep { get => Mine.SlowestStep; private set => Mine.SlowestStep = value; }
        /// <summary>2.22.8 (8M-12): steps this round not measured because the garbage collector ran during them.</summary>
        internal static int StepsWithGc { get => Mine.StepsWithGc; private set => Mine.StepsWithGc = value; }
        /// <summary>When the last over-cap line was written (at most one in 30 s).</summary>
        private static ref double overCapSaidAt => ref Mine.overCapSaidAt;

        /// <summary>
        /// One step of the look ended (about to yield): its time counts for <see cref="LongestStepMs"/>, unless a gen-0
        /// collection happened since <paramref name="gcBefore"/> (counted in <see cref="StepsWithGc"/>). The slowest keeps
        /// its <paramref name="patient"/> and <paramref name="what"/> (empty: the report entry step); an over-cap one says so.
        /// </summary>
        private static void StepTaken(long begun, int gcBefore, Character patient, Identifier what)
        {
            double ms = (Stopwatch.GetTimestamp() - begun) * msPerTick;
            if (System.GC.CollectionCount(0) != gcBefore)
            {
                StepsWithGc++;
                return;
            }
            bool slowest = ms > LongestStepMs;
            bool over = ms > Fixes.FrameCap.Value;
            if (!slowest && !over) { return; }
            string step = $"{patient?.Name ?? "?"}／{(what.IsEmpty ? "排進回報" : what.Value)}";
            if (slowest)
            {
                LongestStepMs = ms;
                SlowestStep = step;
            }
            if (!over) { return; }
            StepsOverCap++;
            double now = GameClock.Now;
            if (now - overCapSaidAt < 30.0 && now >= overCapSaidAt) { return; }
            overCapSaidAt = now;
            Log.Detail(LogArea.Medical, $"[CWP 醫藥] 醫療回報一步 {ms:0.0} ms，超過畫格上限 {Fixes.FrameCap.Value:0} ms：{step}", Microsoft.Xna.Framework.Color.Orange);
        }

        private const double BriefCache = 5.0;
        private static Dictionary<Character, (double At, Character Medic, long Print, MedicalKnowledge.BriefInfo Info)> briefs => Mine.briefs;

        /// <summary>
        /// The medic's assessment of one patient, at most <see cref="BriefCache"/> seconds old (it asks vanilla once per finding).
        /// 2.22.2 (snapshot, SPEC §3.3): kept while the patient's afflictions are the same (<see cref="MedStock.Fingerprint"/>),
        /// whoever speaks, instead of only for the same speaker.
        /// </summary>
        private static MedicalKnowledge.BriefInfo BriefOf(Character patient, Character medic)
        {
            if (CachedBrief(patient, medic, out var known)) { return known; }
            var info = MedicalKnowledge.BriefOf(patient, medic);
            KeepBrief(patient, medic, info);
            return info;
        }

        /// <summary>2.22.6 K2: the kept assessment of <paramref name="patient"/> for <paramref name="medic"/>, when there is one (null info: nothing worth saying).</summary>
        private static bool CachedBrief(Character patient, Character medic, out MedicalKnowledge.BriefInfo info)
        {
            double now = GameClock.Now;
            long print = Fixes.Snapshot.On ? MedStock.Fingerprint(patient) : 0L;
            info = null;
            if (!briefs.TryGetValue(patient, out var known) || !(Fixes.Snapshot.On ? known.Print == print : known.Medic == medic) || now < known.At || now - known.At >= BriefCache) { return false; }
            info = known.Info;
            return true;
        }

        /// <summary>2.22.6 K2: keeps an assessment made now (null: nothing worth saying).</summary>
        private static void KeepBrief(Character patient, Character medic, MedicalKnowledge.BriefInfo info)
        {
            if (briefs.Count > 64) { briefs.Clear(); }
            briefs[patient] = (GameClock.Now, medic, Fixes.Snapshot.On ? MedStock.Fingerprint(patient) : 0L, info);
        }

        /// <summary>Round start: no look carried over, the step times at zero.</summary>
        private static void ResetLook()
        {
            looked = null;
            lookedBy = null;
            lookedAt = double.NegativeInfinity;
            LongestStepMs = 0;
            StepsOverCap = 0;
            SlowestStep = null;
            StepsWithGc = 0;
            overCapSaidAt = double.NegativeInfinity;
        }
    }
}
