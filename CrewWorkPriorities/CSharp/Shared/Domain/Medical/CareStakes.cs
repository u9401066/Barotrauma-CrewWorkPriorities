// contract 2.22.6 C0 (SPEC-2.22.6 §3.2, §3.7, §4.1). Owner after fan-out: K1 (any refinement of the table, reported in
// NOTES-K1). C0 wrote the bodies from the spec's tables, so K1 (Treat, Carry, SeekCare), K3 (the outside rescue) and K4 (the
// crisis craft) read the same numbers; nothing calls them until the packages do. Pure: BCL and this mod's Domain types only;
// every number of the model is a named weight (Weights), except vanilla's own 100-point skill span (Ref R64).
// Ref R64: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb13) Items/Item.cs ApplyTreatment (:3983 success = Rand.Range(0, 0.5)
// < DegreeOfSuccess) and Items/Components/ItemComponent.cs DegreeOfSuccess (:811, ((avg(skill − required) + 100) / 2) / 100):
// derived formula, no code copied. Ref R65: Neurotrauma 2.1.1 NTC.GetSkillRequirementMet (Chance(skill / required), or the
// vanilla-like rule under NT_vanillaSkillCheck): derived formula, read from the mod, not copied.
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What Triage and the plan say about one patient for the stake (2.22.6 §3.2): the offer's class (Life or not), the
    /// forecasts (+infinity: none), whether the death forecast comes from the vitality trend alone, an acute Neurotrauma sign,
    /// and the Rest layer points when the patient's care is not a life (the offer's Value, or the follow-up's points).
    /// </summary>
    internal readonly struct CareOutlook
    {
        /// <summary>The Treat offer is Life class (urgent, or needs no item: F2's rule).</summary>
        public readonly bool Life;
        /// <summary>Seconds to death by Triage's forecast (+infinity: none).</summary>
        public readonly double Death;
        /// <summary>Seconds to unconsciousness by Triage's forecast (+infinity: none).</summary>
        public readonly double Unconscious;
        /// <summary>The death forecast comes from the vitality trend only (Outlook.Trend), not from the affliction rules.</summary>
        public readonly bool Trend;
        /// <summary>An acute Neurotrauma sign is present (Triage.Signs) even without a forecast.</summary>
        public readonly bool AcuteSign;
        /// <summary>Rest layer points when no life is at stake (the offer's Value 40 / 10, or Weights.CareFollowUpPoints).</summary>
        public readonly float Points;

        /// <summary>An outlook; pass +infinity for a forecast that does not exist.</summary>
        public CareOutlook(bool life, double death, double unconscious, bool trend, bool acuteSign, float points)
        {
            Life = life;
            Death = death;
            Unconscious = unconscious;
            Trend = trend;
            AcuteSign = acuteSign;
            Points = points;
        }
    }

    /// <summary>
    /// The medical stakes (2.22.6 §3.2, C2): S = 1 for every life (player = bot = passenger), q and the clock from Triage, the
    /// skill as expected retries, and the crisis craft's share of a life (§3.7, D4).
    /// </summary>
    internal static class CareStakes
    {
        /// <summary>Vanilla's skill span: a use at the required level succeeds half the time, 100 points above always (Ref R64).</summary>
        private const float SkillSpan = 100f;

        /// <summary>
        /// The §3.2 table: a Life outlook with a death forecast from the rules is Life, q = LifeQ, clock = Death; from the trend
        /// only q = CareTrendQ (APPROX A41); with only an unconscious forecast q = UntreatedDeath, clock = Unconscious; with
        /// only an acute Neurotrauma sign q = CareAcuteQ at CareAcuteClock (APPROX A42). A Life outlook with none of these,
        /// and every Support or Upkeep outlook, competes in the Rest layer with <see cref="CareOutlook.Points"/> (S = 1 kept
        /// on the Life one for its risk cap, as Stakes.Default does). d = WorkTreat. <paramref name="clock"/>: seconds, or
        /// +infinity for none. Always stated (Explicit).
        /// </summary>
        public static Stake Of(in CareOutlook o, Weights w, out float clock)
        {
            w ??= Weights.Default;
            clock = float.PositiveInfinity;
            float d = w.WorkTreat;
            if (!o.Life) { return new Stake(Layer.Rest, 0f, 0f, d, points: o.Points); }
            if (Finite(o.Death))
            {
                clock = (float)o.Death;
                return new Stake(Layer.Life, 1f, o.Trend ? w.CareTrendQ : w.LifeQ, d);
            }
            if (Finite(o.Unconscious))
            {
                clock = (float)o.Unconscious;
                return new Stake(Layer.Life, 1f, w.UntreatedDeath, d);
            }
            if (o.AcuteSign)
            {
                clock = w.CareAcuteClock;
                return new Stake(Layer.Life, 1f, w.CareAcuteQ, d);
            }
            return new Stake(Layer.Rest, 1f, w.LifeQ, d, points: o.Points);
        }

        /// <summary>
        /// The chance one use of the next step's remedy succeeds (§3.2, APPROX A43), floored at CareSkillFloor: no
        /// requirement 1; a Neurotrauma item under NT's own rule clamp(skill / required) (Ref R65); otherwise vanilla's
        /// clamp((skill − required + 100) / 100) (Ref R64).
        /// </summary>
        public static float SkillChance(float skill, float required, bool ntRule, Weights w)
        {
            w ??= Weights.Default;
            if (!(required > 0f)) { return 1f; }
            float p = ntRule ? skill / required : (skill - required + SkillSpan) / SkillSpan;
            return Math.Max(w.CareSkillFloor, Math.Clamp(p, 0f, 1f));
        }

        /// <summary>τ of a Treat appraisal (§3.2): the walk plus WorkTreat × (1 / P − 1), the expected extra uses (P floored at CareSkillFloor).</summary>
        public static float TreatSeconds(float walk, float pSkill, Weights w)
        {
            w ??= Weights.Default;
            float p = Math.Max(w.CareSkillFloor, Math.Min(1f, pSkill));
            return Math.Max(0f, walk) + w.WorkTreat * (1f / p - 1f);
        }

        /// <summary>
        /// The crisis craft's stake (§3.7, APPROX A47): a Life-layer patient's S × CraftShare at the patient's q, with the
        /// clock moved WorkTreat earlier (the item must arrive in time to be used); d = 0 (the fabrication is in τ). A patient
        /// stake outside the Life layer gives a Rest stake with no lives and no clock (D4 crafts only for a Life step).
        /// </summary>
        public static Stake Craft(in Stake patient, float patientClock, Weights w, out float clock)
        {
            w ??= Weights.Default;
            clock = float.PositiveInfinity;
            if (patient.Layer != Layer.Life) { return new Stake(Layer.Rest, 0f, 0f, 0f); }
            if (Finite(patientClock)) { clock = Math.Max(0f, patientClock - w.WorkTreat); }
            return new Stake(Layer.Life, patient.Lives * w.CraftShare, patient.Q, 0f);
        }

        /// <summary>A finite, non-negative number of seconds.</summary>
        private static bool Finite(double seconds) => !double.IsNaN(seconds) && !double.IsInfinity(seconds) && seconds >= 0;
    }
}
