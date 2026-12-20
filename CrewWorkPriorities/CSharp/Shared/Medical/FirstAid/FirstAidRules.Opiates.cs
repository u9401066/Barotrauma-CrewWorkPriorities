using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// No more opiates for a patient with an opiate overdose (<see cref="OverdoseGuard"/>), and since 2.22.8 (opiateguard)
    /// none in arrest or with low blood oxygen; the same question for the medical knowledge: a painkiller isn't offered
    /// as the step before the wrench then, isn't named as missing or crafted for the patient, and the reports say why.
    /// </summary>
    internal static partial class FirstAidRules
    {
        private static readonly Identifier OpiateOverdose = "opiateoverdose".ToIdentifier();
        private static readonly Identifier OpiateTag = "opiate".ToIdentifier();
        /// <summary>Overdose strength from which no more opiates are given (the 2.22.7 rule, and without Neurotrauma).</summary>
        private const float OverdoseLimit = 25f;
        /// <summary>2.22.8 opiateguard: overdose and hypoxemia strengths from which no opiate is given (FIXPLAN-1218 8M-3).</summary>
        internal const float OverdoseBar = 10f, HypoxemiaBar = 30f;
        // Neurotrauma CS (workshop 3744761298) ids: XML/Afflictions/Lungs.xml:5, Heart.xml:17, Blood.xml:11.
        private static readonly Identifier RespiratoryArrest = "respiratoryarrest".ToIdentifier(), CardiacArrest = "cardiacarrest".ToIdentifier(),
            Hypoxemia = "hypoxemia".ToIdentifier();
        private static readonly Dictionary<Character, double> overdoseNoted = new Dictionary<Character, double>();

        /// <summary>
        /// Vanilla only takes a little off a painkiller's score per point of overdose (morphine: -20 against +40 for pain),
        /// so bots kept injecting morphine into a bleeding crewmate: a 19% overdose and 37% addiction were seen in one
        /// fight, on top of the wounds. From <see cref="OverdoseLimit"/> no opiate (tagged so, or anything that adds to an
        /// opiate overdose) counts as a treatment for that patient.
        /// </summary>
        private static void OverdoseGuard(CharacterHealth health, Character patient, Dictionary<Identifier, float> suitability, Character user)
        {
            if (OpiateBar(health) is not string why) { return; }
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
            Log.Problem(LogArea.Medical, $"[CWP 用藥] {patient.Name} {why} → {user.Name} 不再給嗎啡等鴉片類止痛藥，改用其他藥", Color.Orange);
        }

        /// <summary>
        /// Why no opiate may be given to this patient now, or null. 2.22.8 (FIXPLAN-1218 8M-3, &lt;CareFixes opiateguard&gt;),
        /// with Neurotrauma: an opiate depresses breathing (Neurotrauma's fentanyl and DSW's enriched opiates add oxygen
        /// loss with every dose), so none for a patient in respiratory or cardiac arrest, with hypoxemia from
        /// <see cref="HypoxemiaBar"/> or an overdose from <see cref="OverdoseBar"/>. Otherwise (and with the switch off) an
        /// overdose from <see cref="OverdoseLimit"/>.
        /// </summary>
        internal static string OpiateBar(CharacterHealth health)
        {
            if (health == null) { return null; }
            float overdose = NoLimbStrength(health, OpiateOverdose);
            // R37 nt-presence: Neurotrauma's opiate model (oxygen loss per dose, its arrest and hypoxemia afflictions)
            if (Fixes.CareOpiateGuard.On && NtBridge.Present)
            {
                if (NoLimbStrength(health, RespiratoryArrest) > 0f) { return "呼吸停止"; }
                if (NoLimbStrength(health, CardiacArrest) > 0f) { return "心跳停止"; }
                if (NoLimbStrength(health, Hypoxemia) >= HypoxemiaBar) { return $"血氧過低 {NoLimbStrength(health, Hypoxemia):0}"; }
                if (overdose >= OverdoseBar) { return $"鴉片類藥物中毒 {overdose:0}%"; }
                return null;
            }
            return overdose >= OverdoseLimit ? $"鴉片類藥物中毒 {overdose:0}%" : null;
        }

        /// <summary>
        /// 2.22.8 review (medical-1): why no opiate may be given as a surgery's anaesthesia now, or null: only the 2.22.7 overdose
        /// rule (<see cref="OverdoseLimit"/>), never opiateguard's arrest, hypoxemia or low overdose bars. The drain or the
        /// tamponade op is what cures the hypoxemia; withholding its painkiller stopped the cure (Surgery.Painkiller, DoseLog (3)).
        /// The surgery's own overdose limit (&lt;SurgeryRules overdose&gt;, DoseOk) still applies on top.
        /// </summary>
        internal static string AnaesthesiaBar(CharacterHealth health)
        {
            if (health == null) { return null; }
            float overdose = NoLimbStrength(health, OpiateOverdose);
            return overdose >= OverdoseLimit ? $"鴉片類藥物中毒 {overdose:0}%" : null;
        }

        /// <summary>The strength of an affliction on no limb (0: none).</summary>
        private static float NoLimbStrength(CharacterHealth health, Identifier id) =>
            health.GetAffliction(id, allowLimbAfflictions: false)?.Strength ?? 0f;

        /// <summary>Tagged an opiate, or adds to an opiate overdose (its own suitability against it is negative).</summary>
        private static bool IsOpiate(ItemPrefab item) => item.Tags.Contains(OpiateTag) || item.GetTreatmentSuitability(OpiateOverdose) < 0f;

        /// <summary>
        /// <see cref="OverdoseGuard"/> keeps this item from the patient now (an opiate, see <see cref="OpiateBar"/>): the step
        /// engine doesn't offer it as a painkiller first, the missing list and the craft targets leave it out, and the
        /// reports say why.
        /// </summary>
        internal static bool OpiateBlocked(CharacterHealth health, Identifier item) =>
            OpiateBar(health) != null && ItemPrefab.Prefabs.TryGet(item, out ItemPrefab prefab) && IsOpiate(prefab);

        /// <summary>The item is an opiate (tagged so, or it adds to an opiate overdose): for the dose checks.</summary>
        internal static bool IsOpiate(Identifier item) => ItemPrefab.Prefabs.TryGet(item, out ItemPrefab prefab) && IsOpiate(prefab);
    }
}
