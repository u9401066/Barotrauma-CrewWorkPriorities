// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §4 acceptance): the cwp_board check group's entry point, registered in
// DevTest.LiveCheck.cs at C0. Owner after C0: K4, which fills it with checks that can fail (never a restatement of the code):
// they compare medical.xml and CWP's surgery rules with Neurotrauma's own data and the items' own definitions as loaded.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.22.10.2 K4: the NT contract checks (Neurotrauma's data as the source, SPEC K4.2).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// The 2.22.10.1 skill values whose medical.xml attribute 2.22.10.2 deleted because the item's own hint said the same:
        /// still in force through the hint (a Neurotrauma update that drops or lowers one shows here).
        /// </summary>
        private static readonly (string Item, string Skill)[] HintedSkills =
        {
            ("gypsum", "medical:40"), ("wrench", "medical:60"), ("tourniquet", "medical:30"), ("needle", "medical:20"),
            ("antibloodloss1", "medical:10"), ("ringerssolution", "medical:20"), ("deusizine", "medical:72"), ("mannitol", "medical:60"),
            ("thiamine", "medical:10"), ("liquidoxygenite", "medical:50"), ("antibiotics", "medical:25"), ("traumashears", "medical:10"),
            ("divingknife", "medical:30"), ("ointment", "medical:10"), ("antibleeding3", "medical:55"), ("suture", "medical:30"),
            ("antidama1", "medical:50"), ("opium", "medical:40"), ("antinarc", "medical:39"), ("antipsychosis", "medical:37"),
        };

        /// <summary>
        /// NT 契約 (SPEC K4.2): the kit's tools come from Neurotrauma's buttons and its code runs each; the buttons require
        /// medical.xml's kit; every opening, closing and state-making operation item carries "surgerytool" or is locked through
        /// lockalso (the antiseptic sprayer), and so is every untagged tool an operation uses; every id medical.xml's operations name exists; strict rows
        /// keep a skill and the deleted skill attributes still hold through the hints (gelipack now medical 40); propofol is
        /// listed exactly while its switch is on and has Neurotrauma code; variants of coded items with an inherited
        /// declaration aren't used. Neurotrauma's own declarations that match nothing loaded (the AED's "tachycardia") are
        /// listed, and must each be handled (a medical.xml row, its code, or the derivation).
        /// </summary>
        private static void NtDataSmoke()
        {
            // R37 nt-presence: Dev/ is exempt; without Neurotrauma there is nothing of its to check
            if (!NtBridge.Present || MedicalKnowledge.SurgeryRules is not MedicalKnowledge.SurgeryRulesRow rules) { return; }
            var buttons = NtBridge.KitButtons();
            Check("手術包的工具讀自 Neurotrauma 的按鈕表，每一個 Neurotrauma 都有程式", buttons.Count > 0 && rules.KitTools.Count > 0 && rules.KitTools.All(i => NtBridge.HasKitTool(i.Value)),
                $"按鈕 {buttons.Count} 個｜工具：{string.Join("、", rules.KitTools)}｜沒有程式：{string.Join("、", rules.KitTools.Where(i => !NtBridge.HasKitTool(i.Value)))}");
            var otherKit = buttons.Where(b => b.Required.ToIdentifier() != rules.Kit).Select(b => $"{b.Item}→{b.Required}").ToList();
            Check($"Neurotrauma 的按鈕要的手術包就是 <SurgeryRules kit>（{rules.Kit}）", otherKit.Count == 0, string.Join("、", otherKit));
            Check("bot 不用的鋸子、器官刀不算手術包的工具", !rules.KitTools.Any(MedicalKnowledge.NeverOperate) && !rules.Lock.Any(MedicalKnowledge.NeverOperate),
                string.Join("、", rules.KitTools.Concat(rules.Lock).Where(MedicalKnowledge.NeverOperate)));
            var steps = MedicalKnowledge.Operations.SelectMany(o => o.Steps).ToList();
            var mustTag = rules.Open.Select(s => s.Item).Append(rules.Close).Concat(steps.Where(s => !s.State.IsEmpty).Select(s => s.Item)).Distinct().ToList();
            var untagged = mustTag.Where(i => !NtBridge.IsSurgeryTool(i)).ToList();
            var unlocked = untagged.Where(i => !rules.Lock.Contains(i)).ToList();
            Check("開刀、縫合、做出狀態的術式器械都帶 surgerytool 標籤（沒有標籤的要在 lockalso）", unlocked.Count == 0,
                $"沒有標籤也沒鎖：{string.Join("、", unlocked)}｜沒有標籤、lockalso 鎖著：{string.Join("、", untagged.Except(unlocked))}");
            var looseTools = steps.Select(s => s.Item).Distinct().Where(i => !NtBridge.IsSurgeryTool(i) && ItemPrefab.Prefabs.TryGet(i, out var p) && p.Tags.Contains("tool".ToIdentifier()) && !rules.Lock.Contains(i)).ToList();
            Check("術式用到、沒有 surgerytool 標籤的工具都在 lockalso（開刀中別人不能用）", looseTools.Count == 0, string.Join("、", looseTools));
            var missing = MedicalKnowledge.OperationIds().Concat(rules.Never.Select(n => n.Affliction.Value)).Concat(rules.Anesthetics.Select(a => a.Value))
                .Where(id => !AfflictionPrefab.Prefabs.ContainsKey(id.ToIdentifier()) && !ItemPrefab.Prefabs.ContainsKey(id.ToIdentifier())).Distinct().ToList();
            var noAffliction = MedicalKnowledge.TableWarnings.Where(w => w.Contains("沒有病症") || w.Contains("沒有物品")).ToList();
            Check("medical.xml 的病症、物品 ID 都存在（術式、<Never>、麻醉藥、每一列）", missing.Count == 0 && noAffliction.Count == 0,
                string.Join("；", missing.Concat(noAffliction).Take(6)));
            NtSkillChecks();
            NtTreatmentRanges();
            var propofol = "propofol".ToIdentifier();
            if (ItemPrefab.Prefabs.ContainsKey(propofol))
            {
                Check($"propofol：開關{(Fixes.CarePropofol.On ? "開著就在" : "關著就不在")}麻醉藥清單，Neurotrauma 有它的程式",
                    rules.Anesthetics.Contains(propofol) == Fixes.CarePropofol.On && Derivation.Coded(propofol), $"麻醉藥：{string.Join("、", rules.Anesthetics)}");
            }
            foreach (var id in new[] { "wrenchdementonite", "divingknifedementonite" })
            {
                if (!ItemPrefab.Prefabs.ContainsKey(id.ToIdentifier())) { continue; }
                Check($"{id}：繼承了父物品的治療宣告、Neurotrauma 不認得，不拿來治療（繼承、沒有根據）", MedicalKnowledge.Inherited.ContainsKey(id.ToIdentifier()),
                    MedicalKnowledge.Avoided(id.ToIdentifier(), null) ?? "沒有擋");
            }
            NtDeadDeclarations();
            if (NtBridge.KitAnswers.Count > 0) { Log($"回答了 Neurotrauma 手術包呼叫的模組手術包：{string.Join("、", NtBridge.KitAnswers)}", Color.LightBlue); }
        }

        /// <summary>The skill part: strict rows keep a skill, the deleted attributes still hold, gelipack's hint is in force.</summary>
        private static void NtSkillChecks()
        {
            var strictBare = MedicalKnowledge.Conditions.Values.SelectMany(c => c.Remedies)
                .Where(r => r.Source == MedicalKnowledge.Source.Table && r.Strict && r.Skill.Length == 0).Select(r => $"{r.Item}→{r.For}").Distinct().ToList();
            Check("medical.xml 的 strict 列都有技能門檻（寫的或物品的提示）", strictBare.Count == 0, string.Join("、", strictBare.Take(6)));
            var lost = new List<string>();
            foreach (var (item, skill) in HintedSkills)
            {
                var id = item.ToIdentifier();
                if (!ItemPrefab.Prefabs.ContainsKey(id)) { continue; }
                var rows = MedicalKnowledge.SkillHints.Where(h => h.Item == id && h.Row.Length == 0).ToList();
                if (rows.Count == 0 || rows.Any(h => h.Used != skill)) { lost.Add($"{item}（要 {skill}，現在 {(rows.Count == 0 ? "沒有列" : string.Join("/", rows.Select(h => h.Used).Distinct()))}）"); }
            }
            Check("刪掉的 medical.xml 技能值靠物品的 SkillRequirementHint 照舊（2.22.10.1 的值）", lost.Count == 0, string.Join("、", lost.Take(6)));
            var gelipack = "gelipack".ToIdentifier();
            if (MedicalKnowledge.SkillHints.Any(h => h.Item == gelipack))
            {
                var used = MedicalKnowledge.SkillHints.Where(h => h.Item == gelipack).Select(h => h.Used).Distinct().ToList();
                Check("gelipack 照它自己的提示要醫療 40（2.22.10.1 漏了）", used.All(u => u == "medical:40"), string.Join("/", used));
            }
        }

        /// <summary>
        /// Neurotrauma's own items (its code or its registries) whose declaration names an id no loaded affliction has: listed
        /// (its own data errors, the AED's "tachycardia"), and each must be handled: a medical.xml row, its code, or derived.
        /// </summary>
        private static void NtDeadDeclarations()
        {
            var live = new HashSet<Identifier>();
            foreach (var p in AfflictionPrefab.Prefabs)
            {
                live.Add(p.Identifier);
                live.Add(p.AfflictionType);
            }
            var listed = new List<string>();
            var loose = new List<string>();
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                var id = prefab.Identifier;
                if (!Derivation.Coded(id) && NtBridge.ItemMod(id.Value) == null) { continue; }
                if (ItemCatalog.Of(prefab) is not ItemFacts facts) { continue; }
                var dead = facts.Treats.Keys.Where(k => !live.Contains(k)).Select(k => k.Value).ToList();
                if (dead.Count == 0) { continue; }
                listed.Add($"{id}（{string.Join("、", dead)}）");
                bool row = MedicalKnowledge.Conditions.Values.Any(c => c.Remedies.Any(r => r.Item == id && r.Source is MedicalKnowledge.Source.Table or MedicalKnowledge.Source.Neurotrauma));
                bool handled = row || Derivation.Coded(id) || MedicalKnowledge.DeadDeclared.Any(d => d.Item == id) || !MedicalKnowledge.Allowed(id);
                if (!handled) { loose.Add(id.Value); }
            }
            if (listed.Count > 0) { Log($"Neurotrauma 自己的宣告對不上載入的病症：{string.Join("、", listed)}"); }
            Check("Neurotrauma 自己宣告對不上的物品都有處理（medical.xml 的列、它的程式、或依效果補上）", loose.Count == 0, string.Join("、", loose));
        }

        /// <summary>Replay the two kidney readings from the 2.27 round against the treatment rows actually loaded.</summary>
        private static void NtTreatmentRanges()
        {
            var item = "thiamine".ToIdentifier();
            if (ItemBans.Banned(item)) { return; }
            var kidney = "kidneydamage".ToIdentifier();
            var rows = MedicalKnowledge.RemediesFor(kidney)
                .Where(r => r.Item == item && r.Source == MedicalKnowledge.Source.Table).OrderBy(r => r.From).ToList();
            var first = rows.FirstOrDefault();
            var limit = first == null ? null : MedicalKnowledge.ExpiredLimit(rows, first, 100f);
            bool open = first != null && MedicalKnowledge.ExpiredLimit(rows, first, 74f) == null;
            bool marked = rows.Any(r => r.From <= 74f && r.UpTo >= 74f && r.Given == "afthiamine");
            rows.Reverse();
            Check("腎損傷 74 仍在硫胺適用範圍，100 時回報最後一段上限", open && marked &&
                limit?.UpTo == 98f && MedicalKnowledge.ExpiredLimit(rows, rows[0], 100f)?.UpTo == 98f,
                $"規則 {rows.Count} 列，74 適用 {open}，藥效標記 {marked}，100 的上限 {limit?.UpTo}");

            // Independently compare the live marker with the verdict on a dose for this same organ.
            var marker = "afthiamine".ToIdentifier();
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !Sides.IsCrew(c) || c.CharacterHealth == null || MedicalKnowledge.Strongest(c, marker) <= 0f) { continue; }
                var a = c.CharacterHealth.GetAllAfflictions().FirstOrDefault(x => x.Identifier == kidney && x.Strength >= 51.01f && x.Strength <= 98f);
                if (a == null) { continue; }
                var state = MedicalKnowledge.StandOfDose(item, a, c.CharacterHealth, null, null, out string why);
                Check("硫胺藥效還在時不重複處理腎損傷", state == MedicalKnowledge.DoseStand.Given, $"腎損傷 {a.Strength:0}，判斷 {state}（{why}）");
            }
        }
    }
}
