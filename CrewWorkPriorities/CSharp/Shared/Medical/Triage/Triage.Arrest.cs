using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The forecast in arrest (2.20.7, &lt;Triage arrest&gt;). Neurotrauma's hypoxemia and brain damage grow by its own code,
    /// not by their affliction files, so the forecast saw nothing coming for someone in arrest: a rescued survivor in
    /// cardiac and respiratory arrest at 0 % had no "dying within" line, and the drag gate ("won't last the drag") never
    /// held. In arrest the forecast now runs Neurotrauma CS 2.0.18's rules (NTAfflictionsToAdd.cs, NTStats.cs) along with
    /// vanilla's: available oxygen is 0 in cardiac arrest or a respiratory arrest nothing ventilates (else vanilla's oxygen
    /// less fibrillation), hypoxemia rises by
    /// (50 − available) / 8 a second plus what low blood pressure and blood loss add, and brain damage by hypoxemia / 100
    /// a second plus its other causes; the brain damage's own vitality stages then bring the death. Nobody helps in this
    /// forecast, as for the rest of it.
    /// </summary>
    internal static partial class Triage
    {
        private sealed class ArrestRates
        {
            private static readonly Identifier Hypoxemia = "hypoxemia".ToIdentifier(), Brain = "neurotrauma".ToIdentifier(),
                Cardiac = "cardiacarrest".ToIdentifier(), Fibrillation = "fibrillation".ToIdentifier(), Pressure = "bloodpressure".ToIdentifier(),
                Loss = "bloodloss".ToIdentifier(), Pneumothorax = "pneumothorax".ToIdentifier(), Stroke = "stroke".ToIdentifier(),
                Sepsis = "sepsis".ToIdentifier(), Liver = "liverdamage".ToIdentifier(), Kidney = "kidneydamage".ToIdentifier(),
                Shock = "traumaticshock".ToIdentifier(), Mannitol = "afmannitol".ToIdentifier(), Respiratory = "respiratoryarrest".ToIdentifier(),
                Ventilation = "artificialventilation".ToIdentifier();

            /// <summary>Held at their strength now over the forecast (what the arrest changes slowly, or not at all).</summary>
            private float available, pressure, blood, stroke, sepsis, liver, kidney, shock, mannitol;

            /// <summary>The rates for this patient, or null: not in arrest, the setting off, or without Neurotrauma.</summary>
            internal static ArrestRates For(Character c, CharacterHealth health, List<Part> parts)
            {
                if (!Settings.Arrest || !VitalsActive || !VitalsOf(c).Arrest || !AfflictionPrefab.Prefabs.TryGet(Hypoxemia, out var hypoxemia) ||
                    !AfflictionPrefab.Prefabs.TryGet(Brain, out var brain)) { return null; }
                float S(Identifier id) => MedicalKnowledge.Strongest(c, id);
                var rates = new ArrestRates
                {
                    // No breath and nothing breathing for them (a bed's ventilation): the lungs empty within seconds.
                    available = S(Cardiac) > 1f || (S(Respiratory) > 0.5f && S(Ventilation) <= 0.1f) ? 0f : Math.Clamp(c.Oxygen, 0f, 100f) * (1f - S(Fibrillation) / 100f),
                    pressure = S(Pressure),
                    blood = Math.Clamp(100f - S(Loss), 0f, 100f),
                    stroke = S(Stroke), sepsis = S(Sepsis), liver = S(Liver), kidney = S(Kidney), shock = S(Shock), mannitol = S(Mannitol),
                };
                rates.available = Math.Min(rates.available, 100f - S(Pneumothorax) / 2f);
                Ensure(health, parts, hypoxemia);
                Ensure(health, parts, brain);
                return rates;
            }

            /// <summary>Both are run even while still at 0 (they start growing at once).</summary>
            private static void Ensure(CharacterHealth health, List<Part> parts, AfflictionPrefab prefab)
            {
                foreach (var p in parts) { if (p.Affliction.Prefab == prefab) { return; } }
                parts.Add(new Part { Affliction = prefab.Instantiate(0f), Factor = 1f, Resist = health.GetResistance(prefab, LimbType.None) });
            }

            /// <summary>Neurotrauma's rate for hypoxemia or brain damage (per second), from the strengths the forecast has reached; false: not one of them.</summary>
            internal bool Rate(Affliction a, List<Part> parts, out float rate)
            {
                rate = 0f;
                if (a.Identifier == Hypoxemia)
                {
                    float own = (50f - available) / 8f;
                    if (own <= 0f) { own *= 2f; }
                    rate = own - Math.Min(0f, (pressure - 70f) / 7f) - Math.Min(0f, (blood - 60f) / 4f);
                    return true;
                }
                if (a.Identifier != Brain) { return false; }
                float hypoxemia = 0f;
                foreach (var p in parts) { if (p.Affliction.Identifier == Hypoxemia) { hypoxemia = p.Strength; break; } }
                rate = -0.1f + hypoxemia / 100f + Math.Clamp(stroke, 0f, 20f) * 0.1f + sepsis / 100f * 0.4f + liver / 800f + kidney / 1000f + shock / 100f;
                rate = rate > 0f ? rate * (1f - Math.Clamp(mannitol, 0f, 0.5f)) : rate < -0.04f ? rate * 2.5f : rate;
                return true;
            }
        }
    }
}
