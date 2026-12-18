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
            if (patient.AIController is HumanAIController own && MedicDuty.RescueTarget(own) == patient) { return ("self", "自己治療中"); }
            if (patient.CurrentHull == null && OutsideRescue.Status(patient) is string outsideStatus) { return ("outside:" + outsideStatus, outsideStatus); }
            var keys = new List<string>();
            var reasons = new List<string>();
            foreach (var bot in bots)
            {
                if (bot == patient) { continue; }
                if (MedicDuty.RescueTarget((HumanAIController)bot.AIController) == patient) { return ($"by{bot.ID}", $"{bot.Name} 治療中"); }
                var (code, text) = RescueBlocker(patient, bot);
                keys.Add($"{bot.ID}:{code}");
                reasons.Add($"{bot.Name}：{text}");
            }
            return reasons.Count == 0
                ? ("none", "沒有能行動的 bot")
                : (string.Join(",", keys), "沒人在治療｜" + string.Join("；", reasons));
        }

        private static (string Code, string Text) RescueBlocker(Character patient, Character bot)
        {
            var manager = Manager(bot);
            var rescue = manager.CurrentOrder as AIObjectiveRescueAll ?? manager.GetObjective<AIObjectiveRescueAll>();
            if (rescue == null) { return ("norescue", $"沒有急救工作（在做 {Busy(manager)}）"); }
            if (rescue.Targets.Contains(patient)) { return ("listed", $"已列入但在做 {Busy(manager)}，急救 p={rescue.Priority:0}"); }
            // 2.21.1: CWP's own reasons first, each asked without side effects (12-09: 90 of these were "不符原版急救條件").
            if (CwpBlocker(patient, bot) is (string, string) own) { return own; }
            bool valid, minor;
            RescueGate.Quiet = true;
            try { valid = AIObjectiveRescueAll.IsValidTarget(patient, bot, out minor); }
            finally { RescueGate.Quiet = false; }
            if (!valid)
            {
                if (minor) { return ("minor", "判定傷勢輕微"); }
                if (patient.CurrentHull == null && bot.Submarine != null) { return ("outside", OutsideRescue.Status(patient) ?? "傷患在船外（原版船內的人不出艙救人，只有同在船外的隊友會救）"); }
                var ai = (HumanAIController)bot.AIController;
                if (patient.CurrentHull != null && ai.UnsafeHulls.Contains(patient.CurrentHull) && !manager.IsOrder(rescue))
                {
                    bool overridden = patient.IsIncapacitated && Config.IsManagedBot(bot);
                    return ("unsafe", overridden ? "傷患所在房間著火或有敵人" : "傷患所在房間危險");
                }
                if (!bot.IsMedic && bot != WorldState.ActingMedic)
                {
                    if (Config.GetProfile(bot)?.FirstAid != true) { return ("nofirstaid", "非醫師、沒開急救"); }
                    if (MedicDuty.HasFreeMedicFor(patient, bot)) { return ("medic", "留給醫師（醫師較近或傷勢不急）"); }
                    if (Character.CharacterList.Any(c => c != bot && c != patient && c.AIController is HumanAIController other &&
                        MedicDuty.RescueTarget(other) == patient && (!WorldState.IsCaregiver(c) || MedicDuty.MedicFirst(c, patient, bot))))
                    {
                        return ("helper", "已有其他人負責");
                    }
                }
                if (patient.CurrentHull != null &&
                    Character.CharacterList.Any(c => c.CurrentHull == patient.CurrentHull && !Sides.Friendly(bot, c) && HumanAIController.IsActive(c)))
                {
                    return ("enemy", "傷患房間有敵人（等武裝船員清除）");
                }
                if (patient.IsBot && patient.AIController is HumanAIController patientAI && HumanAIController.IsActive(patient))
                {
                    var pm = patientAI.ObjectiveManager;
                    if (pm.HasActiveObjective<AIObjectiveCombat>()) { return ("fighting", "傷患正在戰鬥（危急時會自己用身上的藥）"); }
                    if (pm.HasActiveObjective<AIObjectiveFindSafety>()) { return ("fleeing", "傷患正在逃離危險區"); }
                    if (pm.HasActiveObjective<AIObjectiveAirPocket>()) { return ("fleeing", "傷患沒有潛水衣，正在躲水壓"); }
                    if (pm.HasActiveObjective<AIObjectiveRescue>()) { return ("selftreat", "傷患正在自我治療"); }
                }
                if (bot.GetDamageDoneByAttacker(patient) > 0)
                {
                    return Config.IsManagedBot(bot)
                        ? ("attacker", "正在與傷患交戰")
                        : ("attacker", "傷患剛誤傷過他（原版不救攻擊過自己的人）");
                }
                return ("invalid", "不符原版急救條件");
            }
            if (!rescue.ReportedTargets.Contains(patient)) { return ("unaware", "不知道有傷患（沒看到也沒人回報）"); }
            return ("known", "已得知，但暫未排入（剛處理完或暫時略過）");
        }

        /// <summary>
        /// Why CWP keeps this bot from the patient, as its first-aid target check would (null: nothing of CWP's): the rescue
        /// gate, a stasis or hold, our station's gate, the reactor warden's leash, the work board's Treat lease; 2.22.2: a patient
        /// down on an enemy vessel (Extract.WhyFor: "倒在敵船（拖出：X / 等掩護 / 沒人能去：原因）").
        /// </summary>
        private static (string Code, string Text)? CwpBlocker(Character patient, Character bot)
        {
            bool life = FirstAidRules.LifeCritical(patient);
            // 2.22.2 (ADDENDUM §20.2): a patient down on an enemy vessel is the Extract kind's (vanilla's rescue doesn't go there, C23).
            if (bot != patient && Fixes.IncidentExtract.On && Fixes.IncidentEnemyVessel.On && patient.IsIncapacitated && Sides.PlaceOf(patient) == CrewWorkPriorities.Place.EnemyVessel)
            {
                return ("vessel", Extract.WhyFor(bot, patient));
            }
            if (Config.IsManagedBot(bot) && !RescueGate.Allows(bot, patient)) { return ("gate", RescueGate.Explain(bot, patient)); }
            if (bot != patient && Triage.Held(patient)) { return ("held", "停滯或刻意保留"); }
            if (bot != patient && HomeScope.Station != null && patient.CurrentHull?.Submarine is Submarine where && where == HomeScope.Station &&
                !HomeScope.MayWorkAt(bot, where, HomeWork.Rescue, life, FirstAidRules.StationCapExempt(patient))) { return ("station", "哨站的病人，不在這個 bot 的範圍"); }
            if (bot != patient && Roster.TetherBlocks(bot, patient.CurrentHull, life)) { return ("tether", "崗位不能離開"); }
            if (bot != patient && !Patients.TreatAllows(bot, patient)) { return ("board", "工作板派給別人治療"); }
            return null;
        }
    }
}
