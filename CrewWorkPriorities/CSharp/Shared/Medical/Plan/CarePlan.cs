// contract 2.22.6 C0 (SPEC-2.22.6 §3.1, §4.3). Owner after fan-out: K1 (the plans, their publish in PublishCare's slot, the
// CareFollowUp jobs, the counts; new parts CarePlan.Steps.cs, CarePlan.Explain.cs, CarePlan.Deferred.cs in this folder). The
// signatures are frozen: K3 (the outside rescue) and K4 (the crisis craft, the evacuation carry) read LifeOf, ClockOf, Why and
// LifeBlocks. C0 bodies are neutral: no plan, no reason, no blocked step, the stake Stakes.Default gives a Life offer with a
// clock. Tick is called by K1 from Patients.PublishCare (Resuscitation's 1 Hz update, §3.1: the order of work in a second does
// not move); Reset rides on the board's round reset (App/BoardKinds.RoundReset). Hot path (tools/hotpaths.txt): no LINQ, no
// lambda, no allocation in Tick.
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
            /// <summary>The patient's stake (CareStakes.Of with explicitstakes on).</summary>
            public Stake Stake;
            /// <summary>Game seconds the plan's next step or reason last changed (the plan line's ≤ 1 per 10 s).</summary>
            public double Since;
        }

        /// <summary>Once a second, from Patients.PublishCare's slot (K1): rebuilds the plans and publishes their offers. C0: nothing.</summary>
        public static void Tick(double now)
        {
        }

        /// <summary>The patient's plan (null: none). C0: null.</summary>
        public static Plan Of(Character patient) => null;

        /// <summary>The plan's one reason "&lt;source&gt;：&lt;reason&gt;" (null: no plan or nothing blocks). C0: null.</summary>
        public static string Why(Character patient) => null;

        /// <summary>
        /// The patient's stake (K4's evacuation and crisis craft, K3's outside rescue). C0: what Stakes.Default gives a Life
        /// offer with a clock (S = 1, q = LifeQ, d = WorkTreat, not stated).
        /// </summary>
        public static Stake LifeOf(Character patient) =>
            new Stake(Layer.Life, 1f, Weights.Default.LifeQ, Weights.Default.WorkTreat, stated: false);

        /// <summary>Seconds to the patient's clock (+infinity: none). C0: +infinity.</summary>
        public static float ClockOf(Character patient) => float.PositiveInfinity;

        /// <summary>Adds every Life plan step blocked by Miss.NoneAboard, with the remedy it waits for, to <paramref name="into"/> (K4's crisis craft). C0: none.</summary>
        public static void LifeBlocks(List<(Character Patient, Identifier Remedy)> into)
        {
        }

        /// <summary>Adds every live plan to <paramref name="into"/> (the self-check, the round line). C0: none.</summary>
        public static void Of(List<Plan> into)
        {
        }

        /// <summary>
        /// Patients with a Treat offer this round (the round line's N). C0: 0. The spec's "Patients" is PatientCount here: a
        /// member named Patients would hide the Patients class inside CarePlan.
        /// </summary>
        public static int PatientCount { get; private set; }

        /// <summary>Plans built this round (the round line's M). C0: 0.</summary>
        public static int Plans { get; private set; }

        /// <summary>Life plans that became a dead letter this round (the round line's d). C0: 0.</summary>
        public static int DeadLetters { get; private set; }

        /// <summary>The commonest block reason this round (the round line's 「最常見原因」; "" none). C0: "".</summary>
        public static string TopReason { get; private set; } = "";

        /// <summary>Round start: forgets every plan and count.</summary>
        public static void Reset()
        {
            PatientCount = 0;
            Plans = 0;
            DeadLetters = 0;
            TopReason = "";
        }
    }
}
