using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 乘客先評估再治療 (look first, then treat). A passenger isn't crew, and a mission patient keeps getting worse
    /// whatever is done: treating everything at once used up the ship's medicine in the first minutes. Now the medic who
    /// reaches a passenger first looks them over and reports on the radio what they have, what would treat it here and
    /// how many of that are aboard, what can't be done aboard, and the plan. Until it's urgent (<see cref="Patients.IsUrgent"/>,
    /// the same answer as for the crew: down, out of breath, critical, Neurotrauma's acute signs, dying within the
    /// forecast, or vitality below <see cref="Settings.UrgentBelow"/>) one caretaker treats them (a medic; without one, the
    /// bot best at medicine) and the last <see cref="Settings.Reserve"/> of each supply stay for the crew (not a reusable
    /// device, nothing of it is used up: <see cref="Rationed"/>, <see cref="MedicalKnowledge.IsReusable"/>). When it's
    /// urgent, the medic and one helper act at once with whatever is aboard. care="full" turns this off (treated like a
    /// player). A dweller's medicine comes from the station (RescueGate): it is only rationed when the station has none
    /// and the sub's would be used.
    /// </summary>
    internal static partial class Passengers
    {
        private sealed class Chart
        {
            public double At;
            public readonly HashSet<Identifier> Seen = new HashSet<Identifier>();
            public DoseChoice Dose;
            public HashSet<Affliction> Declined;
            public double AskAfter;
        }

        /// <summary>Looked over again (for something new and serious) at most this often.</summary>
        private const double RecheckAfter = 120.0;
        private const float NewProblem = 20f;
        private const int Listed = 4;
        private static readonly Identifier MedicalSkill = "medical".ToIdentifier();

        private static Dictionary<Character, Chart> charts => Mine.charts;
        /// <summary>Passenger and supply left for the crew (once each, for the summary).</summary>
        private static HashSet<(Character, Identifier)> keptFor => Mine.keptFor;
        private static ref bool examining => ref Mine.examining;
        private static ref int examined => ref Mine.examined;

        /// <summary>A medic has looked this passenger over (the first look happens even with nothing to give).</summary>
        internal static bool Charted(Character p) => charts.ContainsKey(p);

        /// <summary>Urgent: <see cref="Patients.IsUrgent"/>, the one answer for every patient (2.20.7; it was only the forecast and the vitality here).</summary>
        internal static bool Urgent(Character p) => Patients.IsUrgent(p);

        /// <summary>Who looks after passengers while it isn't urgent: a medic; without one awake, the managed bot best at medicine.</summary>
        private static bool IsCaretaker(Character bot)
        {
            if (bot.IsMedic) { return true; }
            var crew = Character.CharacterList.Where(c => c.IsBot && !c.IsDead && !c.IsIncapacitated && Patients.IsCrew(c) && Config.IsManagedBot(c)).ToList();
            if (crew.Any(c => c.IsMedic)) { return false; }
            return crew.OrderByDescending(c => c.GetSkillLevel(MedicalSkill)).ThenBy(c => c.ID).FirstOrDefault() == bot;
        }

        /// <summary>
        /// From the first-aid target check, once vanilla's own checks passed: whether this bot is the one to treat this
        /// passenger now (it was five bots at once, with a mechanic and a guard using up the thiamine).
        /// </summary>
        internal static bool MayTreat(Character bot, Character p)
        {
            if (!Settings.Report) { return true; }
            int others = Character.CharacterList.Count(c => c != bot && c.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) == p);
            if (Urgent(p)) { return bot.IsMedic ? others < 2 : others == 0 && !MedicDuty.HasFreeMedicFor(p, bot); }
            return others == 0 && IsCaretaker(bot);
        }

        /// <summary>
        /// From <see cref="FirstAidRules.CriticalTreatmentPostfix"/>, after what may be used at all was decided: the first
        /// time the rescuer stands at the passenger it looks them over and reports; while it isn't urgent, a supply down to
        /// the crew's reserve isn't used on them.
        /// </summary>
        internal static void Ration(Character p, Character medic, Dictionary<Identifier, float> suitability)
        {
            if (examining || !Settings.Report || suitability.Count == 0 || !TreatedNow(p) || medic == p) { return; }
            bool urgent = Urgent(p);
            if (medic.CanInteractWith(p)) { Examine(p, medic, urgent); }
            // 2.20.7: whoever a mission of the round depends on (Patients.MissionCritical) isn't rationed at all.
            if (urgent || Settings.Reserve <= 0 || ForMission(p)) { return; }
            foreach (var id in suitability.Keys.ToList())
            {
                if (suitability[id] <= 0f) { continue; }
                int aboard = CrewStock(p, medic, id);
                if (!Rationed(aboard, Settings.Reserve, MedicalKnowledge.IsReusable(id)) || AllowedDose(p, medic, id, aboard)) { continue; }
                suitability.Remove(id);
                // None aboard isn't kept for anyone (only no "I need X" for something that isn't there).
                if (aboard > 0 && keptFor.Add((p, id)))
                {
                    Log.Problem(LogArea.Medical, $"[CWP 乘客] {p.Name} 還不危急：{ItemName(id)} 船上只剩 {aboard}，留給船員（生命 {AIObjectiveRescueAll.GetVitalityFactor(p):0}%）", Color.Yellow);
                }
            }
        }

        /// <summary>
        /// How many of the crew's own this patient's treatment would use from: the sub's count; for a dweller none while the
        /// station has its own (RescueGate takes the station's first, so the crew's reserve isn't touched).
        /// </summary>
        private static int CrewStock(Character p, Character medic, Identifier id) =>
            medic != null && Patients.StaysInPlace(p) && MedicalKnowledge.StationStock(id, RescueGate.GateAsk(medic, p)) > 0
                ? int.MaxValue : MedicalKnowledge.CountAboard(id);

        /// <summary>
        /// <see cref="Ration"/> would keep this supply from the passenger now (not urgent, the last few aboard). The step
        /// engine asks before a first step: no bandage goes on for a cast the crew keeps.
        /// </summary>
        internal static bool Keeps(Character p, Character medic, Identifier item)
        {
            if (!Settings.Report || Settings.Reserve <= 0 || medic == p || !TreatedNow(p) || Urgent(p) || ForMission(p)) { return false; }
            int aboard = CrewStock(p, medic, item);
            return Rationed(aboard, Settings.Reserve, MedicalKnowledge.IsReusable(item)) && !AllowedDose(p, medic, item, aboard);
        }

        /// <summary>
        /// Kept for the crew: the last <paramref name="reserve"/> of a supply; never a reusable device
        /// (<see cref="MedicalKnowledge.IsReusable"/>: Neurotrauma's bag valve mask or AED is ready again seconds later, the
        /// manual defibrillator only needs its battery; in play one was "kept for the crew" from a passenger in cardiac trouble).
        /// </summary>
        internal static bool Rationed(int aboard, int reserve, bool device) => !device && aboard <= reserve;

        /// <summary>
        /// A mission of the round depends on them (<see cref="Patients.MissionCritical"/>, &lt;Passengers mission&gt;): their
        /// treatment is never kept for the crew. Logged once per patient ("[CWP 乘客] X 是任務…要救的人").
        /// </summary>
        internal static bool ForMission(Character p)
        {
            if (!Settings.Mission || !Patients.MissionCritical(p)) { return false; }
            if (missionNoted.Add(p)) { Log.Line($"[CWP 乘客] {p.Name} 是任務「{Patients.MissionOf(p) ?? "?"}」要救的人：藥不留給船員", Color.LightGreen); }
            return true;
        }

        private static HashSet<Character> missionNoted => Mine.missionNoted;

        /// <summary>
        /// From the ward round (2.20.7): the caregiver stands at a passenger or dweller it treats and looks them over as it
        /// would at the first treatment (the report on the radio, rechecked at most every two minutes).
        /// </summary>
        internal static void ExamineOnRound(Character p, Character medic)
        {
            if (!Settings.Report || examining || medic == null || medic == p || !TreatedNow(p)) { return; }
            Examine(p, medic, Urgent(p));
        }

        private static void Examine(Character p, Character medic, bool urgent)
        {
            double now = GameClock.Now;
            charts.TryGetValue(p, out var chart);
            if (chart != null && now - chart.At < RecheckAfter) { return; }
            List<MedicalKnowledge.Finding> found;
            examining = true;
            try { found = MedicalKnowledge.Assess(p, medic); }
            finally { examining = false; }
            bool first = chart == null;
            if (first)
            {
                chart = charts[p] = new Chart();
                examined++;
            }
            chart.At = now;
            var fresh = first ? found : found.Where(f => !chart.Seen.Contains(f.Affliction.Identifier) && f.Affliction.Strength >= NewProblem).ToList();
            foreach (var f in found) { chart.Seen.Add(f.Affliction.Identifier); }
            if (first || fresh.Count > 0) { Report(p, medic, urgent, first, found, fresh); }

            // One question per bedside exam. A skipped case can return without repeating the whole report.
            if (!urgent && medic.CanInteractWith(p))
            {
                try { OfferDose(chart, p, medic, found); }
                catch (Exception e) { ModLog.Error("Passengers.OfferDose", e); }
            }
        }

        private static void Report(Character p, Character medic, bool urgent, bool first, List<MedicalKnowledge.Finding> found, List<MedicalKnowledge.Finding> fresh)
        {
            var o = Triage.Of(p);
            string when = o.Death < Triage.Settings.Horizon ? $"照現在的情況約 {Math.Max(o.Death, 1):0} 秒內有生命危險。" : "";
            string problems = fresh.Count == 0 ? "沒有要處理的傷病" : string.Join("、", fresh.Take(Listed).Select(Line)) + (fresh.Count > Listed ? $" 等 {fresh.Count} 項" : "");
            string plan = urgent ? "現在就搶救。"
                : Settings.Reserve > 0 ? $"不危急時只用船上有剩的藥（每樣留 {Settings.Reserve} 份給船員），危急才全力搶救。" : "";
            string who = Patients.KindName(Patients.KindOf(p));
            string text = first
                ? $"看過{who}{p.DisplayName}了（生命 {AIObjectiveRescueAll.GetVitalityFactor(p):0}%）：{problems}。{when}{plan}{MedicalKnowledge.HoldOption()}"
                : $"{who}{p.DisplayName}有新狀況：{problems}。{when}";
            string urgency = urgent ? Patients.UrgencyOf(p) : null;
            Log.Line($"[CWP 乘客] {medic.Name} 評估 {p.Name}（{(urgent ? $"危急：{urgency ?? "?"}" : "不危急")}，生命 {AIObjectiveRescueAll.GetVitalityFactor(p):0}%）：" +
                $"{(found.Count == 0 ? "沒有要處理的" : string.Join("、", found.Select(Line)))}", Color.LightGreen);
            Speech.Say(medic, Talk.Report, Topic.Passenger, text, $"cwppassengerchart{p.ID}", 60f, crew: true);
        }

        private static string Line(MedicalKnowledge.Finding f) =>
            $"{f.Name} {f.Affliction.Strength:0}（{f.Problem ?? $"用{ItemName(f.Item)}{(f.Then.IsEmpty ? "" : $"再用{ItemName(f.Then)}")}，船上 {f.Aboard}"}）";

        private static string ItemName(Identifier id) => ItemPrefab.Prefabs.TryGet(id, out var prefab) ? prefab.Name.Value : id.Value;

        private static string CareSummary() =>
            !Settings.Report ? "照顧方式：跟玩家一樣" : $"先評估再治療：評估 {examined} 位、留給船員 {keptFor.Count} 項（每樣留 {Settings.Reserve}，生命低於 {Settings.UrgentBelow:0}% 才全力）";
    }
}
