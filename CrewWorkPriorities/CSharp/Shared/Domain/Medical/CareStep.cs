// contract 2.22.6 C0 (SPEC-2.22.6 §3.1, §4.1; the spec's CarePlanModel.cs, named after its first type for the structure check).
// Owner after fan-out: K1 (CarePlan reads and fills these values). The enums are frozen (append only: a new step or block
// goes at the end, and CareBlock's order is the §3.1 table's order of precedence).
// Pure: BCL only, no game type, no clock.
namespace CrewWorkPriorities
{
    /// <summary>One step of a patient's care plan (2.22.6 §3.1), in the table's order; each is read from an existing module.</summary>
    internal enum CareStep : byte
    {
        /// <summary>Downed in the water outside: the outside rescue brings the patient in (OutsideRescue).</summary>
        Retrieve,
        /// <summary>Downed in a room without breathable air: dragged to air first (vanilla's rescue, BuddyAid.ToAir).</summary>
        ToAir,
        /// <summary>In cardiac arrest: CPR (Resuscitation).</summary>
        Cpr,
        /// <summary>A finding with an item and no block: vanilla's rescue gives it (MedicalKnowledge.Assess).</summary>
        Treat,
        /// <summary>To the medbay, a safe room or a surgery bed (Teamwork's stretcher, Surgery's bed transfer).</summary>
        Carry,
        /// <summary>Surgery has a plan for the patient (Surgery picks the surgeon itself, §1.2).</summary>
        Operate,
        /// <summary>Blood loss: a transfusion (BloodBank, Triage's blood rule).</summary>
        Transfuse,
        /// <summary>A temporary remedy is on and its definitive treatment ("then" in medical.xml) is still to do (design B9).</summary>
        Deferred,
    }

    /// <summary>
    /// Why nobody treats a patient now (2.22.6 §3.1 "one block reason, one source"): the first that applies, in this order.
    /// None: nothing blocks.
    /// </summary>
    internal enum CareBlock : byte
    {
        /// <summary>Nothing blocks.</summary>
        None,
        /// <summary>A player is treating a non-urgent patient (source word 玩家).</summary>
        Player,
        /// <summary>The patient is held (a stasis bag, Triage.Held; source word 規則).</summary>
        Held,
        /// <summary>Nobody of the crew knows of the patient (Awareness; source word 察覺).</summary>
        Unaware,
        /// <summary>The remedy is missing (RescueGate.Missing's Miss with its text; source word 缺藥).</summary>
        Missing,
        /// <summary>Outside and nobody can go out (the outside rescue's reason; source word 出艙).</summary>
        Outside,
        /// <summary>The board's dead letter reason (nobody free, too far, the risk cap; source word 工作板).</summary>
        Board,
        /// <summary>Surgery's own reason for an Operate step (source word 手術).</summary>
        Surgery,
    }

    /// <summary>One present step of a plan: what it is, the thing it uses or does, and its clock.</summary>
    internal readonly struct CareStepRow
    {
        /// <summary>The step.</summary>
        public readonly CareStep Step;
        /// <summary>What the step uses or does, in words for the plan line (an item, a room, "CPR").</summary>
        public readonly string What;
        /// <summary>Game seconds from now by which the step matters (+infinity: no clock).</summary>
        public readonly float Clock;
        /// <summary>Deferred only: the remedy now on is a temporary one (medical.xml temporary="true").</summary>
        public readonly bool Temporary;
        /// <summary>Deferred only: the definitive treatment still to do (medical.xml then="…"); null otherwise.</summary>
        public readonly string Then;

        /// <summary>A step row; <paramref name="temporary"/> and <paramref name="then"/> only for a Deferred step.</summary>
        public CareStepRow(CareStep step, string what, float clock, bool temporary = false, string then = null)
        {
            Step = step;
            What = what ?? "";
            Clock = clock;
            Temporary = temporary;
            Then = then;
        }
    }
}
