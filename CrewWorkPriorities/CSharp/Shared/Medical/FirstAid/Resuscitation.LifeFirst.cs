using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The life-savers first. Vanilla's rescuer gives any carried item that scores above CPR before it fetches anything
    /// (AIObjectiveRescue.GiveTreatment), so a medic with bandages in its pocket kept bandaging a broken leg while the
    /// patient's heart had stopped and the adrenaline stayed in its cabinet. In arrest (<see cref="InArrest"/>), when
    /// something that saves the life can be had (carried, on the patient, or aboard where the rescuer may take it), only
    /// those stay on the list: what treats the arrest itself, ventricular fibrillation, the missing oxygen, blood or fluids
    /// for a blood loss that stops a heart, and what treats a Neurotrauma sign at its acute strength (the needle for a
    /// tamponade, the tourniquet for a cut artery: what stopped the heart) (<see cref="LifeAfflictions"/>); vanilla then gives the one carried or
    /// fetches one. Nothing obtainable: the list stays as it was (the blood and the bandage still help, and CPR goes on).
    /// The step engine's preparations for other wounds wait meanwhile (MedicalKnowledge.AddSteps asks <see cref="PausesSteps"/>).
    /// </summary>
    internal static partial class Resuscitation
    {
        private static readonly Identifier FibrillationId = "fibrillation".ToIdentifier(), HypoxemiaId = "hypoxemia".ToIdentifier(), BloodLossId = "bloodloss".ToIdentifier();
        /// <summary>Blood loss from which blood and fluids count as life-savers (Neurotrauma: the heart rate climbs to fibrillation from about 35).</summary>
        private const float BloodLossFrom = 35f;
        private const float FibrillationFrom = 10f, HypoxemiaFrom = 10f;

        /// <summary>Cardiac or respiratory arrest now (Neurotrauma), the life-savers' case.</summary>
        internal static bool InArrest(Character p) => CardiacArrest(p) || RespiratoryArrest(p);

        /// <summary>
        /// The afflictions on this patient whose treatments save the life now: the arrests, ventricular fibrillation,
        /// hypoxemia, vanilla's missing oxygen while it is below zero, blood loss from <see cref="BloodLossFrom"/>, and every
        /// Neurotrauma sign at its acute strength (<see cref="Triage.Signs"/>: a tamponade, a pneumothorax, a cut artery).
        /// </summary>
        internal static List<Identifier> LifeAfflictions(Character p)
        {
            var ids = new List<Identifier>();
            if (p?.CharacterHealth == null) { return ids; }
            if (CardiacArrest(p))
            {
                // 2.22.6 K2: each affliction that stops the heart (cardiacarrest alone today: CardiacIds).
                foreach (var id in CardiacIds)
                {
                    if (MedicalKnowledge.Strongest(p, id) > ArrestFrom) { ids.Add(id); }
                }
            }
            if (RespiratoryArrest(p)) { ids.Add(RespiratoryArrestId); }
            if (MedicalKnowledge.Strongest(p, FibrillationId) >= FibrillationFrom) { ids.Add(FibrillationId); }
            if (MedicalKnowledge.Strongest(p, HypoxemiaId) >= HypoxemiaFrom) { ids.Add(HypoxemiaId); }
            if (p.Oxygen < 0f && AfflictionPrefab.OxygenLow != null) { ids.Add(AfflictionPrefab.OxygenLow.Identifier); }
            if (MedicalKnowledge.Strongest(p, BloodLossId) >= BloodLossFrom) { ids.Add(BloodLossId); }
            foreach (var s in Triage.Rows)
            {
                // Not an organ past saving (lungs at 99: only a transplant) nor the arrests themselves (above).
                if (float.IsInfinity(s.Acute) || s.Arrest || s.Irreversible <= s.Acute) { continue; }
                var id = s.Id.ToIdentifier();
                if (!ids.Contains(id) && MedicalKnowledge.Strongest(p, id) >= s.Acute) { ids.Add(id); }
            }
            // 2.21.1: with no vitality left, what is taking it (5 or more: Ignis Latex burns) and has a known treatment saves the life too.
            // Only when no arrest or acute sign is the life threat (review 12-09: else wound salves went before CPR).
            if (p.Vitality <= 0f && ids.Count == 0)
            {
                foreach (var a in p.CharacterHealth.GetAllAfflictions())
                {
                    if (!ids.Contains(a.Identifier) && a.GetVitalityDecrease(p.CharacterHealth) >= 5f && MedicalKnowledge.RemediesFor(a.Identifier).Any()) { ids.Add(a.Identifier); }
                }
            }
            return ids;
        }

        /// <summary>The items known to treat this affliction (its own declaration and medical.xml), not by surgery and not ruled out (from="999").</summary>
        internal static IEnumerable<Identifier> SaversFor(Identifier affliction) =>
            MedicalKnowledge.RemediesFor(affliction).Where(r => r.From < 999f && string.IsNullOrEmpty(r.Requires) && !r.Skill.StartsWith("surgery", System.StringComparison.OrdinalIgnoreCase) &&
                    MedicalKnowledge.Unbacked(r.Item, affliction) == null) // 2.21.1: not a declaration the item's effects don't back
                .Select(r => r.Item).Distinct();

        /// <summary>The item saves this patient's life now (treats one of <see cref="LifeAfflictions"/>).</summary>
        internal static bool IsLifeSaver(Identifier item, Character p)
        {
            foreach (var id in LifeAfflictions(p))
            {
                if (SaversFor(id).Contains(item)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// From FirstAidRules.CriticalTreatmentPostfix, for a managed rescuer: in arrest, only the life-savers stay on the list
        /// when one of them can be had (see the class). Each list vanilla asks for (one per affliction's limb) is cut alike.
        /// </summary>
        internal static void LifeFirst(Character patient, Character user, Dictionary<Identifier, float> list)
        {
            if (!Settings.LifeFirst || patient == null || user == null || patient == user || list.Count == 0 || !LifeCase(patient)) { return; }
            var savers = new HashSet<Identifier>();
            foreach (var id in LifeAfflictions(patient)) { savers.UnionWith(SaversFor(id)); }
            var life = list.Where(p => p.Value > 0f && savers.Contains(p.Key)).Select(p => p.Key).ToList();
            // 2.22.8 lifefirst (8M-4): outside an arrest, bleeding control stays allowed beside the life-savers (it is one).
            if (!InArrest(patient)) { savers.UnionWith(SaversFor(BleedingId)); }
            // 2.21.0 g2 (<Resuscitation runner>): out of breath, vanilla does CPR instead of anything scoring below
            // −oxygen × 100, so a life-saver the runner brought could stay in the pocket: each one beats CPR (BeatsCpr).
            if (Settings.Runner && patient.Oxygen < 0f)
            {
                foreach (var id in life) { list[id] = BeatsCpr(list[id], patient.Oxygen, BestSuitability(id, patient)); }
            }
            if (life.Count == 0 || !life.Any(id => Obtainable(id, user, patient))) { return; }
            // Review medical-2: the dose check (2) asks exactly this decision (CutFor), not a looser "a saver is reachable".
            // Recheck 2 (r2c-3): only the rescuer's real list; a probe (RescueGate) or CWP's own look-up cuts nobody's choice.
            if (Probing == 0 && !MedicalKnowledge.LookingUp)
            {
                if (lifeCuts.Count > 64) { lifeCuts.Clear(); }
                lifeCuts[(patient, user)] = (Timing.TotalTime, life.First(id => Obtainable(id, user, patient)));
            }
            int dropped = 0;
            foreach (var id in list.Keys.ToList())
            {
                if (savers.Contains(id)) { continue; }
                list.Remove(id);
                dropped++;
            }
            if (dropped > 0) { NoteLifeFirst(patient, user, life); }
        }

        /// <summary>
        /// The best suitability <paramref name="item"/> has for one of the patient's life afflictions, as vanilla's rescuer
        /// multiplies the list's value by it before comparing with CPR (<see cref="SuitabilityFor"/>).
        /// </summary>
        internal static float BestSuitability(Identifier item, Character patient)
        {
            float best = 0f;
            ItemPrefab.Prefabs.TryGet(item, out var prefab);
            foreach (var aff in LifeAfflictions(patient)) { best = Math.Max(best, SuitabilityFor(item, prefab, aff, patient?.CharacterHealth)); }
            return best;
        }

        /// <summary>
        /// The item's suitability for one affliction as AfflictionPrefab.GetTreatmentSuitability counts it with CWP's postfix
        /// (MedicalKnowledge.SuitabilityPostfix): its own declaration (by the affliction's id or type, the larger) whenever it
        /// has one, even where medical.xml or Neurotrauma's table says more; else CWP's entry, only one whose conditions hold
        /// on <paramref name="health"/> (null: the best of them).
        /// </summary>
        internal static float SuitabilityFor(Identifier item, ItemPrefab prefab, Identifier affliction, CharacterHealth health = null)
        {
            if (prefab == null || !AfflictionPrefab.Prefabs.TryGet(affliction, out var aff)) { return 0f; }
            float declared = Math.Max(prefab.GetTreatmentSuitability(aff.Identifier), prefab.GetTreatmentSuitability(aff.AfflictionType));
            return declared > 0f ? declared : MedicalKnowledge.OwnEffect(aff, item, health, null);
        }

        /// <summary>The rescuer carries one, the downed patient does, or the rescuer may take one aboard (<see cref="RescueGate.Reachable"/>).</summary>
        private static bool Obtainable(Identifier id, Character rescuer, Character patient) =>
            RescueGate.Reachable(id, rescuer, patient) || (patient.IsIncapacitated && AIObjectiveRescue.FindMedicalItem(patient.Inventory, id) != null);

        /// <summary>
        /// The step engine waits with its preparations (a bandage before a cast) while the patient is in arrest and the
        /// life-savers come first: in play the broken leg's bandage was given before the adrenaline.
        /// </summary>
        internal static bool PausesSteps(Character patient, Identifier forAffliction) => PausesSteps(patient, forAffliction, null);

        /// <summary>
        /// <see cref="PausesSteps(Character, Identifier)"/> for one rescuer. 2.22.8 lifefirst (8M-4): also while the patient's
        /// signs are acute or the life is gone (<see cref="LifeCase"/>), but then only when the rescuer can have one of the
        /// life-savers (otherwise the cast's bandage is still worth giving). In arrest the steps always wait, as before.
        /// </summary>
        internal static bool PausesSteps(Character patient, Identifier forAffliction, Character user)
        {
            if (!Settings.LifeFirst || patient == null) { return false; }
            if (InArrest(patient)) { return !LifeAfflictions(patient).Contains(forAffliction); }
            if (user == null || !LifeCase(patient)) { return false; }
            var life = LifeAfflictions(patient);
            if (life.Contains(forAffliction)) { return false; }
            double now = Timing.TotalTime;
            if (saverSeen.TryGetValue((patient, user), out var seen) && now - seen.At < 1.0 && now >= seen.At) { return seen.Can; }
            bool can = false;
            foreach (var id in life)
            {
                foreach (var item in SaversFor(id)) { if (Obtainable(item, user, patient)) { can = true; break; } }
                if (can) { break; }
            }
            if (saverSeen.Count > 64) { saverSeen.Clear(); }
            saverSeen[(patient, user)] = (now, can);
            return can;
        }

        /// <summary>
        /// 2.22.8 review (medical-2): the life-saver <see cref="LifeFirst"/> cut this rescuer's list down to for this patient within
        /// the last <paramref name="within"/> s (a saver on vanilla's own list with value &gt; 0, so its row held, and obtainable),
        /// or null: for the dose check (2) (DoseLog.Checks.cs, 8M-2), which names it. Only a dose given after such a cut is a
        /// violation (APPROX: A-8.14, the 2 s window); a reachable saver whose row doesn't hold (blood loss under 40, given already, wrong blood type) is not.
        /// </summary>
        internal static Identifier? CutFor(Character patient, Character rescuer, double within)
        {
            if (patient == null || rescuer == null || !lifeCuts.TryGetValue((patient, rescuer), out var cut)) { return null; }
            double now = Timing.TotalTime;
            return now >= cut.At && now - cut.At <= within ? cut.Saver : null;
        }

        /// <summary>The last LifeFirst cut per (patient, rescuer): when, and the saver it kept (review medical-2).</summary>
        private static readonly Dictionary<(Character, Character), (double At, Identifier Saver)> lifeCuts = new Dictionary<(Character, Character), (double, Identifier)>();

        /// <summary>Whether a rescuer could have a life-saver for a patient (kept a second: the step engine asks per step).</summary>
        private static readonly Dictionary<(Character, Character), (double At, bool Can)> saverSeen = new Dictionary<(Character, Character), (double, bool)>();

        private static readonly Identifier BleedingId = "bleeding".ToIdentifier();

        /// <summary>
        /// The life-savers' case: an arrest (2.20.7), and with &lt;CareFixes lifefirst&gt; (2.22.8, FIXPLAN-1218 8M-4) also
        /// acute vital signs (Triage: rising hypoxemia, a growing tamponade…) or no life left while down.
        /// </summary>
        internal static bool LifeCase(Character p) =>
            p != null && (InArrest(p) || (Fixes.CareLifeFirst.On && (Triage.VitalsOf(p).Acute || (p.Vitality <= 0f && p.IsIncapacitated))));

        private static readonly Dictionary<Character, double> lifeNoted = new Dictionary<Character, double>();

        /// <summary>Above 0 while the board's probes look up what a bot could give (RescueGate.Allows): its list is cut alike, but nothing is said.</summary>
        internal static int Probing;

        private static void NoteLifeFirst(Character patient, Character user, List<Identifier> life)
        {
            if (Probing > 0) { return; }
            double now = Timing.TotalTime;
            if (lifeNoted.TryGetValue(patient, out double last) && now - last < 30.0) { return; }
            if (lifeNoted.Count > 64) { lifeNoted.Clear(); }
            lifeNoted[patient] = now;
            CrewWorkPriorities.Log.Line($"[CWP 急救] {patient.Name} {ArrestOf(patient) ?? "危急"}：{user.Name} 先用救命的（{string.Join("、", life.Take(4).Select(ItemName))}），其他傷先放著" +
                $"{(life.Any(id => AIObjectiveRescue.FindMedicalItem(user.Inventory, id) != null) ? "" : "；身上沒有，去拿")}", Microsoft.Xna.Framework.Color.LightGreen);
        }
    }
}
