using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The blood and report steps of "medrules" (see DevTest.MedRules.cs), and "bloodtest": a medic testing a crewmate's
    /// blood with a cartridge in the analyser, so the donor card ends up in the ID card.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// P0-3: Neurotrauma's analyser shows nothing below half charge and the type at once from half charge; only a type
        /// above 0 is the blood's (a mission patient has the others at 0); a type rolled again after a revival makes what
        /// was known untrue. Needs an analyser somewhere (spawnitem bloodanalyzer). Leaves nothing behind: a cartridge in
        /// it is taken out first (it would leave a donor card of the made-up type in the ID card, which NT Medical Records
        /// shows), the blood loss each use costs is put back, and so is what this round knew about the patient.
        /// </summary>
        private static void BloodRules(Character p, Character u, Dictionary<Affliction, float> t)
        {
            var analyser = Item.ItemList.FirstOrDefault(i => !i.Removed && i.Prefab.Identifier == BloodTypes.Analyser);
            if (analyser == null)
            {
                Log("略過血型：沒有血液分析儀（spawnitem bloodanalyzer）", Color.Orange);
                return;
            }
            var health = p.CharacterHealth;
            var types = AfflictionPrefab.Prefabs.Where(x => BloodTypes.IsBloodType(x.Identifier.Value)).ToList();
            string card = BloodTypes.CardType(p);
            var had = health.GetAllAfflictions().Where(a => a.Strength > 0f && BloodTypes.IsBloodType(a.Identifier.Value)).Select(a => a.Identifier.Value).ToHashSet();
            string test = new[] { "b_negative", "ab_negative", "a_negative" }.FirstOrDefault(x => x != card && !had.Contains(x) && types.Any(y => y.Identifier == x));
            string other = new[] { "o_positive", "a_positive" }.FirstOrDefault(x => x != card && x != test && types.Any(y => y.Identifier == x));
            if (test == null || other == null) { return; }
            float charge = analyser.Condition;
            // What Neurotrauma would use up as a cartridge (NTItemsData, "bloodanalyzer"): a bloodcollector or a donor card.
            var slots = analyser.OwnInventory;
            var cartridges = slots?.AllItems.Where(i => i.Prefab.Identifier == AIObjectiveBloodTest.Cartridge || i.HasTag("donorCard".ToIdentifier()))
                .Select(i => (Item: i, At: slots.FindIndex(i))).ToList() ?? new List<(Item Item, int At)>();
            foreach (var (item, _) in cartridges) { slots.RemoveItem(item); }
            // Each use adds 1–3 blood loss (Neurotrauma): touched now, so it is put back with the rest.
            Afflict(p, "bloodloss", health.GetAllAfflictions().Where(a => a.Identifier == "bloodloss").Select(a => a.Strength).DefaultIfEmpty(0f).Max(), t);
            var round = BloodTypes.ForgetRound(p);
            try
            {
                // A mission patient (NTCS Mission Expansion): every type there, all at 0 but one.
                foreach (var prefab in types) { Afflict(p, prefab.Identifier.Value, prefab.Identifier == test ? prefab.MaxStrength : 0f, t); }
                Check("先決條件：還沒人知道這個血型", BloodTypes.Known(p) == null, $"知道 {BloodTypes.Known(p) ?? "無"}，卡 {card ?? "無"}");
                var torso = p.AnimController.GetLimb(LimbType.Torso);
                analyser.Condition = 30f;
                analyser.ApplyTreatment(u, p, torso);
                Check("分析儀充能 30：Neurotrauma 不顯示，CWP 也不記", BloodTypes.Known(p) == null, $"知道 {BloodTypes.Known(p) ?? "無"}");
                analyser.Condition = 100f;
                analyser.ApplyTreatment(u, p, torso);
                Check($"分析儀充能滿：馬上知道 {test}（其他血型是 0 不會誤認；卡匣先取出，不會留下假血型的捐血卡）",
                    BloodTypes.Known(p) == test, $"知道 {BloodTypes.Known(p) ?? "無"}");
                // Neurotrauma's revival: the type rolled again.
                Afflict(p, test, 0f, t);
                Afflict(p, other, AfflictionPrefab.Prefabs[other.ToIdentifier()].MaxStrength, t);
                Check("血和紀錄不符（復活後重抽）：當成沒驗過，只輸 O-", BloodTypes.Known(p) == null && BloodTypes.Fit("antibloodloss2".ToIdentifier(), p) >= 1f &&
                    BloodTypes.Fit($"bloodpack{test}".ToIdentifier(), p) <= 0f, $"知道 {BloodTypes.Known(p) ?? "無"}");
            }
            finally
            {
                analyser.Condition = charge;
                BloodTypes.RestoreRound(p, round);
                foreach (var (item, at) in cartridges)
                {
                    if (item.Removed || slots.TryPutItem(item, at, false, false, null)) { continue; }
                    item.Drop(null);
                    Log($"{item.Name} 放不回分析儀，留在地上", Color.Orange);
                }
            }
        }

        /// <summary>
        /// P2-1 and the reports: a mission patient's illness is "only the destination", a trial drug's state and a good gene
        /// aren't problems, a tainted gene is (though it costs no vitality); neither are a burn degree mark or antibiotics'
        /// drunk vulnerability (medical.xml &lt;Ignore&gt;); a contraindication isn't "given already"; and a blood pack's own
        /// "any blood loss" doesn't count (CWP's entries say from 40).
        /// </summary>
        private static void ReportRules(Character p, Character u, Dictionary<Affliction, float> t)
        {
            if (MedicalKnowledge.Chronic("ntme_heartfailure".ToIdentifier()) is string note && Afflict(p, "ntme_heartfailure", 40f, t) != null)
            {
                var trial = Afflict(p, "ntme_trial_regen", 40f, t);
                var heart = MedicalKnowledge.Assess(p, u).FirstOrDefault(f => f.Affliction.Identifier == "ntme_heartfailure");
                Check("乘客評估：任務主病說「只能送到目的地」", heart?.Problem == note, heart?.Problem ?? "沒列出");
                string left = MedicalKnowledge.Leftovers(p, u) ?? "";
                Check("治療完的「還剩」：主病說只能送到，不提試驗藥", left.Contains(note) && !Mentions(left, trial), left);
                Restore(t, p);
            }
            if (MedicalKnowledge.Chronic("glassjaw".ToIdentifier()) is string gene && Afflict(p, "glassjaw", 50f, t) != null)
            {
                var good = Afflict(p, "healdamage", 50f, t);
                string left = MedicalKnowledge.Leftovers(p, u) ?? "";
                Check("基因：污染的說要取下，有益的不提", left.Contains(gene) && !Mentions(left, good), left);
                var jaw = MedicalKnowledge.Assess(p, u).FirstOrDefault(f => f.Affliction.Identifier == "glassjaw");
                Check("乘客評估：污染的基因不扣生命，也說要取下", jaw?.Problem == gene, Said(jaw));
                Restore(t, p);
            }
            if (Afflict(p, "heartattack", 40f, t) != null && Afflict(p, "stroke", 30f, t) != null)
            {
                var heart = MedicalKnowledge.Assess(p, u, scanner: true).FirstOrDefault(f => f.Affliction.Identifier == "heartattack");
                Check("心臟病發加中風：鏈激酶不能用，不說「已處理，等藥效」", heart?.Problem != null && heart.Problem != "已處理，等藥效" &&
                    (heart.Problem.Contains("不能用") || heart.Problem.StartsWith("缺")), Said(heart));
                Restore(t, p);
            }
            // Live 12-02/03: "First-degree Burn 33（不知道怎麼治）" (Neurotrauma's mark of the burn's degree, no effect) and
            // "酒精敏感 27（不知道怎麼治）" (antibiotics' drunk vulnerability): medical.xml <Ignore>s them.
            if (Afflict(p, "drunkweakness", 30f, t) is Affliction drunk)
            {
                var degree = Afflict(p, "firstdegreeburn", 33f, t);
                string left = MedicalKnowledge.Leftovers(p, u) ?? "";
                Check("酒精敏感、燒傷程度標示：治療完的「還剩」不提", !Mentions(left, drunk) && !Mentions(left, degree), left);
                Restore(t, p);
            }
            if (Afflict(p, "bloodloss", 25f, t) == null) { return; }
            var blood = Bloodloss(p, u);
            Check("失血 25：乘客評估不列血袋、補液（血袋自己宣告的「任何失血」不算）", !NamesBlood(blood) && blood?.Problem != "現在用不上", Said(blood));
            Afflict(p, "bloodloss", 35f, t);
            Afflict(p, "afsaline", 20f, t);
            Afflict(p, "afringerssolution", 20f, t);
            blood = Bloodloss(p, u);
            Check("失血 35、兩種補液都在作用：不說缺血袋（說等藥效，或船上沒有的別種藥）", blood != null && !NamesBlood(blood) && blood.Problem != "現在用不上", Said(blood));
        }

        private static MedicalKnowledge.Finding Bloodloss(Character p, Character u) =>
            MedicalKnowledge.Assess(p, u, scanner: true).FirstOrDefault(f => f.Affliction.Identifier == "bloodloss");

        /// <summary>The finding names a blood pack, saline or Ringer's (to use, or as missing).</summary>
        private static bool NamesBlood(MedicalKnowledge.Finding f)
        {
            if (f == null) { return false; }
            bool Blood(ItemPrefab x) => BloodTypes.PackType(x.Identifier) != null || x.Identifier == "antibloodloss1" || x.Identifier == "ringerssolution";
            if (f.Problem == null) { return ItemPrefab.Prefabs.TryGet(f.Item, out var used) && Blood(used); }
            return ItemPrefab.Prefabs.Where(Blood).Any(x => x.Name.Value.Length > 0 && f.Problem.Contains(x.Name.Value));
        }

        private static string Said(MedicalKnowledge.Finding f) => f == null ? "沒列出" : f.Problem ?? $"用 {f.Item}（船上 {f.Aboard}）";

        /// <summary>The report names this affliction (by its shown name; one without a name can't be told).</summary>
        private static bool Mentions(string text, Affliction a) =>
            a != null && a.Prefab.Name.Value.Length > 0 && text.Contains($"{a.Prefab.Name.Value} {a.Strength:0}");

        /// <summary>
        /// "bloodtest [nocard]": the medic tests a crewmate nobody has tested whose ID card has room. A cartridge is put on
        /// the floor next to the medic (nocard: not, so with none aboard the empty analyser is used); it should go into the
        /// analyser first, so the donor card ends up in the ID card (NT Medical Records). An analyser is put down too when
        /// there's none aboard. Every 5 s for a minute: what the medic does, what is known, the card.
        /// </summary>
        private static void BloodTestScenario(string[] parts)
        {
            if (!NtBridge.Present) { Log("情境 bloodtest：要有 Neurotrauma", Color.Orange); return; }
            var medic = ManagedBots().FirstOrDefault(c => c.IsMedic);
            var target = ManagedBots().FirstOrDefault(c => c != medic && BloodTypes.Known(c) == null && AIObjectiveBloodTest.CardFits(c));
            if (medic?.AIController is not HumanAIController ai || target == null)
            {
                Log("情境 bloodtest：要一位醫師 bot，和一個還沒驗過血型、ID 卡有空位的 bot", Color.Orange);
                return;
            }
            bool put = !parts.Contains("nocard");
            var spawner = Entity.Spawner;
            if (!Item.ItemList.Any(i => !i.Removed && i.Prefab.Identifier == BloodTypes.Analyser) && Prefab("bloodanalyzer", out var analyserPrefab))
            {
                spawner.AddItemToSpawnQueue(analyserPrefab, medic.WorldPosition + new Vector2(40f, 0f));
            }
            int aboard = Item.ItemList.Count(i => !i.Removed && i.Prefab.Identifier == AIObjectiveBloodTest.Cartridge);
            if (put && Prefab("bloodcollector", out var cartridgePrefab)) { spawner.AddItemToSpawnQueue(cartridgePrefab, medic.WorldPosition + new Vector2(-40f, 0f)); }
            Log($"情境 bloodtest：{medic.Name} 驗 {target.Name}（{Storage.HullName(target.CurrentHull)}）｜船上卡匣 {aboard} 個{(put ? "，醫師旁邊再放 1 個" : "（nocard：不另外放）")}");
            AIObjectiveBloodTest objective = null;
            After(2, "bloodtest start", () =>
            {
                if (medic.Removed || target.Removed) { return; }
                objective = new AIObjectiveBloodTest(medic, ai.ObjectiveManager, target, 70f);
                ai.ObjectiveManager.AddObjective(objective);
            });
            for (int s = 5; s <= 60; s += 5)
            {
                int sec = s;
                After(sec, "bloodtest watch", () => Log($"情境 bloodtest +{sec}s：{medic.Name} 做 {Doing(medic)}｜卡匣{(objective?.Loaded == true ? "已裝" : "沒裝")}" +
                    $"｜知道 {BloodTypes.Display(BloodTypes.Known(target))}｜ID 卡的捐血卡 {BloodTypes.CardType(target) ?? "沒有"}{(objective?.Failure is string why ? $"｜失敗：{why}" : "")}"));
            }
            After(62, "bloodtest end", () =>
            {
                string known = BloodTypes.Known(target), onCard = BloodTypes.CardType(target);
                bool ok = known != null && (objective?.Loaded != true || onCard == known);
                Log($"情境 bloodtest 結束：{(ok ? "通過" : "失敗")}｜知道 {BloodTypes.Display(known)}｜卡匣{(objective?.Loaded == true ? "有裝" : "沒裝")}" +
                    $"｜ID 卡的捐血卡 {onCard ?? "沒有"}（有裝卡匣就要和血型一樣）{(objective?.Failure is string why ? $"｜失敗：{why}" : "")}", ok ? Color.LightGreen : Color.Red);
            });
        }
    }
}
