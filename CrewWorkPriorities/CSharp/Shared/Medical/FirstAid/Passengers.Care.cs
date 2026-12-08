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
    /// how many of that are aboard, what can't be done aboard, and the plan. Until it's urgent (dying, or vitality below
    /// <see cref="Settings.UrgentBelow"/>) one caretaker treats them (a medic; without one, the bot best at medicine)
    /// and the last <see cref="Settings.Reserve"/> of each supply stay for the crew (not a reusable device, nothing of it
    /// is used up: <see cref="Rationed"/>). When it's urgent, the medic and one
    /// helper act at once with whatever is aboard. care="full" turns this off (treated like a player).
    /// </summary>
    internal static partial class Passengers
    {
        private sealed class Chart
        {
            public double At;
            public readonly HashSet<Identifier> Seen = new HashSet<Identifier>();
        }

        /// <summary>Looked over again (for something new and serious) at most this often.</summary>
        private const double RecheckAfter = 120.0;
        private const float NewProblem = 20f;
        private const int Listed = 4;
        private static readonly Identifier MedicalSkill = "medical".ToIdentifier();

        private static readonly Dictionary<Character, Chart> charts = new Dictionary<Character, Chart>();
        /// <summary>Passenger and supply left for the crew (once each, for the summary).</summary>
        private static readonly HashSet<(Character, Identifier)> keptFor = new HashSet<(Character, Identifier)>();
        private static bool examining;
        private static int examined;

        private static void ResetCare()
        {
            charts.Clear();
            keptFor.Clear();
            examining = false;
            examined = 0;
        }

        /// <summary>A medic has looked this passenger over (the first look happens even with nothing to give).</summary>
        internal static bool Charted(Character p) => charts.ContainsKey(p);

        /// <summary>Dying within the forecast, or so weak it can't wait (not while paused in a stasis bag).</summary>
        internal static bool Urgent(Character p) =>
            p != null && !p.IsDead && !Triage.Held(p) && (Triage.Of(p).Death < Triage.Settings.Horizon || AIObjectiveRescueAll.GetVitalityFactor(p) < Settings.UrgentBelow);

        /// <summary>Who looks after passengers while it isn't urgent: a medic; without one awake, the managed bot best at medicine.</summary>
        private static bool IsCaretaker(Character bot)
        {
            if (bot.IsMedic) { return true; }
            var crew = Character.CharacterList.Where(c => c.IsBot && !c.IsDead && !c.IsIncapacitated && c.IsOnPlayerTeam && Config.IsManagedBot(c)).ToList();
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
            if (examining || !Settings.Report || suitability.Count == 0 || !IsCared(p) || medic == p) { return; }
            bool urgent = Urgent(p);
            if (medic.CanInteractWith(p)) { Examine(p, medic, urgent); }
            if (urgent || Settings.Reserve <= 0) { return; }
            foreach (var id in suitability.Keys.ToList())
            {
                if (suitability[id] <= 0f) { continue; }
                int aboard = MedicalKnowledge.CountAboard(id);
                if (!Rationed(aboard, Settings.Reserve, MedicalKnowledge.IsDevice(id))) { continue; }
                suitability.Remove(id);
                // None aboard isn't kept for anyone (only no "I need X" for something that isn't there).
                if (aboard > 0 && keptFor.Add((p, id)))
                {
                    DebugConsole.NewMessage($"[CWP 乘客] {p.Name} 還不危急：{ItemName(id)} 船上只剩 {aboard}，留給船員", Color.Yellow);
                }
            }
        }

        /// <summary>
        /// <see cref="Ration"/> would keep this supply from the passenger now (not urgent, the last few aboard). The step
        /// engine asks before a first step: no bandage goes on for a cast the crew keeps.
        /// </summary>
        internal static bool Keeps(Character p, Character medic, Identifier item) =>
            Settings.Report && Settings.Reserve > 0 && medic != p && IsCared(p) && !Urgent(p) &&
            Rationed(MedicalKnowledge.CountAboard(item), Settings.Reserve, MedicalKnowledge.IsDevice(item));

        /// <summary>
        /// Kept for the crew (pure, self-tested): the last <paramref name="reserve"/> of a supply; never a reusable
        /// device (Neurotrauma's bag valve mask or AED is ready again seconds later, nothing is used up).
        /// </summary>
        internal static bool Rationed(int aboard, int reserve, bool device) => !device && aboard <= reserve;

        private static void Examine(Character p, Character medic, bool urgent)
        {
            double now = Timing.TotalTime;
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
            if (!first && fresh.Count == 0) { return; }

            var o = Triage.Of(p);
            string when = o.Death < Triage.Settings.Horizon ? $"照現在的情況約 {Math.Max(o.Death, 1):0} 秒內有生命危險。" : "";
            string problems = fresh.Count == 0 ? "沒有要處理的傷病" : string.Join("、", fresh.Take(Listed).Select(Line)) + (fresh.Count > Listed ? $" 等 {fresh.Count} 項" : "");
            string plan = urgent ? "現在就搶救。"
                : Settings.Reserve > 0 ? $"不危急時只用船上有剩的藥（每樣留 {Settings.Reserve} 份給船員），危急才全力搶救。" : "";
            string who = IsPassenger(p) ? "乘客" : "居民";
            string text = first
                ? $"看過{who}{p.DisplayName}了（生命 {AIObjectiveRescueAll.GetVitalityFactor(p):0}%）：{problems}。{when}{plan}{MedicalKnowledge.HoldOption()}"
                : $"{who}{p.DisplayName}有新狀況：{problems}。{when}";
            DebugConsole.NewMessage($"[CWP 乘客] {medic.Name} 評估 {p.Name}（{(urgent ? "危急" : "不危急")}，生命 {AIObjectiveRescueAll.GetVitalityFactor(p):0}%）：" +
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
