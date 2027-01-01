// contract 2.22.6 C0 (SPEC-2.22.6 §3.1, §4.3); filled by K1. The signatures are frozen: K3 (the outside rescue) and K4 (the
// crisis craft, the evacuation carry) read LifeOf, ClockOf, Why and LifeBlocks. Tick is called from Patients.PublishCare
// (Resuscitation's 1 Hz update, §3.1: the order of work in a second does not move) while <CareFixes careplan> is on.
// Hot path (tools/hotpaths.txt): Tick has no LINQ, no lambda and no
// allocation of its own (the plans and their lists are pooled; the words are built only when a plan's reason changes).
// Parts: CarePlan.Steps.cs (the present steps, the skill and the deferred reader), CarePlan.Explain.cs (the one block reason
// and its words, the plan line, the care.nobody line), CarePlan.Deferred.cs (the CareFollowUp jobs, the Life blocks for K4's
// crisis craft), CarePlan.Checks.cs (the round line, the RESULT fields and the self-check groups 醫藥 (a)(b)(e)).
// Ref R73 (triage practice, START/SALT: the most urgent salvageable life first, one plan per casualty; idea only).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 一個病人一張計畫 (2.22.6 §3.1, C1/C5, &lt;CareFixes careplan&gt;): one plan per patient with a Treat offer, read from the
    /// medical modules: its present steps, the next one, and one block reason with its source (the "why nobody comes" of
    /// every medical line). A read model: no step adds medical knowledge.
    /// </summary>
    internal static partial class CarePlan
    {
        /// <summary>One patient's plan.</summary>
        internal sealed class Plan
        {
            /// <summary>The patient.</summary>
            public Character Patient;
            /// <summary>The present steps, in the §3.1 table's order (reused, cleared on each rebuild).</summary>
            public readonly List<CareStepRow> Steps = new List<CareStepRow>();
            /// <summary>The step that is next (null: none left).</summary>
            public CareStep? Next;
            /// <summary>The one block reason (None: nothing blocks).</summary>
            public CareBlock Block;
            /// <summary>"&lt;source&gt;：&lt;reason&gt;" (CarePlan.Explain), or null when nothing blocks.</summary>
            public string Why;
            /// <summary>Seconds to the patient's clock (+infinity: none).</summary>
            public float Clock = float.PositiveInfinity;
            /// <summary>The reason without its source word (Why is rebuilt only when this or the block changes).</summary>
            internal string Reason;
            /// <summary>2.22.10 (§3.7): the board dead letter's typed reason behind a Board block (None: the board gave none).</summary>
            internal WhyId BoardWhy;
            /// <summary>The patient's stake (CareStakes.Of with explicitstakes on).</summary>
            public Stake Stake;
            /// <summary>Game seconds the plan's next step or reason last changed (the plan line's ≤ 1 per 10 s).</summary>
            public double Since;
            /// <summary>The Treat offer is Life class (the patient's life is at stake now).</summary>
            internal bool Life;
            /// <summary>The Treat offer is advisory (a player holds the patient, F7).</summary>
            internal bool Advisory;
            /// <summary>A follow-up plan: no Treat offer any more, only a deferred step left (§3.1 B9).</summary>
            internal bool FollowUp;
            /// <summary>Since when the Treat task has been Life class (NaN: not now; the self-check 醫藥 e).</summary>
            internal double LifeSince = double.NaN;
            /// <summary>Since when the next step's work has had no holder (NaN: it has one).</summary>
            internal double NoHolderSince = double.NaN;
            /// <summary>The next step the plan line last said.</summary>
            internal CareStep? SaidNext;
            /// <summary>The reason the plan line last said.</summary>
            internal string SaidWhy;
            /// <summary>When the plan line was last said.</summary>
            internal double SaidAt = double.NegativeInfinity;
            /// <summary>When care.nobody was last said for this patient.</summary>
            internal double NobodyAt = double.NegativeInfinity;
            /// <summary>Counted once as a dead letter.</summary>
            internal bool CountedDead;
            /// <summary>The slow facts (the deferred steps, the skill, transfusion) are read again after this time or on a new fingerprint.</summary>
            internal double FactsAt = double.NegativeInfinity;
            /// <summary>The afflictions' fingerprint at the last read of the slow facts (MedStock.Fingerprint).</summary>
            internal long Print;
            /// <summary>The next step's remedy skill (medical:L; 0: none, §3.2 APPROX A44).</summary>
            internal float Required;
            /// <summary>Neurotrauma's own rule rolls that skill (an NT item, NT present, not NT_vanillaSkillCheck).</summary>
            internal bool NtRule;
            /// <summary>Needs blood (Transfuse present, read with the slow facts).</summary>
            internal bool Blood;
            /// <summary>The deferred steps found, including the limb when the underlying condition is local.</summary>
            internal readonly List<(Identifier Affliction, string Then, bool Surgical, LimbType Limb)> Deferred = new List<(Identifier, string, bool, LimbType)>();
            /// <summary>Only the lease that walked to this patient may leave a pending visit for verification.</summary>
            internal BoardLease FollowLease;
            internal (Identifier Affliction, string Then, LimbType Limb)? Visit;
            internal long VisitPrint;
            internal bool VisitConditionActive;
            internal double FollowEnded = double.NegativeInfinity;
            /// <summary>The deferred steps the journal has named (their Detail line once).</summary>
            internal readonly HashSet<Identifier> DeferredSaid = new HashSet<Identifier>();
            /// <summary>The remedies none aboard for a Missing block (K4's LifeBlocks).</summary>
            internal readonly List<Identifier> Missing = new List<Identifier>();
            /// <summary>When the Missing block's remedies and words were read (at most every few seconds).</summary>
            internal double MissingAt = double.NegativeInfinity;
            /// <summary>The Missing block's words (RescueGate.Explain).</summary>
            internal string MissingWhy;
            /// <summary>2.22.8 (8M-9): every remedy those words name is aboard and only not usable now (RescueGate.Explain's aboardOnly).</summary>
            internal bool MissingAboard;
            /// <summary>The player whose name the Player reason holds (0: none; the words are rebuilt only when he changes).</summary>
            internal ushort WhyPlayer;
            /// <summary>The outside run's reason code, its enemy, metres and detail the outside words were built from.</summary>
            internal OutsideRescue.OutsideWhy OutWhy;
            /// <summary>The enemy's name in <see cref="OutText"/> (null: none).</summary>
            internal string OutEnemy;
            /// <summary>The enemy's distance in <see cref="OutText"/>, whole metres.</summary>
            internal int OutMeters;
            /// <summary>The run's detail in <see cref="OutText"/> (the last block, the give-up's reason).</summary>
            internal string OutDetail;
            /// <summary>The outside reason's words (built only when its parts change).</summary>
            internal string OutText;
            /// <summary>The reason kinds this plan has counted for the round's 最常見原因 (each once per plan).</summary>
            internal readonly HashSet<string> CountedKinds = new HashSet<string>(System.StringComparer.Ordinal);
        }

        /// <summary>The live plans by patient id.</summary>
        private static Dictionary<int, Plan> plans => Mine.plans;
        /// <summary>Plans to reuse.</summary>
        private static Stack<Plan> pool => Mine.pool;
        /// <summary>This second's patients with a Treat offer.</summary>
        private static HashSet<int> seen => Mine.seen;
        /// <summary>Plans to drop this second (reused).</summary>
        private static readonly List<int> dropped = new List<int>();
        /// <summary>Patients with a plan this round (the round line's N).</summary>
        private static HashSet<int> roundPatients => Mine.roundPatients;
        /// <summary>The round's block reasons by kind (the round line's 最常見原因).</summary>
        private static Dictionary<string, int> reasons => Mine.reasons;
        /// <summary>The plans' time (the 效能 line, §11: ≤ 0.5 ms a second).</summary>
        private static readonly Perf.Slot perf = Perf.Own("醫療計畫");

        /// <summary>
        /// Once a second, from Patients.PublishCare's slot: every patient's Treat task is published with its plan (steps, the
        /// next one, the stake, the one reason), the tasks that are over are resolved, the plans without a task become
        /// follow-ups or go, and the lines owed are said.
        /// </summary>
        public static void Tick(double now)
        {
            long started = Perf.Begin();
            seen.Clear();
            var list = Character.CharacterList;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p == null || !Patients.BoardOffer(p, out var offer)) { continue; }
                seen.Add(p.ID);
                Patients.PublishTreat(p, offer);
                if (!plans.TryGetValue(p.ID, out var plan) || plan.Patient != p) { plan = Open(p, now); }
                Build(plan, offer, now);
                Resolve(plan, now);
                Said(plan, now);
            }
            Patients.ResolveUnseen(seen);
            Leftovers(now);
            Perf.End(perf, started);
        }

        /// <summary>A new plan for the patient (pooled).</summary>
        private static Plan Open(Character p, double now)
        {
            if (plans.TryGetValue(p.ID, out var old)) { Close(old); }
            var plan = pool.Count > 0 ? pool.Pop() : new Plan();
            plan.Patient = p;
            plan.Since = now;
            plans[p.ID] = plan;
            roundPatients.Add(p.ID);
            Plans++;
            PatientCount = roundPatients.Count;
            return plan;
        }

        /// <summary>
        /// The plans without a Treat task this second: one with a deferred step left that isn't the surgeon's becomes a
        /// follow-up (kept while the step is there, CarePlan.Deferred.cs); the others go back to the pool.
        /// </summary>
        private static void Leftovers(double now)
        {
            dropped.Clear();
            foreach (var pair in plans)
            {
                if (seen.Contains(pair.Key)) { continue; }
                if (!KeepAsFollowUp(pair.Value, now)) { dropped.Add(pair.Key); }
            }
            for (int i = 0; i < dropped.Count; i++)
            {
                if (plans.TryGetValue(dropped[i], out var plan)) { Close(plan); }
                plans.Remove(dropped[i]);
            }
        }

        /// <summary>Returns a plan to the pool, cleared.</summary>
        private static void Close(Plan plan)
        {
            if (plan.Patient != null)
            {
                int id = plan.Patient.ID;
                if (!plan.FollowUp) { TaskEnded(id); }
                followJobs.Remove(id);
                vanillaTakes.Remove(id);
                published.Remove(id);
            }
            plan.FollowLease = null;
            plan.Visit = null;
            plan.VisitPrint = 0;
            plan.VisitConditionActive = false;
            plan.FollowEnded = double.NegativeInfinity;
            plan.Patient = null;
            plan.Steps.Clear();
            plan.Next = null;
            plan.Block = CareBlock.None;
            plan.Why = null;
            plan.Reason = null;
            plan.Clock = float.PositiveInfinity;
            plan.Stake = default;
            plan.Life = plan.Advisory = plan.FollowUp = plan.CountedDead = plan.Blood = plan.NtRule = false;
            plan.NoHolderSince = plan.LifeSince = double.NaN;
            plan.SaidNext = null;
            plan.SaidWhy = null;
            plan.SaidAt = plan.NobodyAt = plan.FactsAt = plan.MissingAt = double.NegativeInfinity;
            plan.Print = 0L;
            plan.Required = 0f;
            plan.Deferred.Clear();
            plan.DeferredSaid.Clear();
            plan.Missing.Clear();
            plan.MissingWhy = null;
            plan.MissingAboard = false;
            plan.WhyPlayer = 0;
            plan.OutWhy = OutsideRescue.OutsideWhy.None;
            plan.OutEnemy = plan.OutDetail = plan.OutText = null;
            plan.OutMeters = 0;
            plan.CountedKinds.Clear();
            if (pool.Count < 64) { pool.Push(plan); }
        }

        /// <summary>The board is off or careplan is: every plan goes (the 2.22.5 loop publishes the tasks).</summary>
        public static void Clear()
        {
            if (plans.Count == 0) { return; }
            foreach (var plan in plans.Values) { Close(plan); }
            plans.Clear();
        }

        /// <summary>The patient's plan (null: none).</summary>
        public static Plan Of(Character patient) => patient != null && plans.TryGetValue(patient.ID, out var plan) && plan.Patient == patient ? plan : null;

        /// <summary>The plan's one reason "&lt;source&gt;：&lt;reason&gt;" (null: no plan or nothing blocks).</summary>
        public static string Why(Character patient) => Of(patient)?.Why;

        /// <summary>
        /// The patient's stake (K4's evacuation and crisis craft, K3's outside rescue): the plan's stated stake; without a plan
        /// (not a patient now) the Life stake stated from Triage (explicitstakes, retired into the base in 2.22.9); otherwise what
        /// Stakes.Default gives a Life offer with a clock (S = 1, q = LifeQ, d = WorkTreat, not stated).
        /// </summary>
        public static Stake LifeOf(Character patient)
        {
            if (Of(patient) is Plan plan && plan.Stake.Explicit) { return plan.Stake; }
            if (patient != null && !patient.Removed && !patient.IsDead)
            {
                var s = Patients.StakeOf(patient, true, Triage.Of(patient), 400f, out _);
                if (s.Layer == Layer.Life) { return s; }
            }
            return new Stake(Layer.Life, 1f, Weights.Default.LifeQ, Weights.Default.WorkTreat, stated: false);
        }

        /// <summary>Seconds to the patient's clock (+infinity: none, or no plan).</summary>
        public static float ClockOf(Character patient) => Of(patient)?.Clock ?? float.PositiveInfinity;

        /// <summary>Adds every Life plan step blocked by Miss.NoneAboard, with the remedy it waits for, to <paramref name="into"/> (K4's crisis craft).</summary>
        public static void LifeBlocks(List<(Character Patient, Identifier Remedy)> into)
        {
            if (into == null) { return; }
            foreach (var plan in plans.Values)
            {
                if (!plan.Life || plan.Block != CareBlock.Missing || plan.Patient == null) { continue; }
                for (int i = 0; i < plan.Missing.Count; i++) { into.Add((plan.Patient, plan.Missing[i])); }
            }
        }

        /// <summary>Adds every live plan to <paramref name="into"/> (the self-check, the round line).</summary>
        public static void Of(List<Plan> into)
        {
            if (into == null) { return; }
            foreach (var plan in plans.Values) { into.Add(plan); }
        }

        /// <summary>
        /// Patients with a Treat offer this round (the round line's N). The spec's "Patients" is PatientCount here: a member
        /// named Patients would hide the Patients class inside CarePlan.
        /// </summary>
        public static int PatientCount { get => Mine.PatientCount; private set => Mine.PatientCount = value; }

        /// <summary>Plans built this round (the round line's M).</summary>
        public static int Plans { get => Mine.Plans; private set => Mine.Plans = value; }

        /// <summary>Life plans that became a dead letter this round (the round line's d).</summary>
        public static int DeadLetters { get => Mine.DeadLetters; private set => Mine.DeadLetters = value; }

        /// <summary>The commonest block reason this round (the round line's 「最常見原因」; "" none).</summary>
        public static string TopReason { get => Mine.TopReason; private set => Mine.TopReason = value; }
    }
}
