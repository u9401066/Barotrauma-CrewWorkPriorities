using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The blood bank (Neurotrauma): its part of the self-test (packs and types, the kit's own needs, crafting never uses
    /// blood), and "donor": a donor just drawn isn't treated for the drawn blood (and is again once it goes wrong), who may
    /// give, who may draw, and when someone needs blood now, checked on a live bot within one frame like "medrules". The
    /// scenario where the medic really draws is in DevTest.BloodDraw.cs.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The self-test's part (no round needed).</summary>
        private static void BloodBankSelfTest()
        {
            if (!NtBridge.Present)
            {
                Check("沒有 Neurotrauma：血庫不動作（不列空血袋與卡匣、沒有血袋、沒人需要輸血）", !BloodBank.KitNeeds().Any() && MedicalKnowledge.BloodPacks.Count == 0 &&
                    !MedicalKnowledge.Kit().Any(k => k.Item == BloodBank.EmptyPack || k.Item == AIObjectiveBloodTest.Cartridge));
                return;
            }
            var types = BloodTypes.AllTypes();
            Check("血型 8 種，O- 在最前", types.Count == 8 && types[0] == "o_negative", string.Join(",", types));
            var wrong = types.Where(t => BloodTypes.PackType(BloodTypes.PackFor(t)) != t || !ItemPrefab.Prefabs.ContainsKey(BloodTypes.PackFor(t)) ||
                !MedicalKnowledge.BloodPacks.Contains(BloodTypes.PackFor(t))).ToList();
            Check("每種血型抽出來的血袋（O- 是 antibloodloss2，其他是 bloodpack＋血型）都存在、是 Neurotrauma 的血袋、對得回血型", wrong.Count == 0, string.Join(",", wrong));
            Check("血型的通用度：O- 給 8 種、O+ 給 4 種、AB+ 只給自己", BloodTypes.Universality("o_negative") == 8 && BloodTypes.Universality("o_positive") == 4 &&
                BloodTypes.Universality("ab_positive") == 1, $"O- {BloodTypes.Universality("o_negative")}、O+ {BloodTypes.Universality("o_positive")}、AB+ {BloodTypes.Universality("ab_positive")}");
            Check("空血袋（emptybloodpack）和卡匣（bloodcollector）是現有的物品", ItemPrefab.Prefabs.ContainsKey(BloodBank.EmptyPack) && ItemPrefab.Prefabs.ContainsKey(AIObjectiveBloodTest.Cartridge));
            Check($"抽血的人醫療要 30（寫死在程式裡）", BloodBank.DrawerSkill == 30f);
            var kit = MedicalKnowledge.Kit();
            int Need(string id) => kit.FirstOrDefault(k => k.Item == id)?.Need ?? -1;
            var plan = BloodBank.Targets();
            Check("整備清單每樣自己的數量：食鹽水 4、林格氏液 2（medical.xml 的 kit）", Need("antibloodloss1") == 4 && Need("ringerssolution") == 2,
                $"食鹽水 {Need("antibloodloss1")}、林格氏液 {Need("ringerssolution")}");
            if (BloodBank.Draws)
            {
                Check($"整備清單：空血袋 max(4, 總量 {plan.T})、O- 保留 {plan.R}", Need("emptybloodpack") == Math.Max(4, plan.T) && Need("antibloodloss2") == plan.R,
                    $"空血袋 {Need("emptybloodpack")}、O- {Need("antibloodloss2")}");
            }
            else { Check("不抽血（<BloodBank> 或 <Medical> enabled=\"false\"）：出港清單沒有血庫那一行", BloodBank.ChecklistLine(out _) == null); }
            if (MedicalKnowledge.Settings.SafeBlood)
            {
                Check($"整備清單：卡匣＝沒有捐血卡的船員 {plan.NoCard} 人 + 2", Need("bloodcollector") == plan.NoCard + 2, $"卡匣 {Need("bloodcollector")}");
            }
            var spare = MedicalCrafting.Spare(kit);
            var usable = MedicalKnowledge.BloodPacks.Where(id => !ItemPrefab.Prefabs.TryGet(id, out var p) || !spare.TryGetValue(p, out int n) || n != 0).ToList();
            Check("醫療製作絕不拿血袋當材料", usable.Count == 0, string.Join(",", usable));
            if (ItemPrefab.Prefabs.TryGet("antibloodloss1".ToIdentifier(), out var saline))
            {
                int aboard = MedicalKnowledge.CountAboard(saline.Identifier);
                Check($"醫療製作只用超過需求的食鹽水（船上 {aboard}，留 4）", spare.TryGetValue(saline, out int s) && s == Math.Max(0, aboard - 4), $"可以用 {s}");
            }
        }

        /// <summary>
        /// "donor": on a bot that isn't a medic (the patient) and a medic, within one frame: blood loss 30 is treated
        /// (saline) until the bot counts as a donor just drawn, then nothing is given for it, it isn't urgent and the
        /// look-over doesn't list it, nor the faster heartbeat after a draw (20; 45 is treated as without a draw);
        /// fibrillation, 40 blood loss or bleeding end that. When someone needs blood now (45, or 30 with fibrillation).
        /// Who may give (0.5 blood loss, sepsis 0.05, a stasis bag, a mission patient, vitality below 90 %, blood pressure
        /// 80, given lately: not; a max vitality of 80 % or 120 %: yes, the draw stays 30), who may draw (medical 29: not), a
        /// player never; a passenger a second later; then a real draw by Neurotrauma at 80 % max vitality (DonorDraw).
        /// Everything is put back.
        /// </summary>
        private static void DonorScenario(string[] parts)
        {
            if (!NtBridge.Present) { Log("情境 donor：要有 Neurotrauma", Color.Orange); return; }
            var bots = ManagedBots().Where(c => !c.IsDead && c.CharacterHealth != null && !c.GodMode).ToList();
            var p = bots.FirstOrDefault(c => !c.IsMedic);
            var u = bots.FirstOrDefault(c => c.IsMedic && c != p) ?? bots.FirstOrDefault(c => c != p);
            if (p == null || u == null) { Log("情境 donor：要兩個 CWP 管理的 bot（其中一個不是醫師）", Color.Orange); return; }
            pass = fail = 0;
            Log($"情境 donor：捐血者 {p.Name}，醫師 {u.Name}");
            // For the real draw at the end: an empty pack on the medic (it turns up within the second).
            var emptyBefore = Item.ItemList.Where(i => i.Prefab.Identifier == BloodBank.EmptyPack).Select(i => i.ID).ToHashSet();
            if (Prefab("emptybloodpack", out var empty) && u.Inventory != null) { Entity.Spawner.AddItemToSpawnQueue(empty, u.Inventory); }
            var touched = new Dictionary<Affliction, float>();
            var round = BloodTypes.ForgetRound(p);
            float hadSkill = u.Info?.Job?.GetSkillLevel(MedicalSkillId) ?? 0f;
            float hadMax = p.CharacterHealth.MaxVitality;
            try
            {
                if (BloodTypes.ActualType(p) is string actual) { BloodTypes.RestoreRound(p, (actual, false)); }
                DonorCare(p, u, touched);
                Restore(touched, p);
                BloodBank.SetDrawn(p, false);
                DonorRules(p, u, touched, hadMax);
            }
            catch (Exception e) { Log($"donor 例外：{e}", Color.Red); }
            finally
            {
                Restore(touched, p);
                p.CharacterHealth.MaxVitality = hadMax;
                BloodBank.SetDrawn(p, false);
                BloodTypes.RestoreRound(p, round);
                if (u.Info?.Job != null) { u.Info.SetSkillLevel(MedicalSkillId, hadSkill); }
            }
            PassengerDonor(u, () => DonorFire(p, u, () => DonorDraw(p, u, emptyBefore)));
        }

        /// <summary>
        /// A donor in the flames' reach (a small fire lit at their feet for half a second): the medic can't go to them now
        /// (<see cref="BloodBank.Approachable"/>), so no draw or test is started there. Vanilla's go-to gave up on the
        /// unsafe room within 3 s, the test then waited 5 minutes (2.18.0 review). Then <paramref name="then"/>.
        /// </summary>
        private static void DonorFire(Character p, Character u, Action then)
        {
            if (p.CurrentHull == null || !FireSafety.On || p.Removed || u.Removed)
            {
                Log("略過「捐血者在火裡」：火場安全沒開或人不在", Color.Orange);
                then();
                return;
            }
            bool before = BloodBank.Approachable(u, p);
            var fire = new FireSource(new Vector2(p.WorldPosition.X - 10f, p.CurrentHull.WorldRect.Y - p.CurrentHull.WorldRect.Height + 20f), p.CurrentHull);
            After(0.5, "donor fire", () =>
            {
                try
                {
                    bool exposed = FireSafety.Exposed(p);
                    Check($"捐血者在火焰範圍內：醫官不過去抽或驗（之前{(before ? "過得去" : "本來就過不去")}）", exposed && !BloodBank.Approachable(u, p), $"在火焰範圍內={exposed}");
                }
                finally
                {
                    if (!fire.Removed) { fire.Remove(); }
                    p.CharacterHealth?.ReduceAfflictionOnAllLimbs(AfflictionPrefab.BurnType, 1000f);
                    then();
                }
            });
        }

        /// <summary>P0-2: the drawn blood isn't treated, until it goes wrong; and when someone needs blood now.</summary>
        private static void DonorCare(Character p, Character u, Dictionary<Affliction, float> t)
        {
            bool clean = !MedicalKnowledge.NeedsCare(p);
            if (!clean) { Log($"注意：{p.Name} 本來就有要治療的傷，「不算要治療」的檢查不準", Color.Orange); }
            if (Afflict(p, "bloodloss", 30f, t) == null) { return; }
            var offered = Ask(p, u, null);
            Check("沒捐過血、失血 30：要治療（食鹽水）", MedicalKnowledge.NeedsCare(p) && Offers(offered, "antibloodloss1"), Offered(offered));
            BloodBank.SetDrawn(p, true);
            offered = Ask(p, u, null);
            bool given = offered.Any(x => x.Value > 0f && MedicalKnowledge.BloodLossItems().Contains(x.Key));
            Check("剛捐過血（失血 30）：不輸血、不給食鹽水或林格氏液", BloodBank.Exempt(p) && !given, Offered(offered));
            if (clean) { Check("剛捐過血：醫官不會為了抽掉的血守著他（NeedsCare）", !MedicalKnowledge.NeedsCare(p)); }
            Check("剛捐過血：傷勢預測不危急、不是急救優先、評估不列失血", !Triage.Urgent(p) && !Patients.IsUrgentPatient(p) && Bloodloss(p, u) == null,
                $"危急={Triage.Urgent(p)} 急救優先={Patients.IsUrgentPatient(p)} 評估={Said(Bloodloss(p, u))}");
            // Neurotrauma's faster heartbeat after a draw (about 20 at its peak): the draw's own, not treated (no AED on the donor).
            if (clean && Afflict(p, "increasedheartrate", 20f, t) != null)
            {
                bool Care(bool drawn)
                {
                    BloodBank.SetDrawn(p, drawn);
                    return MedicalKnowledge.NeedsCare(p);
                }
                bool without = Care(false);
                Check($"剛捐過血、心搏過速 20：不算要治療（沒捐過血時{(without ? "要" : "也不用")}治療）", !Care(true));
                Afflict(p, "increasedheartrate", 45f, t);
                bool more = Care(false);
                Check($"剛捐過血、心搏過速 45：和沒捐過血一樣（{(more ? "要" : "不用")}治療）", Care(true) == more);
                Afflict(p, "increasedheartrate", 0f, t);
                BloodBank.SetDrawn(p, true);
            }
            Afflict(p, "fibrillation", 20f, t);
            Triage.Forget(p);
            offered = Ask(p, u, null);
            Check("捐過血但心室顫動：照常治療，血袋可以用", !BloodBank.Exempt(p) && MedicalKnowledge.NeedsCare(p) && Offers(offered, "antibloodloss2"), Offered(offered));
            Afflict(p, "fibrillation", 0f, t);
            Afflict(p, "bloodloss", 40f, t);
            offered = Ask(p, u, null);
            Check("捐過血但失血 40（抽的人醫療不到 30）：照常治療（食鹽水）", !BloodBank.Exempt(p) && Offers(offered, "antibloodloss1"), Offered(offered));
            Afflict(p, "bloodloss", 30f, t);
            if (Afflict(p, "bleeding", 5f, t, LimbType.LeftArm) != null) { Check("捐過血但在流血：照常治療", !BloodBank.Exempt(p)); }
            Afflict(p, "bleeding", 0f, t, LimbType.LeftArm);
            Check("出血停了、失血 30：又是剛捐過血", BloodBank.Exempt(p));
            BloodBank.SetDrawn(p, false);
            Afflict(p, "bloodloss", 50f, t);
            Check("失血 50：現在就需要血袋", MedicalKnowledge.NeedsBlood(p));
            Afflict(p, "bloodloss", 35f, t);
            Check("失血 35：還不用血袋（先補液）", !MedicalKnowledge.NeedsBlood(p));
            Afflict(p, "fibrillation", 20f, t);
            Check("失血 35 又心室顫動：需要血袋", MedicalKnowledge.NeedsBlood(p));
            Afflict(p, "bloodloss", 10f, t);
            Check("失血 10 又心室顫動：不算要輸血（是別的原因）", !MedicalKnowledge.NeedsBlood(p));
        }

        /// <summary>Who may give and who may draw (FINAL §2.5.2–2.5.3).</summary>
        private static void DonorRules(Character p, Character u, Dictionary<Affliction, float> t, float maxVitality)
        {
            string baseline = BloodBank.WhyNotCrew(p);
            Log($"捐血者條件：{p.Name} {baseline ?? "可以捐"}（預估會被抽 {BloodBank.EstimatedDraw(p):0}）");
            if (baseline == null)
            {
                void Not(string what, string id, float strength, string expect)
                {
                    if (Afflict(p, id, strength, t) == null) { return; }
                    p.CharacterHealth.CalculateVitality();
                    string why = BloodBank.WhyNotCrew(p);
                    Check($"{what}：不能捐", why != null && (expect == null || why.Contains(expect)), why ?? "可以捐");
                    Restore(t, p);
                }
                Not("失血 0.5", "bloodloss", 0.5f, "失血");
                Not("敗血症 0.05（抽出的血會帶標記）", "sepsis", 0.05f, null);
                Not("酸中毒 0.1", "acidosis", 0.1f, null);
                Not("在停滯袋裡", "stasis", 2f, null);
                Not("內傷 40（生命不到 90%，和乘客一樣）", "internaldamage", 40f, "生命");
                Not("血壓 80（沒失血也一樣）", "bloodpressure", 80f, "血壓");
                if (AfflictionPrefab.Prefabs.ContainsKey("ntme_patient".ToIdentifier())) { Not("任務病人（ntme_patient）", "ntme_patient", 1f, null); }
                // Neurotrauma multiplies the draw by max vitality / 100 and vanilla divides it out again: 30 either way.
                foreach (float factor in new[] { 0.8f, 1.2f })
                {
                    p.CharacterHealth.MaxVitality = maxVitality * factor;
                    p.CharacterHealth.CalculateVitality();
                    float draw = BloodBank.EstimatedDraw(p);
                    string why = BloodBank.WhyNotCrew(p);
                    Check($"生命上限 ×{factor:0.0}（{p.CharacterHealth.MaxVitality:0}）：預估照樣抽 30（{draw:0.#}），可以捐", Math.Abs(draw - 30f) < 0.5f && why == null, why ?? "可以捐");
                }
                p.CharacterHealth.MaxVitality = maxVitality;
                p.CharacterHealth.CalculateVitality();
                BloodBank.SetDrawn(p, true);
                string lately = BloodBank.WhyNotCrew(p);
                Check("剛捐過：不能再捐", lately != null && lately.Contains("捐過"), lately ?? "可以捐");
                BloodBank.SetDrawn(p, false);
            }
            else { Log($"略過捐血者條件：{p.Name} 本來就不能捐（{baseline}）", Color.Orange); }
            if (u.IsMedic && u.Info?.Job != null)
            {
                float low = SetMedical(u, 29f, p);
                Check($"醫官醫療 {low:0}：{(low < 30f ? "不能抽（Neurotrauma 可能抽 40）" : "加成後還是夠")}", (BloodBank.WhyNotDrawer(u) is string no && no.Contains("醫療")) == (low < 30f),
                    BloodBank.WhyNotDrawer(u) ?? "可以抽");
                float ok = SetMedical(u, 30f, p);
                string why = BloodBank.WhyNotDrawer(u);
                Check($"醫官醫療 {ok:0}：技能夠了", why == null || !why.Contains("醫療"), why ?? "可以抽");
            }
            var player = Character.CharacterList.FirstOrDefault(c => Patients.IsPlayerPatient(c) && c.IsOnPlayerTeam);
            if (player != null) { Check("玩家：絕不自動抽", BloodBank.WhyNotCrew(player)?.Contains("玩家") == true, BloodBank.WhyNotCrew(player) ?? "可以捐"); }
            else { Log("略過玩家：伺服器上沒有玩家", Color.Orange); }
        }

        /// <summary>
        /// A healthy test passenger a second after it is made (it has no room before): may give, but not as a mission
        /// patient; then <paramref name="then"/>.
        /// </summary>
        private static void PassengerDonor(Character medic, Action then)
        {
            var info = new CharacterInfo(CharacterPrefab.HumanSpeciesName, name: "測試乘客");
            var q = Character.Create(info, medic.WorldPosition + new Vector2(60f, 0f), ToolBox.RandomSeed(8), hasAi: true);
            q.TeamID = CharacterTeamType.FriendlyNPC;
            q.IsEscorted = true;
            After(1, "donor passenger", () =>
            {
                var t = new Dictionary<Affliction, float>();
                try
                {
                    if (q.Removed || q.IsDead) { return; }
                    if (BloodTypes.ActualType(q) is string type) { BloodTypes.RestoreRound(q, (type, false)); }
                    string why = BloodBank.WhyNotPassenger(q);
                    Check("健康的乘客：緊急時可以捐（血型沒驗過時先驗）", why == null || (why == BloodBank.Untyped && BloodTypes.Known(q) == null), why ?? "可以捐");
                    if (AfflictionPrefab.Prefabs.ContainsKey("ntme_patient".ToIdentifier()) && Afflict(q, "ntme_patient", 1f, t) != null)
                    {
                        Check("任務病人：不能捐", BloodBank.WhyNotPassenger(q) != null, BloodBank.WhyNotPassenger(q) ?? "可以捐");
                        Restore(t, q);
                    }
                    if (Afflict(q, "internaldamage", 40f, t) != null)
                    {
                        q.CharacterHealth.CalculateVitality();
                        Check("受傷的乘客（生命不到 90%）：不能捐", BloodBank.WhyNotPassenger(q) != null, BloodBank.WhyNotPassenger(q) ?? "可以捐");
                    }
                }
                finally
                {
                    BloodTypes.ForgetRound(q);
                    if (!q.Removed) { Entity.Spawner.AddEntityToRemoveQueue(q); }
                    then();
                }
            });
        }

        /// <summary>
        /// A real draw by Neurotrauma (the empty pack spawned on the medic at the start), the donor's max vitality at 80 %
        /// (as with a campaign's crew vitality of 0.8): it leaves what the bank expects (30, not 24: Neurotrauma's scaling by
        /// max vitality is undone by vanilla's), the bank counts it as a draw, and the pack turns up a second later. The
        /// blood loss, max vitality and skill are put back, the pack is removed.
        /// </summary>
        private static void DonorDraw(Character p, Character u, HashSet<ushort> emptyBefore)
        {
            var t = new Dictionary<Affliction, float>();
            HashSet<ushort> packsBefore = null;
            float hadMax = p.CharacterHealth?.MaxVitality ?? 100f;
            float hadSkill = u.Info?.Job?.GetSkillLevel(MedicalSkillId) ?? 0f;
            try
            {
                var pack = Item.ItemList.FirstOrDefault(i => !i.Removed && i.Prefab.Identifier == BloodBank.EmptyPack && i.Condition > 0f && !emptyBefore.Contains(i.ID));
                if (p.Removed || p.IsDead || u.Removed || u.IsDead || pack == null || BloodBank.WhyNotBody(p) is string unfit && unfit != BloodBank.Untyped)
                {
                    Log($"略過實際抽血：{(pack == null ? "空血袋沒有出現" : $"{p.Name} {BloodBank.WhyNotBody(p) ?? "不在了"}")}", Color.Orange);
                    return;
                }
                Afflict(p, "bloodloss", 0f, t);
                if (u.Info?.Job != null) { SetMedical(u, 40f, p); }
                p.CharacterHealth.MaxVitality = hadMax * 0.8f;
                p.CharacterHealth.CalculateVitality();
                float expected = BloodBank.EstimatedDraw(p);
                float before = AfflictionLevel(p, "bloodloss");
                packsBefore = BloodBank.PacksNow();
                pack.ApplyTreatment(u, p, p.AnimController?.GetLimb(LimbType.Torso));
                float rise = AfflictionLevel(p, "bloodloss") - before;
                Check($"實際抽血（生命上限 ×0.8 = {p.CharacterHealth.MaxVitality:0}）：失血 +{rise:0.#}，等於預估的 {expected:0.#}（不是 24）", Math.Abs(rise - expected) < 1f);
                Check("這一抽有記下來（之後不為它輸血）", BloodBank.SinceDrawn(p) is double ago && ago < 1.0);
            }
            catch (Exception e) { Log($"donor 實際抽血例外：{e}", Color.Red); }
            finally
            {
                Restore(t, p);
                if (p.CharacterHealth != null) { p.CharacterHealth.MaxVitality = hadMax; p.CharacterHealth.CalculateVitality(); }
                BloodBank.SetDrawn(p, false);
                if (u.Info?.Job != null) { u.Info.SetSkillLevel(MedicalSkillId, hadSkill); }
                After(1, "donor draw pack", () =>
                {
                    var made = packsBefore == null ? new List<Item>()
                        : Item.ItemList.Where(i => !i.Removed && MedicalKnowledge.BloodPacks.Contains(i.Prefab.Identifier) && !packsBefore.Contains(i.ID)).ToList();
                    if (packsBefore != null) { Check($"抽出的血袋出現了（{string.Join("、", made.Select(i => i.Name))}）", made.Count > 0); }
                    foreach (var i in made) { Entity.Spawner.AddEntityToRemoveQueue(i); }
                    Log($"donor：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
                });
            }
        }
    }
}
