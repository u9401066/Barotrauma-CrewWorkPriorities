// target: CrewWorkPriorities/CSharp/Shared/Domain/Mind/TraitTable.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP7 minds. Pure: BCL only, no game type, no clock.
// The table is the design's P.6 data (starting values, editable through <Minds><Trait .../>).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A personality as ten multipliers (1 = neutral, each within 0.5..2.0 before the strength scales it) and a whim.
    /// Nothing here is an emotion: these only bend bids, thresholds and lines, never a running clock.
    /// </summary>
    internal readonly struct TraitVector
    {
        /// <summary>How much danger weighs (fearful 1.8, tough 0.6).</summary>
        public readonly float Risk;
        /// <summary>Stress gains are divided by it.</summary>
        public readonly float Calm;
        /// <summary>Holding a continuous lease.</summary>
        public readonly float Duty;
        /// <summary>Getting to upkeep and chores sooner.</summary>
        public readonly float Diligence;
        /// <summary>Helping crewmates.</summary>
        public readonly float Social;
        /// <summary>Volunteering for work nobody took.</summary>
        public readonly float Initiative;
        /// <summary>Keeping what it started.</summary>
        public readonly float Stubborn;
        /// <summary>Noticing and reporting threats.</summary>
        public readonly float Vigilance;
        /// <summary>Fatigue and pain effects are divided by it.</summary>
        public readonly float Stamina;
        /// <summary>Bounded seeded noise in what it picks (0 for all but joker and crazy).</summary>
        public readonly float Whim;

        /// <summary>Builds a vector, each multiplier clamped to 0.5..2.0 and the whim to 0..0.2.</summary>
        public TraitVector(float risk, float calm, float duty, float diligence, float social, float initiative, float stubborn, float vigilance,
            float stamina, float whim)
        {
            Risk = Clamp(risk);
            Calm = Clamp(calm);
            Duty = Clamp(duty);
            Diligence = Clamp(diligence);
            Social = Clamp(social);
            Initiative = Clamp(initiative);
            Stubborn = Clamp(stubborn);
            Vigilance = Clamp(vigilance);
            Stamina = Clamp(stamina);
            Whim = Math.Max(0f, Math.Min(0.2f, whim));
        }

        /// <summary>The neutral vector (an unknown trait, brokenenglish, strength 0).</summary>
        public static readonly TraitVector Neutral = new TraitVector(1, 1, 1, 1, 1, 1, 1, 1, 1, 0);

        /// <summary>Keeps a multiplier inside the design's bound.</summary>
        public static float Clamp(float m) => float.IsNaN(m) ? 1f : Math.Max(0.5f, Math.Min(2f, m));
    }

    /// <summary>Vanilla's eight personality traits as vectors (DESIGN P.6), keyed by the trait's identifier; others are neutral.</summary>
    internal static class TraitTable
    {
        /// <summary>The shipped vectors.</summary>
        public static readonly IReadOnlyDictionary<string, TraitVector> Defaults = new Dictionary<string, TraitVector>(StringComparer.OrdinalIgnoreCase)
        {
            ["professional"] = new TraitVector(1.0f, 1.2f, 1.3f, 1.2f, 1.0f, 1.0f, 1.3f, 1.1f, 1.0f, 0f),
            ["laid-back"] = new TraitVector(0.9f, 1.5f, 0.9f, 0.8f, 1.1f, 0.7f, 0.8f, 0.9f, 1.1f, 0f),
            ["rude"] = new TraitVector(0.9f, 1.0f, 1.0f, 1.0f, 0.6f, 1.2f, 1.2f, 1.0f, 1.1f, 0f),
            ["tough"] = new TraitVector(0.6f, 1.3f, 1.1f, 1.0f, 0.9f, 1.1f, 1.1f, 0.9f, 1.5f, 0f),
            ["joker"] = new TraitVector(1.0f, 1.2f, 0.9f, 0.9f, 1.4f, 1.1f, 0.9f, 1.0f, 1.0f, 0.02f),
            ["brokenenglish"] = TraitVector.Neutral,
            ["fearful"] = new TraitVector(1.8f, 0.6f, 0.9f, 1.1f, 1.1f, 0.8f, 0.9f, 1.4f, 0.9f, 0f),
            ["crazy"] = new TraitVector(0.5f, 1.0f, 0.8f, 0.8f, 1.0f, 1.5f, 0.7f, 1.0f, 1.1f, 0.10f),
        };

        /// <summary>
        /// The vector for a trait identifier: an override from &lt;Minds&gt; first, then the shipped table, else neutral
        /// (<paramref name="known"/> false: the caller logs "[CWP 性格] 不認得的特質" once).
        /// </summary>
        public static TraitVector Of(string id, IReadOnlyDictionary<string, TraitVector> overrides, out bool known)
        {
            known = true;
            if (string.IsNullOrEmpty(id)) { known = false; return TraitVector.Neutral; }
            if (overrides != null && overrides.TryGetValue(id, out var v)) { return v; }
            if (Defaults.TryGetValue(id, out v)) { return v; }
            known = false;
            return TraitVector.Neutral;
        }

        /// <summary>Every line group of the catalog (Texts/Lines/Minds.*): the seven traits that speak differently and neutral.</summary>
        public static readonly string[] Groups = { "professional", "laid-back", "rude", "tough", "joker", "fearful", "crazy", "neutral" };

        /// <summary>The line group a trait speaks in (professional, laid-back, rude, tough, joker, fearful, crazy; else neutral).</summary>
        public static string Group(string id) =>
            !string.IsNullOrEmpty(id) && Defaults.ContainsKey(id) && !id.Equals("brokenenglish", StringComparison.OrdinalIgnoreCase) ? id.ToLowerInvariant() : "neutral";
    }
}
