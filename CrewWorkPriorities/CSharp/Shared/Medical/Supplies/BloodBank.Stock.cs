using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The blood bank's stock and its targets (FINAL §2.5.1). N: our humans alive, players too. Total T = 2 × clamp(⌈N/3⌉,
    /// 1, 3) (how many can bleed badly at once), 2 more with an escort mission (a mission patient) or a mission that
    /// needs blood (&lt;BloodBank missions&gt;). Each crewmate whose type is known should have &lt;BloodBank perperson&gt;
    /// compatible packs aboard (O- counts); O- kept back: &lt;BloodBank oneg&gt; while someone is untested or passengers are
    /// aboard, else 1. Nobody is drawn from once the stock reaches M = T + ⌈N/2⌉ (bought or found blood doesn't count
    /// against it). Only clean packs count (not one tagged by a tainted donor). Also the kit items the bank needs
    /// (<see cref="KitNeeds"/>) and its line on the port checklist (<see cref="ChecklistLine"/>).
    /// </summary>
    internal static partial class BloodBank
    {
        /// <summary>Clean blood packs aboard by type.</summary>
        internal sealed class Stock
        {
            public readonly Dictionary<string, int> ByType = new Dictionary<string, int>();
            public int Total, Tainted;

            public int Of(string type) => type != null && ByType.TryGetValue(type, out int n) ? n : 0;

            /// <summary>Packs aboard that may go to someone of this type (null: not known, only O-).</summary>
            public int For(string type) => ByType.Where(p => BloodTypes.FitFor(BloodTypes.PackFor(p.Key), type) > 0f).Sum(p => p.Value);
        }

        /// <summary>What the bank aims for now.</summary>
        internal sealed class Plan
        {
            public int N, T, R, M, Untested, NoCard;
            public bool Passengers, Mission;
            /// <summary>Our crew (players too) whose type is known, with it.</summary>
            public readonly List<(Character Who, string Type)> Typed = new List<(Character, string)>();
        }

        /// <summary>The clean blood packs aboard our subs or on one of us, by type.</summary>
        internal static Stock Count()
        {
            var stock = new Stock();
            var packs = MedicalKnowledge.BloodPacks;
            if (packs.Count == 0) { return stock; }
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !packs.Contains(item.Prefab.Identifier) || item.ConditionPercentage < 1f || HomeScope.NotOurs(item)) { continue; }
                if (!WorldState.IsCrewSub(item.Submarine) && !(item.GetRootInventoryOwner() is Character owner && Patients.IsCrew(owner))) { continue; }
                if (IsTainted(item))
                {
                    stock.Tainted++;
                    continue;
                }
                string type = BloodTypes.PackType(item.Prefab.Identifier);
                if (type == null) { continue; }
                stock.ByType[type] = stock.Of(type) + 1;
                stock.Total++;
            }
            return stock;
        }

        /// <summary>Our humans alive (players too): who may need blood.</summary>
        private static List<Character> Crew() =>
            Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.IsHuman && Patients.IsCrew(c)).ToList();

        internal static Plan Targets()
        {
            var plan = new Plan();
            var crew = Crew();
            plan.N = crew.Count;
            foreach (var c in crew)
            {
                string type = BloodTypes.Known(c);
                if (type != null) { plan.Typed.Add((c, type)); } else { plan.Untested++; }
                if (BloodTypes.CardType(c) == null) { plan.NoCard++; }
            }
            plan.Passengers = Passengers.Aboard().Any();
            var missions = GameMain.GameSession?.Missions;
            plan.Mission = missions != null && missions.Any(m => m is EscortMission || Settings.Missions.Contains(m.Prefab.Identifier));
            int c3 = Math.Clamp((plan.N + 2) / 3, 1, 3);
            plan.T = 2 * c3 + (plan.Mission ? 2 : 0);
            plan.R = plan.Untested > 0 || plan.Passengers ? Settings.ONeg : Math.Min(1, Settings.ONeg);
            plan.M = plan.T + (plan.N + 1) / 2;
            return plan;
        }

        /// <summary>
        /// The kit items the bank needs aboard, replacing &lt;Medical kit&gt; for them: empty packs max(4, T) to draw with,
        /// a cartridge for each crewmate without a donor card plus 2 (testing the blood puts the card into the ID card),
        /// the O- reserve R. Without Neurotrauma none; with drawing off (&lt;BloodBank enabled="false"&gt; or &lt;Medical enabled="false"&gt;)
        /// only the cartridges (blood typing goes on).
        /// </summary>
        internal static IEnumerable<(Identifier Item, int Need, string For)> KitNeeds()
        {
            if (!MedicalKnowledge.HasBloodTypes) { yield break; }
            var plan = Targets();
            if (Draws)
            {
                yield return (EmptyPack, Math.Max(4, plan.T), "抽血（血庫）");
                yield return (BloodTypes.PackFor("o_negative"), plan.R, "失血（O- 保留給沒驗過的人）");
            }
            if (MedicalKnowledge.Settings.SafeBlood) { yield return (AIObjectiveBloodTest.Cartridge, plan.NoCard + 2, "驗血型（捐血卡）"); }
        }

        /// <summary>Who of the crew (type known) has fewer compatible packs aboard than wanted, with how many they have.</summary>
        private static List<(Character Who, string Type, int Have)> Short(Plan plan, Stock stock) =>
            plan.Typed.Select(p => (p.Who, p.Type, Have: stock.For(p.Type))).Where(p => p.Have < Settings.PerPerson).ToList();

        /// <summary>
        /// The port checklist's line: "醫療：血庫 6/4（O- 2/2 保留）｜每人可用：…｜空血袋 14｜卡匣 5｜補液：食鹽水 5、林格氏液 2";
        /// <paramref name="problems"/> only real gaps (too little in all, someone with too little that fits them, O- short).
        /// Null without Neurotrauma or with drawing off (&lt;BloodBank&gt; or &lt;Medical&gt; enabled="false").
        /// </summary>
        internal static string ChecklistLine(out List<string> problems)
        {
            problems = new List<string>();
            if (!MedicalKnowledge.HasBloodTypes || !Draws) { return null; }
            var stock = Count();
            var plan = Targets();
            var shortOf = Short(plan, stock);
            string Name(Identifier id) => ItemPrefab.Prefabs.TryGet(id, out var p) ? p.Name.Value : id.Value;
            var people = plan.Typed.Take(6).Select(p => $"{p.Who.Name}({BloodTypes.Display(p.Type)}) {stock.For(p.Type)}");
            var fluids = MedicalKnowledge.BloodLossItems().Where(id => !MedicalKnowledge.IsBloodPackItem(id)).Select(id => $"{Name(id)} {MedicalKnowledge.CountAboard(id)}");
            string line = $"醫療：血庫 {stock.Total}/{plan.T}（O- {stock.Of("o_negative")}/{plan.R} 保留{(stock.Tainted > 0 ? $"；帶標記 {stock.Tainted} 袋不算" : "")}）" +
                $"｜每人可用：{(plan.Typed.Count > 0 ? string.Join("、", people) : "沒人驗過血型")}" +
                $"｜{Name(EmptyPack)} {MedicalKnowledge.CountAboard(EmptyPack)}｜{Name(AIObjectiveBloodTest.Cartridge)} {MedicalKnowledge.CountAboard(AIObjectiveBloodTest.Cartridge)}" +
                $"｜補液：{string.Join("、", fluids)}";
            var gaps = new List<string>();
            if (stock.Total < plan.T) { gaps.Add($"{stock.Total}/{plan.T} 袋"); }
            if (stock.Of("o_negative") < plan.R) { gaps.Add($"O- {stock.Of("o_negative")}/{plan.R}"); }
            foreach (var (who, type, have) in shortOf.Take(3))
            {
                bool onlyUniversal = have > 0 && have == stock.Of("o_negative") && type != "o_negative";
                gaps.Add($"{who.Name}（{BloodTypes.Display(type)}）能用的只有 {have} 袋{(onlyUniversal ? "（只有 O-）" : "")}");
            }
            if (gaps.Count > 0) { problems.Add($"血庫：{string.Join("、", gaps)}"); }
            return line;
        }
    }
}
