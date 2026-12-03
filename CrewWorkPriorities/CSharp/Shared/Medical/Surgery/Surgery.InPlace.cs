using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a medic does where the patient lies before the drag, and for how long at most: for a wound only surgery cures,
    /// what it carries that helps now (the bed does nothing for the wound until someone operates), up to 20 s; for a
    /// respiratory arrest whose oxygen is already low, the bag valve mask it carries, up to 8 s (Neurotrauma's bag with an
    /// oxygen tank takes 100 oxygen loss at once: the patient then arrives with less hypoxemia). Only what is carried
    /// counts: what would have to be fetched gets brought to the bed anyway.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>A medic treats a patient for surgery in place this long at most before the drag (it goes on by the bed).</summary>
        internal const double TreatFirstFor = 20.0;
        /// <summary>A respiratory arrest is bagged in place this long at most before the drag to the bed's ventilation.</summary>
        internal const double AirwayFirstFor = 8.0;
        /// <summary>Below this oxygen Neurotrauma's hypoxemia rises ((50 − oxygen) / 8 a second): bag first if a bag is at hand.</summary>
        internal const float AirwayBelow = 50f;
        /// <summary>The carrier is at the patient (vanilla treats from 100 px): the in-place time counts from then.</summary>
        private const float AtPatient = 150f;

        /// <summary>When a medic next to the patient began treating in place before the drag (<see cref="TreatsFirst"/>, <see cref="AirwayFirst"/>).</summary>
        private static readonly Dictionary<Character, double> treatingFirst = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> airwayFirst = new Dictionary<Character, double>();

        /// <summary>The note while the medic treats in place before the drag (the test harness looks for its start).</summary>
        internal const string TreatFirstNote = "先就地處置（醫官身上有能用的），處置完再拖去病床（最多 20 秒）";
        /// <summary>The note while the medic bags a respiratory arrest before the drag (the harness counts it like the one above).</summary>
        internal const string AirwayFirstNote = "先就地處置：用身上的通氣器材把氧氣補回來，再拖去病床（最多 8 秒）";

        /// <summary>The test harness: the medic began treating this patient in place at <paramref name="at"/> (NaN: not yet).</summary>
        internal static void SetTreatingFirst(Character p, double at)
        {
            if (p == null) { return; }
            if (double.IsNaN(at)) { treatingFirst.Remove(p); airwayFirst.Remove(p); }
            else { treatingFirst[p] = at; airwayFirst[p] = at; }
            decisions.Clear();
        }

        /// <summary>A transfer started (or the round, the test): in-place time starts over (null: for everyone).</summary>
        private static void ForgetInPlace(Character p)
        {
            if (p == null)
            {
                treatingFirst.Clear();
                airwayFirst.Clear();
                return;
            }
            treatingFirst.Remove(p);
            airwayFirst.Remove(p);
        }

        private static void PruneInPlace(double now)
        {
            if (treatingFirst.Count > 32) { foreach (var k in treatingFirst.Where(p => now - p.Value > 10 * TreatFirstFor).Select(p => p.Key).ToList()) { treatingFirst.Remove(k); } }
            if (airwayFirst.Count > 32) { foreach (var k in airwayFirst.Where(p => now - p.Value > 10 * TreatFirstFor).Select(p => p.Key).ToList()) { airwayFirst.Remove(k); } }
        }

        /// <summary>
        /// The carrier treats this patient in place before dragging them to the bed: it (or the patient, down) carries
        /// something it can give them now, and since it got to them less than <see cref="TreatFirstFor"/> passed. Not for
        /// what would have to be fetched (fetched, it would be brought to the bed anyway), and never for ever: a condition
        /// that keeps coming back (or a treatment that keeps being suitable) no longer holds the drag up after that.
        /// </summary>
        internal static bool TreatsFirst(Character patient, Character carrier) =>
            patient != null && carrier != null && AtHand(patient, carrier) && Window(treatingFirst, patient, carrier, TreatFirstFor);

        /// <summary>
        /// A respiratory arrest whose oxygen is below <see cref="AirwayBelow"/> (its hypoxemia rising) is bagged first when
        /// the carrier (or the patient, down) carries something for the missing oxygen, for <see cref="AirwayFirstFor"/> at
        /// most; with the oxygen back up the drag starts at once. Without a bag the drag goes now: the bed is the nearest
        /// ventilation.
        /// </summary>
        internal static bool AirwayFirst(Character patient, Character carrier) =>
            patient != null && carrier != null && patient.Oxygen < AirwayBelow && AirwayAtHand(patient, carrier) && Window(airwayFirst, patient, carrier, AirwayFirstFor);

        /// <summary>Still within the in-place time (it starts when the carrier gets to the patient; on the way it holds the drag back).</summary>
        private static bool Window(Dictionary<Character, double> started, Character patient, Character carrier, double limit)
        {
            double now = Timing.TotalTime;
            bool there = Vector2.Distance(carrier.WorldPosition, patient.WorldPosition) < AtPatient;
            if (!started.TryGetValue(patient, out double since) || now - since > 10 * TreatFirstFor)
            {
                // Still on the way: it treats first once there.
                if (!there) { return true; }
                started[patient] = since = now;
            }
            return now - since < limit;
        }

        /// <summary>The carrier (or the patient, down) carries something vanilla's rescuer would give this patient now.</summary>
        internal static bool AtHand(Character patient, Character carrier) => Usable(patient, carrier, _ => true);

        /// <summary>The same, among what helps against the missing oxygen (Neurotrauma's bag valve mask, an oxygen mask…).</summary>
        internal static bool AirwayAtHand(Character patient, Character carrier)
        {
            var oxygen = patient?.CharacterHealth?.oxygenLowAffliction?.Prefab.Identifier ?? "oxygenlow".ToIdentifier();
            return Usable(patient, carrier, id => ItemPrefab.Prefabs.TryGet(id, out var item) && item.GetTreatmentSuitability(oxygen) > 0f);
        }

        private static bool Usable(Character patient, Character carrier, System.Func<Identifier, bool> which)
        {
            if (patient?.CharacterHealth == null || carrier?.Inventory == null) { return false; }
            var usable = new Dictionary<Identifier, float>();
            MedicalKnowledge.Lookup(patient.CharacterHealth, usable, carrier, null);
            return usable.Any(p => p.Value > 0f && which(p.Key) && (AIObjectiveRescue.FindMedicalItem(carrier.Inventory, p.Key) != null ||
                (patient.IsIncapacitated && AIObjectiveRescue.FindMedicalItem(patient.Inventory, p.Key) != null)));
        }
    }
}
