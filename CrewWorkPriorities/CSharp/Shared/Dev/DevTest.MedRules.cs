using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The medical rules checked on a live bot ("medrules"), and medical.xml in the self-test. Each step of the scenario
    /// sets afflictions on a bot that isn't a medic, asks vanilla what to use as a managed rescuer would (the call
    /// vanilla's first aid makes), checks the answer and puts the afflictions back, all within one frame: nobody treats
    /// anyone meanwhile. Each check prints 通過/失敗 with what was offered. The blood and report steps are in
    /// DevTest.MedReports.cs.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The self-test's part: medical.xml reads without warnings, and the entries the rules depend on are there.</summary>
        private static void MedicalSelfTest()
        {
            var warnings = MedicalKnowledge.TableWarnings;
            Check("medical.xml 沒有警告（已啟用的套件）", warnings.Count == 0, string.Join("；", warnings.Take(4)));
            // Vanilla's GetAfflictionLimb gives the first limb of a limb health: the thigh for a leg (logs, scenarios).
            Check("部位名稱：大腿、腳算腿，前臂、手算手臂，腰算軀幹", MedicalKnowledge.MainLimb(LimbType.LeftThigh) == LimbType.LeftLeg &&
                MedicalKnowledge.MainLimb(LimbType.RightFoot) == LimbType.RightLeg && MedicalKnowledge.MainLimb(LimbType.LeftForearm) == LimbType.LeftArm &&
                MedicalKnowledge.MainLimb(LimbType.Waist) == LimbType.Torso && MedicalKnowledge.MainLimb(LimbType.Head) == LimbType.Head);
            int prerequisites = MedicalKnowledge.Conditions.Keys.Sum(id => MedicalKnowledge.Prerequisites(id).Count);
            // Reusable devices counted whatever their condition (DevTest.MedDeviceChecks.cs; its pure part without Neurotrauma too).
            MedDeviceChecks();
            if (Config.AnyEnabled("Vanilla"))
            {
                Check("抗生素的酒精敏感 drunkweakness：不回報（不扣生命、自己會退）", MedicalKnowledge.Ignored("drunkweakness".ToIdentifier()));
            }
            // The blood bank (DevTest.BloodBank.cs): without Neurotrauma it must do nothing at all.
            BloodBankSelfTest();
            if (!NtBridge.Present)
            {
                Check("沒有 Neurotrauma：沒有任何前置步驟（原版急救不變）", prerequisites == 0, $"{prerequisites} 個");
                Log("略過 Neurotrauma 的醫療項目（沒有安裝）", Color.Orange);
                return;
            }
            StepSelfTest();
            foreach (var (affliction, item, given) in new[]
            {
                ("neurotrauma", "mannitol", "afmannitol"), ("heartdamage", "thiamine", "afthiamine"),
                ("bloodloss", "antibloodloss1", "afsaline"), ("bloodloss", "ringerssolution", "afringerssolution"),
                ("fracturedextremity", "gypsum", "plastercast"), ("pneumothorax", "needle", "needlec"),
                ("fracturedribs", "antibleeding1", "bandaged"), ("dislocation", "antibleeding1", "bandaged"),
            })
            {
                bool there = MedicalKnowledge.RemediesFor(affliction.ToIdentifier()).Any(r => r.Item == item && Ids(r.Given).Contains(given));
                Check($"medical.xml：{item} 治 {affliction}，有 {given} 時算已用過、不再用", there);
            }
            var cast = MedicalKnowledge.RemediesFor("fracturedextremity".ToIdentifier()).FirstOrDefault(r => r.Item == "gypsum" && r.Source == MedicalKnowledge.Source.Table);
            Check("石膏 strict：技能不到的人不上（失敗也會用掉）", cast != null && cast.Strict && cast.Skill.Length > 0, cast?.Skill ?? "沒有石膏條目");
            Check("石膏前的繃帶、復位的扳手不列入醫療整備（整備清單的「止血」已經算繃帶）", !MedicalKnowledge.Kit().Any(k => k.Item == "antibleeding1" || k.Item == "wrench"));
            Check("燒傷程度標示（first/second/thirddegreeburn）：不回報，治療看 burn 本身",
                new[] { "firstdegreeburn", "seconddegreeburn", "thirddegreeburn" }.All(id => MedicalKnowledge.Ignored(id.ToIdentifier())));
            var drains = MedicalKnowledge.RemediesFor("pneumothorax".ToIdentifier()).Where(r => r.Item == "drainage").ToList();
            Check("引流（medical.xml 和 Neurotrauma 自己的表）都要先軀幹開刀撐開", drains.Count > 0 && drains.All(r => Ids(r.Requires).Contains("retractedskin")),
                string.Join("；", drains.Select(r => $"{r.Source} 要 {r.Requires}")));
            if (Config.AnyEnabled("NTCS Mission Expansion"))
            {
                Check("任務主病 ntme_heartfailure：說只能送到目的地", MedicalKnowledge.Chronic("ntme_heartfailure".ToIdentifier()) != null);
                Check("試驗藥狀態 ntme_trial_regen：不回報", MedicalKnowledge.Ignored("ntme_trial_regen".ToIdentifier()));
            }
            if (Config.AnyEnabled("NTCS Gene Adaptation,NT Gene Adaptation & NTCS"))
            {
                Check("有益的基因 healdamage：不回報", MedicalKnowledge.Ignored("healdamage".ToIdentifier()));
                Check("污染基因 glassjaw：說要取下基因", MedicalKnowledge.Chronic("glassjaw".ToIdentifier()) != null);
            }
            if (Config.AnyEnabled("NT Medical Records"))
            {
                Check("病歷平板 mr_tablet 不當治療用", MedicalKnowledge.Avoided("mr_tablet".ToIdentifier(), null) != null);
            }
        }

        private static IEnumerable<string> Ids(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        /// <summary>
        /// "medrules": with Neurotrauma, a cast only over a bandage (and the bandage only once) and only by someone with
        /// the skill, an item's own treatment not blocked by another affliction's entry, no second dose while a drug still
        /// works, the needle on a closed chest (once) and drainage only on an opened one, nothing for someone in a stasis
        /// bag (stable, not a first-aid target, still someone to protect), the blood analyser's charge and blood types, and
        /// what the reports say (mission illnesses, genes, a contraindication, blood loss), and the steps before a
        /// treatment (DevTest.MedSteps.cs). A step is only offered towards something aboard: what the checks need that
        /// isn't aboard is put on the user first, and they run a second later. Without Neurotrauma: vanilla's first aid
        /// unchanged.
        /// </summary>
        private static void MedRulesScenario(string[] parts)
        {
            var bots = ManagedBots().Where(c => !c.IsDead && c.CharacterHealth != null && !c.GodMode).ToList();
            var patient = bots.FirstOrDefault(c => !c.IsMedic);
            var user = bots.FirstOrDefault(c => c.IsMedic && c != patient) ?? bots.FirstOrDefault(c => c != patient);
            if (patient == null || user == null)
            {
                Log("medrules：要兩個 CWP 管理的 bot（其中一個不是醫師）", Color.Orange);
                return;
            }
            // What the steps lead to has to be where the user can get it (not in a crewmate's toolbelt): put on the user.
            // Opium: the painkiller a medic of 40–50 is sure of (morphine needs 50).
            var missing = NtBridge.Present ? new[] { "gypsum", "antibleeding1", "wrench", "antidama1", "opium", "needle" }
                .Where(id => ItemPrefab.Prefabs.ContainsKey(id.ToIdentifier()) && user.Inventory?.FindItem(i => i.Prefab.Identifier == id, recursive: true) == null).ToList()
                : new List<string>();
            if (missing.Count == 0) { RunMedRules(patient, user); return; }
            foreach (var id in missing) { Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs[id.ToIdentifier()], user.Inventory); }
            Log($"medrules：{user.Name} 身上沒有 {string.Join("、", missing)}（前置步驟只為拿得到的東西做），先放到身上，1 秒後開始");
            After(1, "medrules", () => RunMedRules(patient, user));
        }

        private static void RunMedRules(Character patient, Character user)
        {
            pass = fail = 0;
            if (patient.Removed || user.Removed) { return; }
            Log($"情境 medrules：病人 {patient.Name}，問的人 {user.Name}（{(user.IsMedic ? "醫師" : "不是醫師")}）");
            var touched = new Dictionary<Affliction, float>();
            void Step(Action<Character, Character, Dictionary<Affliction, float>> rules)
            {
                try { rules(patient, user, touched); }
                catch (Exception e) { Log($"medrules 例外：{e}", Color.Red); }
                finally { Restore(touched, patient); }
            }
            if (!NtBridge.Present) { Step(VanillaRules); }
            else
            {
                Step(CastRules);
                Step(StepRules);
                Step(DeclaredRules);
                Step(RepeatRules);
                Step(ChestRules);
                Step(HoldRules);
                Step(BloodRules);
                Step(ReportRules);
            }
            Log($"medrules：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
        }

        /// <summary>
        /// Sets the affliction to exactly this strength (on that limb when it is on one), creating it when needed; the
        /// first strength seen is kept in <paramref name="touched"/> to put back.
        /// </summary>
        private static Affliction Afflict(Character c, string id, float strength, Dictionary<Affliction, float> touched, LimbType limbType = LimbType.Torso)
        {
            if (!AfflictionPrefab.Prefabs.TryGet(id.ToIdentifier(), out var prefab))
            {
                Log($"略過：沒有病症 {id}", Color.Orange);
                return null;
            }
            var health = c.CharacterHealth;
            var limb = prefab.LimbSpecific ? c.AnimController.GetLimb(limbType) : null;
            if (prefab.LimbSpecific && limb == null) { return null; }
            Affliction Find() => health.GetAllAfflictions().FirstOrDefault(a => a.Prefab == prefab && (limb == null || health.GetAfflictionLimb(a)?.HealthIndex == limb.HealthIndex));
            var found = Find();
            if (found == null)
            {
                health.ApplyAffliction(limb, prefab.Instantiate(Math.Max(strength, 1f)));
                found = Find();
                if (found != null && !touched.ContainsKey(found)) { touched[found] = 0f; }
            }
            if (found == null) { return null; }
            if (!touched.ContainsKey(found)) { touched[found] = found.Strength; }
            found.Strength = strength;
            // Asked again within the same frame: what the medic would do is kept for half a second otherwise.
            MedicalKnowledge.Forget(c);
            return found;
        }

        private static void Restore(Dictionary<Affliction, float> touched, Character patient)
        {
            foreach (var pair in touched) { pair.Key.Strength = pair.Value; }
            touched.Clear();
            patient.CharacterHealth.CalculateVitality();
            Triage.Forget(patient);
            MedicalKnowledge.Forget(patient);
        }

        /// <summary>What vanilla's first aid would consider using on the patient there (no limb: what to fetch).</summary>
        private static Dictionary<Identifier, float> Ask(Character patient, Character user, Limb limb)
        {
            var offered = new Dictionary<Identifier, float>();
            patient.CharacterHealth.GetSuitableTreatments(offered, user, limb, ignoreHiddenAfflictions: false, checkTreatmentThreshold: true, checkTreatmentSuggestionThreshold: false);
            return offered;
        }

        private static bool Offers(Dictionary<Identifier, float> offered, string item) => offered.TryGetValue(item.ToIdentifier(), out float v) && v > 0f;

        private static string Offered(Dictionary<Identifier, float> offered) =>
            "提供：" + string.Join("、", offered.Where(p => p.Value > 0f).OrderByDescending(p => p.Value).Take(8).Select(p => $"{p.Key} {p.Value:0}"));

        private static void VanillaRules(Character p, Character u, Dictionary<Affliction, float> t)
        {
            Log("沒有 Neurotrauma：只檢查原版急救沒被改變", Color.Orange);
            var cut = Afflict(p, "bleeding", 30f, t, LimbType.LeftArm);
            if (cut == null) { return; }
            var offered = Ask(p, u, p.CharacterHealth.GetAfflictionLimb(cut));
            Check("原版：流血照樣給繃帶", Offers(offered, "antibleeding1"), Offered(offered));
            Check("原版：沒有停滯、照常判斷", !Triage.Held(p));
        }

        /// <summary>
        /// P0-1: Neurotrauma's cast goes over a bandage, by someone with the skill (failing wastes it); a buff on the limb
        /// is seen, per limb, in what is used and in what the look-over says.
        /// </summary>
        private static void CastRules(Character p, Character u, Dictionary<Affliction, float> t)
        {
            bool clean = !MedicalKnowledge.NeedsCare(p);
            var fracture = Afflict(p, "fracturedextremity", 60f, t, LimbType.LeftLeg);
            if (fracture == null) { return; }
            var cast = MedicalKnowledge.RemediesFor(fracture.Identifier).FirstOrDefault(r => r.Item == "gypsum" && r.Source == MedicalKnowledge.Source.Table);
            bool skilled = cast == null || MedicalKnowledge.Skilled(cast, u);
            string castNow = skilled ? "上石膏" : $"{u.Name} 技能不到 {cast.Skill}，不上石膏";
            var leg = p.CharacterHealth.GetAfflictionLimb(fracture);
            var offered = Ask(p, u, leg);
            // The bandage is a step towards the cast: only for someone who can then cast it.
            Check($"左腳骨折、沒包繃帶：{(skilled ? "先包繃帶" : "技能不到，也不先包")}，不上石膏", Offers(offered, "antibleeding1") == skilled && !Offers(offered, "gypsum"), Offered(offered));
            Afflict(p, "bandaged", 60f, t, LimbType.LeftLeg);
            offered = Ask(p, u, leg);
            Check($"左腳包了繃帶：{castNow}，不再包", Offers(offered, "gypsum") == skilled && !Offers(offered, "antibleeding1"), Offered(offered));
            if (cast != null && ManagedBots().FirstOrDefault(c => c != p && c != u && !MedicalKnowledge.Skilled(cast, c)) is Character weak)
            {
                var weakOffered = Ask(p, weak, leg);
                Check($"{weak.Name}（醫療 {weak.GetSkillLevel("medical".ToIdentifier()):0}，不到 {cast.Skill}）：不上石膏", !Offers(weakOffered, "gypsum"), Offered(weakOffered));
            }
            Afflict(p, "fracturedextremity", 60f, t, LimbType.RightArm);
            Afflict(p, "plastercast", 100f, t, LimbType.RightArm);
            offered = Ask(p, u, null);
            Check($"不指定部位（決定去拿什麼）：右手已上石膏，左腳還是要石膏（{castNow}）", Offers(offered, "gypsum") == skilled, Offered(offered));
            // The look-over goes by the limb too: the right arm's cast doesn't make the left leg "dealt with".
            var left = MedicalKnowledge.Assess(p, u, scanner: true).FirstOrDefault(f => f.Affliction == fracture);
            Check("評估：右手的石膏不算左腳已處理", left == null || left.Problem != "已處理，等藥效", left == null ? "沒列出" : left.Problem ?? $"用 {left.Item}");
            Afflict(p, "plastercast", 100f, t, LimbType.LeftLeg);
            offered = Ask(p, u, leg);
            Check("左腳也上了石膏：不再上、不再包", !Offers(offered, "gypsum") && !Offers(offered, "antibleeding1"), Offered(offered));
            if (clean) { Check("兩處都上了石膏：醫官不會為了骨折守著病人（NeedsCare）", !MedicalKnowledge.NeedsCare(p)); }
        }

        /// <summary>P0-1: an item's own treatment isn't blocked by another affliction's entry, nor picked for it.</summary>
        private static void DeclaredRules(Character p, Character u, Dictionary<Affliction, float> t)
        {
            var cut = Afflict(p, "lacerations", 30f, t, LimbType.LeftArm);
            var stroke = Afflict(p, "stroke", 30f, t);
            if (cut == null || stroke == null || !ItemPrefab.Prefabs.ContainsKey("suture".ToIdentifier())) { return; }
            var offered = Ask(p, u, p.CharacterHealth.GetAfflictionLimb(cut));
            Check("中風（要開顱才能縫）不擋左手一般傷口的縫合", Offers(offered, "suture"), Offered(offered));
            float here = MedicalKnowledge.OwnEffect(stroke.Prefab, "suture".ToIdentifier(), p.CharacterHealth, null);
            float anywhere = MedicalKnowledge.OwnEffect(stroke.Prefab, "suture".ToIdentifier(), null, null);
            Check("挑藥評分：沒開顱時縫合線對中風不算（不會為中風去縫軀幹）", here <= 0f && anywhere > 0f, $"看這個病人 {here:0}，不看病人 {anywhere:0}");
        }

        /// <summary>P0-4: no second dose while the drug's marker is there (mannitol, saline, Ringer's).</summary>
        private static void RepeatRules(Character p, Character u, Dictionary<Affliction, float> t)
        {
            bool clean = !MedicalKnowledge.NeedsCare(p);
            // 2.20.0: mannitol only by a caregiver with medical 60, blood pressure 70 or more and hypoxemia 30 or less.
            float hadSkill = u.Info?.Job?.GetSkillLevel(MedicalSkillId) ?? 0f;
            if (u.Info?.Job != null && hadSkill < 60f) { u.Info.SetSkillLevel(MedicalSkillId, 70f); }
            try
            {
            if (Afflict(p, "neurotrauma", 40f, t) != null && Afflict(p, "bloodpressure", 100f, t) != null)
            {
                Afflict(p, "hypoxemia", 0f, t);
                var offered = Ask(p, u, null);
                bool before = Offers(offered, "mannitol");
                bool careBefore = MedicalKnowledge.NeedsCare(p);
                Afflict(p, "afmannitol", 20f, t);
                offered = Ask(p, u, null);
                Check("甘露醇：藥效標記 afmannitol 還在時不再給", before && !Offers(offered, "mannitol"), $"之前{(before ? "有" : "沒有")}｜之後{Offered(offered)}");
                if (clean) { Check("甘露醇還在作用：醫官不會守著病人（NeedsCare）", careBefore && !MedicalKnowledge.NeedsCare(p), $"之前 {careBefore}，之後 {MedicalKnowledge.NeedsCare(p)}"); }
                Restore(t, p);
            }
            }
            finally { if (u.Info?.Job != null) { u.Info.SetSkillLevel(MedicalSkillId, hadSkill); } }
            if (Afflict(p, "bloodloss", 35f, t) == null) { return; }
            var fluids = Ask(p, u, null);
            Check("失血 35：食鹽水、林格氏液都可以，血袋還不用", Offers(fluids, "antibloodloss1") && Offers(fluids, "ringerssolution") && !Offers(fluids, "antibloodloss2"), Offered(fluids));
            Afflict(p, "afsaline", 20f, t);
            fluids = Ask(p, u, null);
            Check("食鹽水還在作用：不再給食鹽水，林格氏液照給", !Offers(fluids, "antibloodloss1") && Offers(fluids, "ringerssolution"), Offered(fluids));
            Afflict(p, "afringerssolution", 20f, t);
            fluids = Ask(p, u, null);
            Check("兩種補液都還在作用：都不給", !Offers(fluids, "antibloodloss1") && !Offers(fluids, "ringerssolution"), Offered(fluids));
        }

        /// <summary>
        /// The chest: on a closed one the needle (once: while it is in, needlec, the pneumothorax recedes), never drainage,
        /// which only works once the torso is opened and held back (retractedskin); then drainage, no needle.
        /// </summary>
        private static void ChestRules(Character p, Character u, Dictionary<Affliction, float> t)
        {
            var pneumothorax = Afflict(p, "pneumothorax", 40f, t);
            var torso = p.AnimController.GetLimb(LimbType.Torso);
            if (pneumothorax == null || torso == null || !ItemPrefab.Prefabs.ContainsKey("drainage".ToIdentifier())) { return; }
            var offered = Ask(p, u, torso);
            float drain = MedicalKnowledge.OwnEffect(pneumothorax.Prefab, "drainage".ToIdentifier(), p.CharacterHealth, torso);
            // 2.20.5: the needle is strict (a failed check damages the organs and is tried again): only by someone with medical 20.
            var needle = MedicalKnowledge.RemediesFor(pneumothorax.Identifier).FirstOrDefault(r => r.Item == "needle" && r.Source == MedicalKnowledge.Source.Table);
            bool steady = needle == null || MedicalKnowledge.Skilled(needle, u);
            Check($"氣胸 40、胸腔沒打開：{(steady ? "用針頭" : $"{u.Name} 技能不到 {needle.Skill}，不插針")}，不用引流（挑藥評分也不算引流）",
                Offers(offered, "needle") == steady && !Offers(offered, "drainage") && drain <= 0f, $"{Offered(offered)}｜引流評分 {drain:0}");
            var open = Afflict(p, "retractedskin", 100f, t);
            offered = Ask(p, u, torso);
            drain = MedicalKnowledge.OwnEffect(pneumothorax.Prefab, "drainage".ToIdentifier(), p.CharacterHealth, torso);
            // Opened, the drain is what helps (its own score), but first aid doesn't use it: since 2.19.1 an opened patient's
            // drain, suture and the like are the operation's (<SurgeryRules lock>; OperateChecks checks the lock itself).
            bool locked = MedicalKnowledge.SurgeryRules?.Lock.Contains("drainage".ToIdentifier()) == true;
            Check($"軀幹開刀撐開：引流管有作用、針頭不用{(locked ? "；引流留給開刀的人，急救不用（<SurgeryRules lock>）" : "，急救用引流")}",
                open != null && drain > 0f && !Offers(offered, "needle") && Offers(offered, "drainage") != locked, $"{Offered(offered)}｜引流評分 {drain:0}");
            Afflict(p, "retractedskin", 0f, t);
            Afflict(p, "needlec", 100f, t);
            offered = Ask(p, u, torso);
            Check("針頭插著（needlec）：不再插、也不引流", !Offers(offered, "needle") && !Offers(offered, "drainage"), Offered(offered));
            RenewTarget(p, u, t);
        }

        /// <summary>
        /// 2.22.10.1 review round 5 (medical-r5-1, play 12-21): a needle that may be renewed (needlec 25) holding a tamponade at
        /// 7, below vanilla's treatment threshold, at full vitality: vanilla says "no target" without calling it minor; with
        /// &lt;CareFixes wearoff&gt; on the first-aid check takes the renewal on (with it off: vanilla's no). Asked only where the
        /// gates after the rules let this user go (the needle at hand, the Treat lease), so the answer is the rule's own.
        /// </summary>
        private static void RenewTarget(Character p, Character u, Dictionary<Affliction, float> t)
        {
            Afflict(p, "pneumothorax", 0f, t);
            Afflict(p, "needlec", 25f, t);
            if (Afflict(p, "tamponade", 7f, t) == null || u.AIController is not HumanAIController ai) { return; }
            p.CharacterHealth.CalculateVitality();
            Triage.Forget(p);
            bool renew = Triage.WearingOff(p);
            if (!AIObjectiveRescueAll.IsValidTargetForAI(p, ai, false) || (renew && !(RescueGate.Allows(u, p) && FirstAidRules.MayGo(u, p))))
            {
                Log($"略過換針目標的檢查：{u.Name} 現在不能去處理 {p.Name}（急救閘門、工作板或 vanilla 的目標條件）", Color.Orange);
                return;
            }
            bool target = false, minor = false;
            FirstAidRules.RescueTargetPostfix(p, u, ref minor, false, ref target, __runOriginal: true);
            RescueGate.ClearWait(u, p);
            Check($"針快退了（心包填塞 7、needlec 25，生命值滿，vanilla 說不是急救目標）：{(renew ? "CWP 還是當急救目標，去換針" : "<CareFixes wearoff> 關著，照 vanilla")}",
                target == renew && !minor, $"要換針={renew} 目標={target} 輕傷={minor}");
            RenewLowStep(p, u, t);
        }

        /// <summary>
        /// 2.22.10.1 review round 6 (medical-r6-1): Neurotrauma swings a held tamponade around 5 (4.3/6.3); on the low step
        /// (4.3, needlec 25) the renewal is still offered (with &lt;CareFixes needlerenew&gt; on and the skill for it; off: the
        /// old row, never while the needle is in).
        /// </summary>
        private static void RenewLowStep(Character p, Character u, Dictionary<Affliction, float> t)
        {
            var torso = p.AnimController.GetLimb(LimbType.Torso);
            if (torso == null || Afflict(p, "tamponade", 4.3f, t) == null) { return; }
            var row = MedicalKnowledge.RemediesFor("tamponade".ToIdentifier()).FirstOrDefault(r => r.Item == "needle" && r.Source == MedicalKnowledge.Source.Table);
            bool expect = Fixes.CareNeedleRenew.On && row != null && MedicalKnowledge.Skilled(row, u);
            var offered = Ask(p, u, torso);
            Check($"針還在、心包填塞跳到低的一步（4.3、needlec 25）：{(expect ? "照樣給換針" : "不給（needlerenew 關著或技能不到）")}",
                Offers(offered, "needle") == expect, Offered(offered));
        }

        /// <summary>
        /// P0-4: someone in a stasis bag gets nothing, counts as stable and isn't a first-aid target (no CPR for the whole
        /// stasis), but down there is still someone to protect from an intruder; out of it, first aid again.
        /// </summary>
        private static void HoldRules(Character p, Character u, Dictionary<Affliction, float> t)
        {
            if (Afflict(p, "cardiacarrest", 50f, t) == null || Afflict(p, "stasis", 2f, t) == null) { return; }
            Triage.Forget(p);
            var offered = Ask(p, u, null);
            Check("停滯袋裡：什麼都不用", !offered.Any(x => x.Value > 0f), Offered(offered));
            Check("停滯袋裡：傷勢預測算穩定、不算危急", Triage.Held(p) && Triage.Of(p).Stable && !Triage.Critical(p) && !Patients.IsUrgentPatient(p),
                $"停滯={Triage.Held(p)} 穩定={Triage.Of(p).Stable} 危急={Triage.Critical(p)} 急救優先={Patients.IsUrgentPatient(p)}");
            bool target = true, minor = false;
            FirstAidRules.RescueTargetPostfix(p, u, ref minor, false, ref target, __runOriginal: true);
            Check("停滯袋裡：CWP 管理的 bot 不把他當急救目標（不會過去一直做 CPR）", !target);
            // Neurotrauma keeps them unconscious in stasis; paralysis stands in for it here (it counts at once).
            var paralysis = AfflictionPrefab.Prefabs.FirstOrDefault(x => x.AfflictionType == AfflictionPrefab.ParalysisType && !x.LimbSpecific);
            if (paralysis != null && Afflict(p, paralysis.Identifier.Value, paralysis.MaxStrength, t) != null)
            {
                p.CharacterHealth.CalculateVitality();
                Check("停滯袋裡倒下的人：入侵者在旁邊時還是要保護（救援戰），雖然不是急救對象", p.IsIncapacitated && RescueFight.Defenceless(p) && !Patients.IsUrgentPatient(p),
                    $"倒下={p.IsIncapacitated} 要保護={RescueFight.Defenceless(p)} 急救優先={Patients.IsUrgentPatient(p)}");
                Afflict(p, paralysis.Identifier.Value, 0f, t);
                p.CharacterHealth.CalculateVitality();
            }
            Afflict(p, "stasis", 0f, t);
            Triage.Forget(p);
            offered = Ask(p, u, null);
            Check("出了停滯袋：心跳停止又要急救（腎上腺素）", !Triage.Held(p) && Offers(offered, "adrenaline"), Offered(offered));
            target = true;
            FirstAidRules.RescueTargetPostfix(p, u, ref minor, false, ref target, __runOriginal: true);
            Check("出了停滯袋：又是急救目標", target);
        }
    }
}
