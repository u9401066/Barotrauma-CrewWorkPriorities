using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One patient in a line, for the diagnosis a medic says aloud and the crew's medical report (2.20.1): what is wrong
    /// worth naming, and for each the item this medic would use or why nothing aboard helps, as <see cref="Assess"/> finds
    /// it ("輻射病 101（缺消輻靈）、肺損傷 62（用 Thiamine）"). What only a scanner shows is named with a charged scanner
    /// on the medic, or when it is one of Neurotrauma's vital signs at its serious strength (as the left-over report does).
    /// Also how a missing item is had: the fabricator's recipe, a store.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        internal sealed class BriefInfo
        {
            /// <summary>"輻射病 101（缺消輻靈）、肺損傷 62（用 Thiamine）".</summary>
            public string Text;
            /// <summary>What isn't aboard that would treat something named here.</summary>
            public readonly List<Identifier> Missing = new List<Identifier>();
            /// <summary>Something named here has no item this medic can give now.</summary>
            public bool Lacking;
            /// <summary>Changes when the problems or the plans change (not with every point of strength).</summary>
            public string Key;
        }

        private const int BriefParts = 3;

        /// <summary>The line alone (null: nothing worth saying).</summary>
        internal static string Brief(Character patient, Character medic) => BriefOf(patient, medic)?.Text;

        /// <summary>What is wrong with the patient and what this medic would do about it (null: nothing worth saying).</summary>
        internal static BriefInfo BriefOf(Character patient, Character medic)
        {
            if (!Active || patient?.CharacterHealth == null || medic == null || patient.IsDead) { return null; }
            var signs = Triage.VitalsOf(patient);
            var findings = Assess(patient, medic, 5f, scanner: HealthScanner.Usable(medic) || signs.Serious);
            var info = new BriefInfo();
            var parts = new List<string>();
            var key = new List<string>();
            foreach (var f in findings)
            {
                var a = f.Affliction;
                bool sign = signs.Ids.Contains(a.Identifier.Value);
                // Worth a line: one of the vital signs, something a medic treats, or what medical.xml has a note for.
                if (!sign && !NeedsCare(a, patient.CharacterHealth) && Chronic(a) == null) { continue; }
                if (Of(a.Identifier) is Condition c && c.Hidden && !sign && !HealthScanner.Usable(medic)) { continue; }
                string plan = !f.Item.IsEmpty ? (f.Then.IsEmpty ? $"用{ShortName(f.Item)}" : $"先用{ShortName(f.Item)}，再用{ShortName(f.Then)}") : f.Problem;
                if (f.Item.IsEmpty) { info.Lacking = true; }
                foreach (var id in f.Missing) { if (!info.Missing.Contains(id)) { info.Missing.Add(id); } }
                key.Add($"{a.Identifier}:{(f.Item.IsEmpty ? f.Problem : f.Item.Value)}");
                if (parts.Count < BriefParts) { parts.Add($"{f.Name} {a.Strength:0}（{plan}）"); }
            }
            int faints = Triage.Faints(patient);
            if (faints >= 2)
            {
                parts.Add($"{Triage.FaintSpan / 60.0:0} 分鐘內昏迷 {faints} 次");
                key.Add("faints");
            }
            if (parts.Count == 0) { return null; }
            info.Text = string.Join("、", parts);
            info.Key = string.Join("|", key.OrderBy(k => k));
            return info;
        }

        /// <summary>"醫療加工台可做（輻射毒劑×1、療素×1），站點也有賣", "只能買", or "船上做不出來、也買不到，只能找"; with how many are aboard of each ingredient.</summary>
        internal static string Obtain(Identifier item)
        {
            if (!ItemPrefab.Prefabs.TryGet(item, out var prefab)) { return ""; }
            var recipe = prefab.FabricationRecipes.Values.FirstOrDefault();
            bool sold = prefab.CanBeBought;
            if (recipe == null) { return sold ? "做不出來，要到站點買" : "做不出來也買不到，只能找"; }
            var parts = recipe.RequiredItems.Select(r =>
            {
                var first = r.FirstMatchingPrefab;
                int have = first == null ? 0 : r.ItemPrefabs.Sum(p => CountAboard(p.Identifier));
                return $"{first?.Name.Value ?? "?"}×{r.Amount}（船上 {have}）";
            }).Take(4);
            string where = recipe.SuitableFabricatorIdentifiers.Any(f => f.Value.Contains("medical")) ? "醫療加工台" : "製造機";
            return $"{where}可做：{string.Join("、", parts)}{(sold ? "；站點也有賣" : "")}";
        }
    }
}
