using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One exception to the crew reserve, tied to a bedside finding and a single dose.</summary>
    internal static partial class Passengers
    {
        /// <summary>A reply can waive rationing only for the patient, caregiver and medicine the question named.</summary>
        private sealed class DoseChoice
        {
            public readonly Character Patient, Medic;
            public readonly Affliction Problem;
            public readonly Item Copy;
            public readonly Identifier Medicine;
            private readonly int settings = Config.Version;
            private double until;

            public DoseChoice(Character patient, Character medic, MedicalKnowledge.Finding finding, Item copy)
            {
                Patient = patient;
                Medic = medic;
                Problem = finding.Affliction;
                Medicine = finding.Item;
                Copy = copy;
            }

            public bool Granted => until > GameClock.Now;

            /// <summary>Bounded checks only while a question is open. Re-run the clinical assessment on yes.</summary>
            public bool Pending() =>
                until == 0 && settings == Config.Version && charts.TryGetValue(Patient, out var chart) && chart.Dose == this &&
                CanAskDose(Patient, Medic) && Problem.Strength > 0f && !Copy.Removed && Copy.ConditionPercentage >= 1f;

            /// <summary>A lost connection or an unseen panel grants nothing. Permit another bedside review in 15 seconds.</summary>
            public void Interrupted()
            {
                if (until != 0 || !charts.TryGetValue(Patient, out var chart) || chart.Dose != this) { return; }
                chart.Dose = null;
                chart.At = GameClock.Now - RecheckAfter + 15.0;
            }

            public bool Answer(byte choice)
            {
                if (until != 0 || !charts.TryGetValue(Patient, out var chart) || chart.Dose != this) { return false; }
                bool current = choice == 1 && Pending();
                // A second reply, including a late yes after refusal, cannot restore this question.
                until = -1;
                // No follows the actual wound, even if a different drug becomes the best option for it.
                // Skip and timeout wait a full two minutes from the reply, not from the earlier exam.
                if (choice == 2) { (chart.Declined ??= new HashSet<Affliction>()).Add(Problem); }
                if (choice == 3) { chart.AskAfter = GameClock.Now + RecheckAfter; }
                if (!current || !Available() || !StillIndicated())
                {
                    chart.Dose = null;
                    return false;
                }
                until = GameClock.Now + 60.0;
                RescueGate.ClearWait(Medic, Patient);
                Journal.Note("乘客", $"{Medic.Name} 獲准為 {Patient.Name} 動用最後一份 {ItemName(Medicine)}，限一次");
                return true;
            }

            /// <summary>Use the same lookup as the report, with bans, skill, contraindications and overdose protection.</summary>
            private bool StillIndicated()
            {
                if (examining || CrewStock(Patient, Medic, Medicine) != 1 || !HasProblem()) { return false; }
                var health = Patient.CharacterHealth;
                examining = true;
                try
                {
                    var fresh = MedicalKnowledge.AssessOne(Problem, Patient, Medic, health, new Dictionary<Identifier, float>(), HealthScanner.Usable(Medic));
                    return Candidate(fresh) && fresh.Item == Medicine;
                }
                finally { examining = false; }
            }

            private bool HasProblem() => Problem.Strength > 0f && Patient.CharacterHealth.GetAllAfflictions().Contains(Problem);

            public bool Available() => MedicalKnowledge.InStock(Copy) && Copy.Prefab.Identifier == Medicine &&
                SupplySource.Judge(Copy, RescueGate.GateAsk(Medic, Patient)) == SupplyMiss.None;

            /// <summary>The caller already filtered urgent cases, mission exemptions and unrestricted stock.</summary>
            public bool Allows(Character medic, Identifier item, int aboard) =>
                Granted && Medic == medic && Medicine == item && aboard == 1 && settings == Config.Version &&
                IsPassenger(Patient) && !Triage.Held(Patient) && HomeScope.IsAtHome(Patient) && HomeScope.IsAtHome(Medic) &&
                HasProblem() && Available();
        }

        private static bool CanAskDose(Character patient, Character medic) =>
            Config.Enabled && Config.IsAuthority && Settings.Report && Settings.Reserve > 0 && IsPassenger(patient) &&
            patient.CharacterHealth != null && !Triage.Held(patient) && !Urgent(patient) && !ForMission(patient) &&
            Config.IsManagedBot(medic) && !medic.IsIncapacitated && IsCaretaker(medic) && HomeScope.IsAtHome(patient) && HomeScope.IsAtHome(medic);

        /// <summary>Only a proven direct treatment. A preparatory step is no promise that the next item can be used.</summary>
        private static bool Candidate(MedicalKnowledge.Finding finding) =>
            finding?.Affliction != null && finding.Problem == null && !finding.Watched && finding.Then.IsEmpty &&
            !finding.Item.IsEmpty && finding.Aboard == 1 && MedicalKnowledge.IsMedicine(finding.Item) &&
            !ItemBans.Banned(finding.Item) && !MedicalKnowledge.IsReusable(finding.Item);

        private static DoseChoice LastDose(Chart chart, Character patient, Character medic, List<MedicalKnowledge.Finding> found)
        {
            if (found.Count == 0 || GameClock.Now < chart.AskAfter || !CanAskDose(patient, medic)) { return null; }
            chart.Declined?.RemoveWhere(a => a.Strength <= 0f || !patient.CharacterHealth.GetAllAfflictions().Contains(a));
            foreach (var f in found)
            {
                if (!Candidate(f) || chart.Declined?.Contains(f.Affliction) == true || CrewStock(patient, medic, f.Item) != 1) { continue; }
                var item = MedStock.Of(f.Item).FirstOrDefault(i => i.Prefab.Identifier == f.Item && MedicalKnowledge.InStock(i));
                if (item == null) { continue; }
                var dose = new DoseChoice(patient, medic, f, item);
                if (dose.Available()) { return dose; }
            }
            return null;
        }

        /// <summary>Keep the clinician by the patient. No player or a busy inbox leaves the normal reserve intact.</summary>
        private static void OfferDose(Chart chart, Character patient, Character medic, List<MedicalKnowledge.Finding> found)
        {
            if (!CrewDecisions.CanAskUrgent || chart.Dose?.Granted == true || LastDose(chart, patient, medic, found) is not DoseChoice dose) { return; }
            var player = CargoSpace.PickPlayer(aboard: true, canAnswer: c => CrewDecisions.CanShow(c) && Speech.Hears(medic, c));
            if (player == null) { return; }
            chart.Dose = dose;
            string Local(string name, string lang) => GameNames.In(name, lang) ?? name;
            bool asked = CrewDecisions.Ask($"passenger.{patient.ID}", medic,
                lang => Lines.GetIn(lang, "choice.passenger", "船上只剩最後一份[item]。要讓我用它治療乘客[patient]的[problem]嗎？",
                    ("item", Local(ItemName(dose.Medicine), lang)), ("patient", patient.DisplayName), ("problem", Local(dose.Problem.Prefab.Name.Value, lang))),
                dose.Pending, choice => dose.Answer(choice), urgent: true, recipient: player, interrupted: dose.Interrupted);
            if (!asked) { dose.Interrupted(); }
        }

        /// <summary>Clinical examinations see the reserve. Active permission is rechecked even inside a memo second.</summary>
        internal static bool FreshChoice(Character patient) =>
            examining || (charts.Count > 0 && patient != null && charts.TryGetValue(patient, out var chart) && chart.Dose?.Granted == true);

        private static bool AllowedDose(Character patient, Character medic, Identifier item, int aboard) =>
            charts.TryGetValue(patient, out var chart) && chart.Dose?.Allows(medic, item, aboard) == true;

        /// <summary>Only a dose applied by the game spends permission. Scoring it or fetching it never does.</summary>
        internal static void DoseGiven(Character patient, Character user, Item item)
        {
            if (patient == null || !charts.TryGetValue(patient, out var chart) || chart.Dose is not DoseChoice dose ||
                dose.Medic != user || item?.Prefab == null || item.Prefab.Identifier != dose.Medicine || !dose.Granted) { return; }
            chart.Dose = null;
            Journal.Note("乘客", $"{user.Name} 為 {patient.Name} 使用 {ItemName(dose.Medicine)}，一次許可已用完");
        }
    }
}
