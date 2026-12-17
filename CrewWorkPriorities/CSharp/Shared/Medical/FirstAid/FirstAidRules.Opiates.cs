using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// No more opiates for a patient with an opiate overdose (<see cref="OverdoseGuard"/>), and the same question for the
    /// medical knowledge: a painkiller isn't offered as the step before the wrench then, and the reports say why.
    /// </summary>
    internal static partial class FirstAidRules
    {
        private static readonly Identifier OpiateOverdose = "opiateoverdose".ToIdentifier();
        private static readonly Identifier OpiateTag = "opiate".ToIdentifier();
        /// <summary>Overdose strength from which no more opiates are given.</summary>
        private const float OverdoseLimit = 25f;
        private static readonly Dictionary<Character, double> overdoseNoted = new Dictionary<Character, double>();

        /// <summary>
        /// Vanilla only takes a little off a painkiller's score per point of overdose (morphine: -20 against +40 for pain),
        /// so bots kept injecting morphine into a bleeding crewmate: a 19% overdose and 37% addiction were seen in one
        /// fight, on top of the wounds. From <see cref="OverdoseLimit"/> no opiate (tagged so, or anything that adds to an
        /// opiate overdose) counts as a treatment for that patient.
        /// </summary>
        private static void OverdoseGuard(CharacterHealth health, Character patient, Dictionary<Identifier, float> suitability, Character user)
        {
            var overdose = health.GetAffliction(OpiateOverdose, allowLimbAfflictions: false);
            if (overdose == null || overdose.Strength < OverdoseLimit) { return; }
            bool blocked = false;
            foreach (var id in suitability.Keys.ToList())
            {
                if (suitability[id] <= 0f || !ItemPrefab.Prefabs.TryGet(id, out ItemPrefab item) || !IsOpiate(item)) { continue; }
                suitability[id] = -1f;
                blocked = true;
            }
            if (!blocked) { return; }
            double now = Timing.TotalTime;
            if (overdoseNoted.TryGetValue(patient, out double last) && now - last < 120.0) { return; }
            if (overdoseNoted.Count > 64) { overdoseNoted.Clear(); }
            overdoseNoted[patient] = now;
            Log.Problem(LogArea.Medical, $"[CWP 用藥] {patient.Name} 鴉片類藥物中毒 {overdose.Strength:0}% → {user.Name} 不再給嗎啡等鴉片類止痛藥，改用其他藥", Color.Orange);
        }

        /// <summary>Tagged an opiate, or adds to an opiate overdose (its own suitability against it is negative).</summary>
        private static bool IsOpiate(ItemPrefab item) => item.Tags.Contains(OpiateTag) || item.GetTreatmentSuitability(OpiateOverdose) < 0f;

        /// <summary>
        /// <see cref="OverdoseGuard"/> keeps this item from the patient now (an opiate, from an overdose of
        /// <see cref="OverdoseLimit"/>): the step engine doesn't offer it as a painkiller first, and the reports say why.
        /// </summary>
        internal static bool OpiateBlocked(CharacterHealth health, Identifier item) =>
            health?.GetAffliction(OpiateOverdose, allowLimbAfflictions: false) is Affliction overdose && overdose.Strength >= OverdoseLimit &&
            ItemPrefab.Prefabs.TryGet(item, out ItemPrefab prefab) && IsOpiate(prefab);
    }
}
