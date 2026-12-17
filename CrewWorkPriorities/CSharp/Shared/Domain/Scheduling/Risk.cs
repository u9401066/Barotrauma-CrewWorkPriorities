// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.4), written by K2 (the caps and the pure term formulas; HazardMap gives the
// inputs). Pure. CWP102: no float literal here other than 0, 1, 0.5. The game-side query of a lease's risk is
// HazardMap.RiskOf (Board): the spec's "Risk.Of(bot, lease)" can't live in a pure Domain class.
using System;

namespace CrewWorkPriorities
{
    /// <summary>The rescuer's own risk (2.22.2 §4.4): terms combined, and the rules of engagement as caps by class.</summary>
    internal static class Risk
    {
        /// <summary>1 − Π(1 − p) over the terms.</summary>
        public static float Combine(in RiskParts p) =>
            1f - (1f - p.Pressure) * (1f - p.Drowning) * (1f - p.LowAir) * (1f - p.Fire) * (1f - p.Radiation) * (1f - p.Hostile) * (1f - p.Lane);

        /// <summary>
        /// §4.4's rules of engagement (IAFC/NFPA "risk a lot only for a savable life", first aid's "danger first"): a Life or
        /// Ship offer only while R ≤ min(RiskCapLife, RoeShare × savable lives); Station and below ("property") only while
        /// R ≤ RiskCapProperty; a Life or Ship offer with nothing savable left is held to the property cap. R ≤ 0 is always within.
        /// <paramref name="why"/>: "太危險：&lt;term&gt;" is written by the caller that knows the term; here the numbers.
        /// </summary>
        public static bool WithinCap(WorkClass cls, float risk, float savableLives, Weights w, out string why)
        {
            why = null;
            if (risk <= 0f || float.IsNaN(risk)) { return true; }
            w ??= Weights.Default;
            float cap = Cap(cls, savableLives, w);
            if (risk <= cap) { return true; }
            why = $"太危險：自身風險 {risk:0.00} 超過上限 {cap:0.00}";
            return false;
        }

        /// <summary>
        /// The cap of a class (§4.4): Life and Ship min(RiskCapLife, RoeShare × savable), never below RiskCapProperty (2.22.2
        /// review fix: a Ship job with no life at stake, a room flooding with nobody in it, is property work and gets the
        /// property cap, not a cap of 0 stricter than property's); the rest RiskCapProperty. A lost target allows no risk:
        /// Value.Cell's "already lost" rule, not this cap.
        /// </summary>
        // Ref R11 (idea only): the fire service's rules of engagement; R12: first aid's "danger first" (a lost target: no risk).
        public static float Cap(WorkClass cls, float savableLives, Weights w) =>
            cls <= WorkClass.Ship ? Math.Max(w.RiskCapProperty, Math.Min(w.RiskCapLife, w.RoeShare * Math.Max(0f, savableLives))) : w.RiskCapProperty;

        /// <summary>R = R_raw × (1 + CapabilityLives) (§4.4: losing the only holder of a skill costs more than one life; APPROX A5).</summary>
        public static float Total(in RiskParts p, float capabilityLives) => Combine(p) * (1f + Math.Max(0f, capabilityLives));

        /// <summary>Two exposures of the same term on one route: 1 − (1 − a)(1 − b), term by term.</summary>
        public static RiskParts Join(in RiskParts a, in RiskParts b) => new RiskParts(
            Or(a.Pressure, b.Pressure), Or(a.Drowning, b.Drowning), Or(a.LowAir, b.LowAir), Or(a.Fire, b.Fire),
            Or(a.Radiation, b.Radiation), Or(a.Hostile, b.Hostile), Or(a.Lane, b.Lane));

        /// <summary>Drowning (APPROX A4): clamp((e − O₂s) / O₂s) for e seconds without suit oxygen, O₂s the bot's breath seconds.</summary>
        public static float Drowning(float exposure, float breathSeconds) =>
            breathSeconds <= 0f ? (exposure > 0f ? 1f : 0f) : Clamp01((exposure - breathSeconds) / breathSeconds);

        /// <summary>Low air (APPROX A4): LowOxygenDeath × clamp(e / LowOxygenSeconds).</summary>
        public static float LowAir(float exposure, Weights w) => w.LowOxygenDeath * Clamp01(exposure / Math.Max(w.LowOxygenSeconds, 1f));

        /// <summary>
        /// A dose against the vitality (fire, radiation; APPROX A4): clamp((dose / maxVitality − 0.5) / 0.5): nothing below half
        /// the vitality, certain death at all of it. The caller scales the dose by burn protection and frailty.
        /// </summary>
        public static float Dose(float dose, float maxVitality) => Clamp01((dose / Math.Max(maxVitality, 1f) - 0.5f) / 0.5f);

        /// <summary>A room with a known hostile (APPROX A4): HostileRoom × (armed ? ArmedFactor : 1) × (armour ? ArmourFactor : 1) × clamp(e / HostileExposure).</summary>
        public static float Hostile(float exposure, bool armed, bool armour, Weights w) =>
            w.HostileRoom * (armed ? w.ArmedFactor : 1f) * (armour ? w.ArmourFactor : 1f) * Clamp01(exposure / Math.Max(w.HostileExposure, 1f));

        /// <summary>Frailty: fire, radiation and hostiles count 1 / max(vitality share, VitalityFloor) more for a hurt bot (§4.4).</summary>
        public static float Frailty(float vitalityShare, Weights w) => 1f / Math.Max(Math.Min(vitalityShare, 1f), w.VitalityFloor);

        /// <summary>1 − (1 − a)(1 − b).</summary>
        private static float Or(float a, float b) => 1f - (1f - Clamp01(a)) * (1f - Clamp01(b));

        /// <summary>Keeps a chance within 0..1 (NaN: 0).</summary>
        private static float Clamp01(float x) => float.IsNaN(x) ? 0f : Math.Max(0f, Math.Min(1f, x));
    }
}
