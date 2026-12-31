using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Who is hurt or down, and why nobody helps.</summary>
    internal static partial class Incidents
    {
        private static void UpdateCrew(List<Character> bots)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || !c.IsHuman || !Sides.IsCrew(c) || WorldState.Unplaced(c)) { continue; }
                string key = $"c{c.ID}";
                if (c.IsDead)
                {
                    if (deaths.Add(c.ID))
                    {
                        Log($"{Who(c)}：死亡 @{Place(c.CurrentHull)}");
                        entries.Remove(key);
                    }
                    continue;
                }
                // Neurotrauma's signs (organ failure, an infection, an arrest) need care whatever the vitality (2.20.0): unfit for
                // duty, or serious with something known to treat it (old gangrene with nothing to give isn't logged forever).
                bool needsCare = (AIObjectiveRescueAll.GetVitalityFactor(c) < Patients.CareThreshold(null, null, c)
                    && AIObjectiveRescueAll.GetTreatableAfflictions(c, ignoreTreatmentThreshold: false).Any()) ||
                    (Triage.Serious(c) && (Triage.OffDuty(c) || MedicalKnowledge.NeedsCare(c)));
                string state = c.IsIncapacitated ? "昏迷" : needsCare ? "需治療" : "正常";
                Track(key, Who(c), state, state != "正常", Health(c), () => DescribeHelp(c, bots), CrewRepeat);
            }
        }

        private static string Health(Character c)
        {
            var afflictions = AIObjectiveRescueAll.GetTreatableAfflictions(c, ignoreTreatmentThreshold: true)
                .Where(a => a.Strength >= 1f)
                .OrderByDescending(a => a.Strength)
                .Take(4)
                .Select(a => $"{a.Prefab.Name.Value} {a.Strength:0}");
            var signs = Triage.VitalsOf(c);
            string vital = signs.Serious ? $"{(signs.Critical ? "危急" : "嚴重")}：{signs.Text}｜" : "";
            return $"生命 {AIObjectiveRescueAll.GetVitalityFactor(c):0}%｜{vital}{string.Join("、", afflictions)} @{Place(c.CurrentHull)}";
        }

        private static (string Key, string Text) DescribeHelp(Character patient, List<Character> bots)
        {
            if (Casualty.Bedside(patient) is Character hand) { return ($"by{hand.ID}", $"{hand.Name} 治療中"); }
            if (patient.AIController is HumanAIController own && MedicDuty.RescueTarget(own) == patient) { return ("self", "自己治療中"); }
            if (patient.CurrentHull == null && OutsideRescue.Status(patient) is string outsideStatus) { return ("outside:" + outsideStatus, outsideStatus); }
            // 2.22.2 (ADDENDUM §20.2): a patient down on an enemy vessel is the Extract kind's (vanilla's rescue doesn't go there, C23).
            bool vessel = Fixes.IncidentEnemyVessel.On && patient.IsIncapacitated && Sides.PlaceOf(patient) == CrewWorkPriorities.Place.EnemyVessel;
            var keys = new List<string>();
            var reasons = new List<string>();
            foreach (var bot in bots)
            {
                if (bot == patient) { continue; }
                if (MedicDuty.RescueTarget((HumanAIController)bot.AIController) == patient) { return ($"by{bot.ID}", $"{bot.Name} 治療中"); }
                string why = Patients.VerdictWords(bot, patient, out var bar);
                keys.Add($"{bot.ID}:{(vessel ? "vessel" : bar.ToString())}");
                reasons.Add($"{bot.Name}：{(vessel ? Extract.WhyFor(bot, patient) : bar == TreatBar.None ? $"可以去，在做 {Busy(Manager(bot))}" : why)}");
            }
            if (reasons.Count == 0) { return ("none", "沒有能行動的 bot"); }
            // 2.27.0: the plan's one reason, then the board's own verdict per bot: what it went by, not a second look at the rules.
            var holder = OpenWork.CareHolder(Leases.Holder(Patients.TreatKey(patient)));
            string plan = holder != null && holder.IsBot ? $"{holder.Name} 接了，還沒在治" : CarePlan.Why(patient);
            return ($"{holder?.ID}|{CarePlan.Of(patient)?.Block}|{string.Join(",", keys)}", $"沒人在治療{(plan == null ? "" : $"（{plan}）")}｜{string.Join("；", reasons)}");
        }
    }
}
