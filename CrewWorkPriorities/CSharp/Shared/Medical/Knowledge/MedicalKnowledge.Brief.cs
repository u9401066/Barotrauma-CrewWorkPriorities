using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One patient in a line, for the diagnosis a medic says aloud and the crew's medical report (2.20.1): what is wrong
    /// worth naming, and for each the item this medic would use or why nothing aboard helps, as <see cref="Assess"/> finds
    /// it ("輻射病 101（缺消輻靈）、肺損傷 62（用 Thiamine）"). What only a scanner shows is named with a charged scanner
    /// on the medic, after an exam with one (the ward round, 2.20.5), or when it is one of Neurotrauma's vital signs at its
    /// serious strength (as the left-over report does).
    /// Also how a missing item is had: the medic's own plan to make it, else the fabricator's recipe, a store.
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
            /// <summary>The afflictions named or counted here (one per finding).</summary>
            public readonly List<Identifier> Conditions = new List<Identifier>();
            /// <summary>2.22.6 K2: <see cref="BriefSteps"/> ran to its end (a brief cut short is used once, never kept).</summary>
            public bool Done;
        }

        private const int BriefParts = 3;

        /// <summary>The line alone (null: nothing worth saying).</summary>
        internal static string Brief(Character patient, Character medic) => BriefOf(patient, medic)?.Text;

        /// <summary>What is wrong with the patient and what this medic would do about it (null: nothing worth saying).</summary>
        internal static BriefInfo BriefOf(Character patient, Character medic)
        {
            if (!Active || patient?.CharacterHealth == null || medic == null || patient.IsDead) { return null; }
            var signs = Triage.VitalsOf(patient);
            bool scanned = Scanned(patient, medic);
            var findings = Assess(patient, medic, BriefMinStrength, scanner: scanned || signs.Serious);
            var info = new BriefInfo();
            var parts = new List<string>();
            var key = new List<string>();
            foreach (var f in findings) { Describe(f, patient, signs, scanned, info, parts, key); }
            return Compose(patient, info, parts, key) ? info : null;
        }

        /// <summary>
        /// One finding into the brief (2.22.6 K2: <see cref="BriefOf"/>'s per-finding work, shared with <see cref="BriefSteps"/>):
        /// named when worth a line, its plan or problem, what is missing for it, and its part of the key.
        /// </summary>
        private static void Describe(Finding f, Character patient, Triage.Vitals signs, bool scanned, BriefInfo info, List<string> parts, List<string> key)
        {
            var a = f.Affliction;
            bool sign = signs.Ids.Contains(a.Identifier.Value);
            // Worth a line: one of the vital signs, something a medic treats, or what medical.xml has a note for. 2.26.0: or what is only
            // held for now (OpenCase: broken ribs under a bandage), which NeedsCare leaves out because nobody has to go there.
            if (!sign && !f.Watched && !NeedsCare(a, patient.CharacterHealth) && Chronic(a) == null && !OpenCase(a, patient.CharacterHealth)) { return; }
            if (Of(a.Identifier) is Condition c && c.Hidden && !sign && !scanned) { return; }
            // 2.21.1: a known source aboard keeps giving it (an Ignis Latex Canister): treating alone can't keep up.
            string feeding = Hazards.FeedingSource(patient, a.Identifier) is string source ? $"（{source}還在補，先移開）" : "";
            // 2.26.1: with its brackets: "用[0]" alone has one character of its own, which is only translated as a whole text, so English
            // players read "Lacerations 70 (用Morphine)".
            string plan = f.Item.IsEmpty ? $"（{f.Problem}{feeding}）" : f.Then.IsEmpty ? $"（用{ShortName(f.Item)}{feeding}）" : $"（先用{ShortName(f.Item)}，再用{ShortName(f.Then)}{feeding}）";
            // Being watched isn't lacking anything (the medic doesn't stand by for it, nothing is made for it).
            if (f.Item.IsEmpty && !f.Watched) { info.Lacking = true; }
            foreach (var id in f.Missing) { if (!info.Missing.Contains(id)) { info.Missing.Add(id); } }
            // A watch's text changes every second (its trend): its key doesn't, or the diagnosis was said again and again.
            key.Add($"{a.Identifier}:{(f.Watched ? "watch" : f.Item.IsEmpty ? f.Problem : f.Item.Value)}");
            info.Conditions.Add(a.Identifier);
            if (parts.Count < BriefParts) { parts.Add($"{f.Name} {a.Strength:0}{plan}"); }
        }

        /// <summary>
        /// The brief's end (2.22.6 K2: shared with <see cref="BriefSteps"/>): fainting again and again, then the text and the key;
        /// false when nothing is worth saying.
        /// </summary>
        private static bool Compose(Character patient, BriefInfo info, List<string> parts, List<string> key)
        {
            int faints = Triage.Faints(patient);
            if (faints >= 2)
            {
                parts.Add($"{Triage.FaintSpan / 60.0:0} 分鐘內昏迷 {faints} 次");
                key.Add("faints");
            }
            if (parts.Count == 0) { return false; }
            info.Text = string.Join("、", parts);
            info.Key = string.Join("|", key.OrderBy(k => k));
            return true;
        }

        /// <summary>
        /// What only a scanner shows on this patient is known to this medic: it carries a charged one, or a caregiver with
        /// one examined the patient in the last ten minutes (<see cref="Surgery.Examined"/>: in passing, or on its ward
        /// round), so the report still names it when the battery has run out since or someone else speaks.
        /// </summary>
        private static bool Scanned(Character patient, Character medic) => HealthScanner.Usable(medic) || Surgery.Examined(patient);

        /// <summary>How a missing item is had (<see cref="Obtain(Identifier, out bool)"/>).</summary>
        internal static string Obtain(Identifier item) => Obtain(item, out _);

        /// <summary>
        /// How a missing item is had. When the medic can make it from what is aboard (2.20.5: by deconstructing something
        /// expendable, or making an ingredient first), that plan, and <paramref name="planned"/>: "拿 Y 去拆出 Z，再合成".
        /// Only when nothing aboard helps the advice: "醫療加工台可做：輻射毒劑×1（船上 0）…；站點也有賣", "做不出來，要到站點買",
        /// or "做不出來也買不到，只能找".
        /// </summary>
        internal static string Obtain(Identifier item, out bool planned)
        {
            planned = false;
            if (!ItemPrefab.Prefabs.TryGet(item, out var prefab)) { return ""; }
            if (MedicalCrafting.PlanText(item) is string plan)
            {
                // 2.22.2 (snapshot): the plan is being worked out on the medic's beat; said as such, not as a plan.
                if (plan == MedicalCrafting.PlanPending) { return plan; }
                planned = true;
                return $"{plan}（醫官有空就做）";
            }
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
