using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Phase 2 of surgery in the self-test (Neurotrauma): medical.xml's operation rows, what bots never use, limb
    /// normalisation, the planner on made-up afflictions (one opening per limb, life threats first, the real Torso and
    /// Head, a skill or an item missing), the gates (numb, safe, the overdose budget), and the step machine move by move
    /// (open, wait, procedure, close; danger before and after the first cut; abort closes every opened limb and stops),
    /// then on a live bot the lock on an opened patient and Neurotrauma's surgery skill and kit. One frame.
    /// </summary>
    internal static partial class DevTest
    {
        private static void OperateSelfTest()
        {
            SurgeryStandbyChecks();
            var rules = MedicalKnowledge.SurgeryRules;
            if (!NtBridge.Present || rules == null)
            {
                Check("沒有 Neurotrauma：bot 不開刀（沒有 <SurgeryRules>、沒有術式）", rules == null && MedicalKnowledge.Operations.Count == 0,
                    $"規則 {(rules == null ? "沒有" : "有")}、術式 {MedicalKnowledge.Operations.Count}");
                return;
            }
            Log($"<Surgery operate> 現在是 {(Surgery.Settings.Operate ? "開" : "關")}（預設開：run 133 實測過）");
            Check("<SurgeryRules>：切開 → 止血 → 撐開（撐開要 safe）、縫線縫合、手術包",
                rules.Open.Select(s => $"{s.Item}/{s.State}").SequenceEqual(new[] { "advscalpel/surgeryincision", "advhemostat/clampedbleeding", "advretractors/retractedskin" }) &&
                rules.Open[2].Safe && !rules.Open[0].Safe && rules.Close == "suture" && rules.Kit == "surgerykit" && rules.CloseSkill == 30f,
                string.Join(" → ", rules.Open.Select(s => $"{s.Item}{(s.Safe ? "(safe)" : "")}")));
            var ops = MedicalKnowledge.Operations;
            var missing = MedicalKnowledge.OperationIds().Where(id => !ItemPrefab.Prefabs.ContainsKey(id.ToIdentifier()) && !AfflictionPrefab.Prefabs.ContainsKey(id.ToIdentifier())).ToList();
            Check($"<Operation> 共 {ops.Count} 個，用到的物品和病症都存在", ops.Count >= 8 && missing.Count == 0, string.Join(",", missing));
            Check("鋸、器官刀、移植、多功能手術刀：bot 一律不用", new[] { "surgerysaw", "organscalpel_heart", "organscalpel_brain", "hearttransplant", "multiscalpel" }.All(i => MedicalKnowledge.NeverOperate(i.ToIdentifier())) &&
                !MedicalKnowledge.NeverOperate("advscalpel".ToIdentifier()) && !ops.SelectMany(o => o.Steps).Any(s => MedicalKnowledge.NeverOperate(s.Item)) && !rules.KitTools.Any(MedicalKnowledge.NeverOperate));
            Check("止痛藥一劑的中毒上限：鴉片 25、嗎啡 30、芬太尼 40，總上限 30",
                rules.Painkillers.GetValueOrDefault("opium".ToIdentifier()) == 25f && rules.Painkillers.GetValueOrDefault("antidama1".ToIdentifier()) == 30f && rules.OverdoseLimit == 30f,
                string.Join(",", rules.Painkillers.Select(p => $"{p.Key}:{p.Value}")));
            var makers = MedicalKnowledge.ProducersOf("analgesia".ToIdentifier());
            Check("開刀前的止痛藥：鴉片、嗎啡是 analgesia 的產生者，技能要求讀得到（40、50）",
                makers.Any(r => r.Item == "opium" && r.Skill.Contains("40")) && makers.Any(r => r.Item == "antidama1" && r.Skill.Contains("50")), string.Join(",", makers.Select(r => $"{r.Item}({r.Skill})")));
            Check("開刀中鎖住：縫線、引流管、骨釘、鑷子、石膏、針頭", new[] { "suture", "drainage", "osteosynthesisimplants", "tweezers", "gypsum", "needle" }.All(i => rules.Lock.Contains(i.ToIdentifier())));
            Check("部位：腰→軀幹、下巴→頭、左手掌→左手、右腳掌→右腳、大腿→腳",
                Surgery.Normalise(LimbType.Waist) == LimbType.Torso && Surgery.Normalise(LimbType.Jaw) == LimbType.Head && Surgery.Normalise(LimbType.LeftHand) == LimbType.LeftArm &&
                Surgery.Normalise(LimbType.RightFoot) == LimbType.RightLeg && Surgery.Normalise(LimbType.LeftThigh) == LimbType.LeftLeg && Surgery.Normalise(LimbType.None) == LimbType.None);
            Check("止痛：analgesia 0.9 不行、1 可以、昏迷 0.1 可以", !Surgery.NumbOk(0.9f, 0f) && Surgery.NumbOk(1f, 0f) && Surgery.NumbOk(0f, 0.1f));
            Check("安全：safesurgery 29 不行、30 可以、昏迷 0.1 可以（麻醉不算）", !Surgery.SafeOk(29f, 0f) && Surgery.SafeOk(30f, 0f) && Surgery.SafeOk(0f, 0.1f) && !Surgery.SafeOk(0f, 0.09f));
            Check("止痛藥劑量：中毒 0 + 鴉片 25 ≤ 30 可以，中毒 10 + 25 不行", Surgery.DoseOk(0f, 25f, 30f) && !Surgery.DoseOk(10f, 25f, 30f) && !Surgery.DoseOk(0f, 40f, 30f));
            PlannerChecks(rules, ops);
            StepMachineChecks(rules, ops);
            CavityChecks(rules, ops);
            OperateLiveChecks(rules);
        }

        /// <summary>
        /// The abdominal wash (2.20.0): planned only above 20 (antibiotics below), the sprayer with saline in it, waiting
        /// for the infection (not the wash) before the suture, the knowledge row and the lock, who walks to the bed for it.
        /// </summary>
        private static void CavityChecks(MedicalKnowledge.SurgeryRulesRow rules, IReadOnlyList<MedicalKnowledge.OperationRow> ops)
        {
            var row = ops.FirstOrDefault(o => o.Id == "cavity");
            Check("<Operation cavity>：腹腔感染超過 20、軀幹、裝食鹽水的噴霧器、狀態 caviclean、清醒的人也去病床",
                row != null && row.From > 20f && row.From < 21f && row.Limb == "torso" && row.Awake && !row.Urgent && row.Steps.Count == 1 && row.Steps[0].Item == "antisepticspray" &&
                row.Steps[0].Loaded == "antibloodloss1" && row.Steps[0].State == "caviclean" && row.Steps[0].Cures.Contains("infectedcavity".ToIdentifier()),
                row == null ? "沒有這個術式" : $"from {row.From} {row.Limb} awake={row.Awake} steps={row.Steps.Count}");
            if (row == null) { return; }
            Surgery.OpPlan Plan(float strength) => Surgery.PlanFor(new[] { F("infectedcavity", strength) }, ops, _ => false, null);
            var plan = Plan(40f);
            Check("計畫：腹腔感染 40 → 軀幹、腹腔清洗；15、20 → 不開（抗生素）", plan.Limbs.Count == 1 && plan.Limbs[0].Limb == LimbType.Torso && plan.Limbs[0].Ops[0].Id == "cavity" &&
                Plan(15f).Empty && Plan(20f).Empty && !Plan(21f).Empty, PlanText(plan));
            var items = Surgery.ItemsFor(plan, rules);
            Check("腹腔清洗要拿的：噴霧器、食鹽水、縫線各一", items.GetValueOrDefault("antisepticspray".ToIdentifier()) == 1 && items.GetValueOrDefault("antibloodloss1".ToIdentifier()) == 1 &&
                items.GetValueOrDefault("suture".ToIdentifier()) == 1, string.Join(",", items.Select(p => $"{p.Key}×{p.Value}")));
            var noSaline = Surgery.Restrict(plan, rules, 60f, i => i != "antibloodloss1", 30f, 45f);
            Check("沒有食鹽水 → 不做、寫出缺什麼；醫療 30 就能做（沒有技能檢定）", noSaline.Empty && noSaline.Skipped.Any(x => x.Contains("缺")) && !Surgery.Restrict(plan, rules, 30f, _ => true, 30f, 45f).Empty, PlanText(noSaline));
            var pr = new Surgery.OpProgress();
            pr.Opened.Add(LimbType.Torso);
            var v = new Surgery.OpView { Numb = true, NumbToStart = true, Safe = true };
            foreach (var s in new[] { "surgeryincision", "clampedbleeding", "retractedskin" }) { v.Set(s.ToIdentifier(), LimbType.Torso, 100f); }
            var (infection, wash) = (("infectedcavity".ToIdentifier(), LimbType.None), ("caviclean".ToIdentifier(), LimbType.Torso));
            v.Levels[infection] = 40f;
            var spray = Surgery.Next(plan, rules, pr, v);
            pr.Uses[spray.Key] = 1;
            v.Levels[wash] = 40f;
            var wait = Surgery.Next(plan, rules, pr, v);
            v.Levels[wash] = 100f;
            var full = Surgery.Next(plan, rules, pr, v);
            (v.Levels[wash], v.Levels[infection]) = (0f, 0f);
            var close = Surgery.Next(plan, rules, pr, v);
            Check("步驟：撐開後噴 → 清洗 40 等 → 清洗 100、感染還在照等（先縫會把清洗清掉）→ 感染清掉才縫合",
                spray.Move == Surgery.Move.Use && spray.Step?.Item == "antisepticspray" && wait.Move == Surgery.Move.Wait && full.Move == Surgery.Move.Wait && close.Move == Surgery.Move.Close,
                $"{spray} → {wait} → {full} → {close}");
            v.Levels[infection] = 40f;
            var again = Surgery.Next(plan, rules, pr, v);
            Check("步驟：清洗沒了、感染還在、已經噴過（上限 1 次）→ 縫合，不一直用食鹽水；噴了以後 caviclean 出現才算有作用",
                again.Move == Surgery.Move.Close && Surgery.Worked(spray, 0f, 31f, rules) && !Surgery.Worked(spray, 0f, 0f, rules), again.ToString());
            var remedy = MedicalKnowledge.RemediesFor("infectedcavity".ToIdentifier()).FirstOrDefault(r => r.Item == "antisepticspray");
            Check("medical.xml：腹腔感染超過 20 → 要先撐開的噴霧器條目（「還剩」說要開刀）；開刀中鎖住噴霧器",
                remedy != null && remedy.From > 20f && remedy.Requires.Contains("retractedskin") && rules.Lock.Contains("antisepticspray".ToIdentifier()),
                remedy == null ? "沒有條目" : $"from {remedy.From} requires {remedy.Requires}");
            if (AfflictionPrefab.Prefabs.TryGet("infectedcavity".ToIdentifier(), out var prefab))
            {
                Check("清醒的人：腹腔感染 40 自己去病床等開刀、15 不去（抗生素）", MedicalKnowledge.AwakeOperation(prefab.Instantiate(40f)) && !MedicalKnowledge.AwakeOperation(prefab.Instantiate(15f)));
            }
            var high = Triage.Classify(Strengths(("infectedcavity", 40f)), Strengths(("infectedcavity", 40f)));
            var low = Triage.Classify(Strengths(("infectedcavity", 10f)), Strengths(("infectedcavity", 10f)));
            Check("生命徵象：腹腔感染 40 說「藥沒用了，要開刀」、10 不說", high.Text.Contains("要開刀") && !low.Text.Contains("要開刀") && high.OffDuty, $"{high.Text}｜{low.Text}");
        }

        private static Surgery.Finding F(string id, float strength, LimbType limb = LimbType.None) => new Surgery.Finding(id.ToIdentifier(), strength, limb);

        private static string PlanText(Surgery.OpPlan p) =>
            p.Empty ? $"（空）{string.Join("；", p.Skipped)}" : string.Join(" | ", p.Limbs.Select(l => $"{l.Limb}:{string.Join("+", l.Ops.Select(o => o.Id))}")) + (p.Skipped.Count > 0 ? $"；不做 {string.Join("；", p.Skipped)}" : "");

        private static void PlannerChecks(MedicalKnowledge.SurgeryRulesRow rules, IReadOnlyList<MedicalKnowledge.OperationRow> ops)
        {
            Surgery.OpPlan Plan(Func<string, bool> setting, ICollection<string> allowed, params Surgery.Finding[] f) => Surgery.PlanFor(f, ops, setting ?? (_ => false), allowed);
            var ribs = Plan(null, null, F("fracturedribs", 60f));
            Check("計畫：肋骨骨折 60 → 軀幹，鑽骨 → 骨內固定", ribs.Limbs.Count == 1 && ribs.Limbs[0].Limb == LimbType.Torso && ribs.Limbs[0].Ops[0].Id == "ribs" &&
                ribs.Limbs[0].Ops[0].Steps.Select(s => s.Item.Value).SequenceEqual(new[] { "surgicaldrill", "osteosynthesisimplants" }), PlanText(ribs));
            var neck = Plan(null, null, F("fracturedneck", 30f));
            Check("計畫：頸椎骨折 → 真正的頭部（不是下巴）", neck.Limbs.Count == 1 && neck.Limbs[0].Limb == LimbType.Head && neck.Limbs[0].Ops[0].Id == "skull", PlanText(neck));
            var artery = Plan(null, null, F("arterialcut", 50f, LimbType.LeftThigh));
            Check("計畫：左大腿的動脈出血 → 左腳，撐開後縫合（沒有別的步驟）", artery.Limbs.Count == 1 && artery.Limbs[0].Limb == LimbType.LeftLeg && artery.Limbs[0].Ops[0].Steps.Count == 0, PlanText(artery));
            var chest = Plan(null, null, F("fracturedribs", 60f), F("pneumothorax", 30f), F("aorticrupture", 20f));
            Check("計畫：主動脈、氣胸、肋骨都在軀幹 → 只開一次，先主動脈、再引流、再肋骨", chest.Limbs.Count == 1 &&
                chest.Limbs[0].Ops.Select(o => o.Id).SequenceEqual(new[] { "aorta", "drain", "ribs" }) && chest.Urgent, PlanText(chest));
            var hard = Plan(s => s == "NT_HardmodeAorticRupture", null, F("aorticrupture", 20f));
            Check("計畫：NT_HardmodeAorticRupture 開著 → 主動脈不開（要氣球和支架），寫出原因", hard.Empty && hard.Skipped.Any(x => x.Contains("NT_HardmodeAorticRupture")), PlanText(hard));
            var order = Plan(null, null, F("fracturedskull", 40f), F("arterialcut", 50f, LimbType.RightArm), F("carotidarterialcut", 30f));
            Check("計畫：頸動脈（頭）先於右手動脈；頭部的顱骨一起做", order.Limbs.Count == 2 && order.Limbs[0].Limb == LimbType.Head && order.Limbs[1].Limb == LimbType.RightArm &&
                order.Limbs[0].Ops.Select(o => o.Id).SequenceEqual(new[] { "carotid", "skull" }), PlanText(order));
            Check("計畫：內出血 10（門檻 12，2.20.5 以前 40）→ 不開；20 → 軀幹撐開後縫合",
                Plan(null, null, F("internalbleeding", 10f)).Empty && Plan(null, null, F("internalbleeding", 20f)).Limbs.Count == 1);
            var closed = Plan(null, new HashSet<string> { "aorta" }, F("fracturedribs", 60f));
            Check("計畫：<Surgery procedures> 沒開放肋骨 → 不開，寫出原因", closed.Empty && closed.Skipped.Any(x => x.Contains("沒開放")), PlanText(closed));
            bool All(Identifier _) => true;
            var weak = Surgery.Restrict(chest, rules, 40f, All, 30f, 45f);
            Check("醫療 40：主動脈、引流照做，肋骨（要 45）不做", weak.Limbs.Count == 1 && weak.Limbs[0].Ops.Select(o => o.Id).SequenceEqual(new[] { "aorta", "drain" }) && weak.Skipped.Any(x => x.Contains("45")), PlanText(weak));
            var low = Surgery.Restrict(chest, rules, 20f, All, 30f, 45f);
            Check("醫療 20：什麼都不開（開刀和縫合要 30）", low.Empty && low.Skipped.Any(x => x.Contains("30")), PlanText(low));
            var noDrain = Surgery.Restrict(chest, rules, 60f, i => i != "drainage", 30f, 45f);
            Check("沒有引流管：引流不做，主動脈、肋骨照做", noDrain.Limbs[0].Ops.Select(o => o.Id).SequenceEqual(new[] { "aorta", "ribs" }) && noDrain.Skipped.Any(x => x.Contains("缺")), PlanText(noDrain));
            var noSuture = Surgery.Restrict(chest, rules, 60f, i => i != "suture", 30f, 45f);
            Check("沒有縫線：什麼都不開", noSuture.Empty, PlanText(noSuture));
            var two = Surgery.ItemsFor(order, rules);
            Check("兩個部位 → 要兩條縫線、骨鑽和骨釘各一", two.GetValueOrDefault("suture".ToIdentifier()) == 2 && two.GetValueOrDefault("surgicaldrill".ToIdentifier()) == 1 && two.GetValueOrDefault("osteosynthesisimplants".ToIdentifier()) == 1,
                string.Join(",", two.Select(p => $"{p.Key}×{p.Value}")));
        }

        private static void StepMachineChecks(MedicalKnowledge.SurgeryRulesRow rules, IReadOnlyList<MedicalKnowledge.OperationRow> ops)
        {
            var plan = Surgery.PlanFor(new[] { F("fracturedribs", 60f) }, ops, _ => false, null);
            var pr = new Surgery.OpProgress();
            var v = new Surgery.OpView { Numb = false, NumbToStart = false, Safe = true };
            v.Set("fracturedribs".ToIdentifier(), LimbType.None, 60f);
            void Is(string name, Surgery.Move move, string item = null, LimbType limb = LimbType.None)
            {
                var m = Surgery.Next(plan, rules, pr, v);
                Check($"步驟：{name}", m.Move == move && (item == null || m.Step?.Item == item) && (limb == LimbType.None || m.Limb == limb), m.ToString());
            }
            void S(string id, float strength) => v.Set(id.ToIdentifier(), LimbType.Torso, strength);
            Is("沒有止痛 → 先止痛", Surgery.Move.Numb);
            (v.Numb, v.NumbToStart, v.Danger) = (true, true, "戰鬥中");
            Is("還沒下刀遇到危險 → 停下（不用縫）", Surgery.Move.Stop);
            v.Danger = null;
            v.Safe = false;
            Is("清醒、不在病床旁 → 不下刀", Surgery.Move.Stop);
            v.Safe = true;
            Is("有止痛、在病床旁 → 軀幹切開", Surgery.Move.Use, "advscalpel", LimbType.Torso);
            var trial = Surgery.Next(plan, rules, pr, v);
            pr.Opened.Add(LimbType.Torso);
            Check("步驟：試切未生效，撤回暫記切口並重試，不誤報已縫好",
                Surgery.UndoMissedCut(trial, plan, rules, pr, v) && !pr.Opened.Contains(LimbType.Torso) &&
                Surgery.Next(plan, rules, pr, v).Move == Surgery.Move.Use && !Surgery.SurgeryResults(plan, pr, v, out _));
            pr.Opened.Add(LimbType.Torso);
            S("surgeryincision", 50f);
            Check("步驟：真有切口，不能撤回收尾責任", !Surgery.UndoMissedCut(trial, plan, rules, pr, v) && pr.Opened.Contains(LimbType.Torso));
            Is("切口 50 → 等到 99", Surgery.Move.Wait, "advscalpel");
            S("surgeryincision", 100f);
            Is("切口 100 → 止血鉗", Surgery.Move.Use, "advhemostat");
            S("clampedbleeding", 100f);
            v.Safe = false;
            Is("撐開前不安全 → 中止", Surgery.Move.Abort, "advretractors");
            v.Safe = true;
            v.Numb = false;
            Is("撐開前止痛退了 → 補止痛", Surgery.Move.Numb);
            v.Numb = true;
            Is("止血 100 → 撐開", Surgery.Move.Use, "advretractors");
            S("retractedskin", 100f);
            Is("撐開 100 → 鑽骨", Surgery.Move.Use, "surgicaldrill");
            S("drilledbones", 60f);
            Is("鑽骨 60 → 等", Surgery.Move.Wait, "surgicaldrill");
            S("drilledbones", 100f);
            Is("鑽骨 100 → 骨內固定", Surgery.Move.Use, "osteosynthesisimplants");
            v.Levels[("fracturedribs".ToIdentifier(), LimbType.None)] = 0f;
            Is("骨折好了 → 縫合軀幹", Surgery.Move.Close, limb: LimbType.Torso);
            var failed = new Surgery.OpProgress();
            failed.Failed.Add(plan.Ops.First().Id);
            Check("手術：治療目標達成才可回報成功，已放棄不能算成功",
                Surgery.SurgeryResults(plan, pr, v, out _) && !Surgery.SurgeryResults(plan, failed, v, out _));
            v.Danger = "接到命令";
            Is("開著遇到危險（接到命令）→ 中止", Surgery.Move.Abort);
            pr.Aborting = "接到命令";
            Is("中止後 → 縫合每個打開的部位", Surgery.Move.Close, limb: LimbType.Torso);
            foreach (var s in new[] { "surgeryincision", "clampedbleeding", "retractedskin", "drilledbones" }) { v.Levels[(s.ToIdentifier(), LimbType.Torso)] = 0f; }
            Is("都縫好了 → 停下", Surgery.Move.Stop);
            Check("縫合後切口沒了 → 算縫好；狀態沒出現 → 工具沒有作用", Surgery.Worked(new Surgery.StepMove(Surgery.Move.Close, LimbType.Torso), 100f, 0f, rules) &&
                !Surgery.Worked(new Surgery.StepMove(Surgery.Move.Use, LimbType.Torso, rules.Open[0]), 0f, 0f, rules) &&
                Surgery.Worked(new Surgery.StepMove(Surgery.Move.Use, LimbType.Torso, rules.Open[0]), 0f, 16f, rules));
            // A drain: after retracting, drainage; then close. An aorta: straight to the suture.
            var chest = Surgery.PlanFor(new[] { F("pneumothorax", 30f), F("aorticrupture", 20f) }, ops, _ => false, null);
            var pc = new Surgery.OpProgress();
            var vc = new Surgery.OpView { Numb = true, NumbToStart = true, Safe = true };
            foreach (var s in new[] { "surgeryincision", "clampedbleeding", "retractedskin" }) { vc.Set(s.ToIdentifier(), LimbType.Torso, 100f); }
            vc.Set("pneumothorax".ToIdentifier(), LimbType.None, 30f);
            vc.Set("aorticrupture".ToIdentifier(), LimbType.None, 20f);
            pc.Opened.Add(LimbType.Torso);
            var m1 = Surgery.Next(chest, rules, pc, vc);
            vc.Levels[("pneumothorax".ToIdentifier(), LimbType.None)] = 0f;
            var m2 = Surgery.Next(chest, rules, pc, vc);
            Check("氣胸加主動脈：撐開後引流，再縫合（縫合清主動脈）", m1.Move == Surgery.Move.Use && m1.Step?.Item == "drainage" && m2.Move == Surgery.Move.Close, $"{m1} → {m2}");
            // Away from a bed: only deep enough.
            var art = Surgery.PlanFor(new[] { F("arterialcut", 50f, LimbType.LeftLeg) }, ops, _ => false, null);
            var va = new Surgery.OpView { Numb = true, NumbToStart = true, Safe = true, InPlace = true, Deep = false };
            va.Set("arterialcut".ToIdentifier(), LimbType.LeftLeg, 50f);
            var shallow = Surgery.Next(art, rules, new Surgery.OpProgress(), va);
            va.Deep = true;
            var deep = Surgery.Next(art, rules, new Surgery.OpProgress(), va);
            Check("不在病床旁（就地）：昏得不夠深不下刀，夠深在左腳切開", shallow.Move == Surgery.Move.Stop && deep.Move == Surgery.Move.Use && deep.Limb == LimbType.LeftLeg, $"{shallow} / {deep}");
            // Tweezers: repeat, then stop at the most uses.
            var fb = Surgery.PlanFor(new[] { F("foreignbody", 40f, LimbType.RightArm) }, ops, _ => false, null);
            var pf = new Surgery.OpProgress();
            pf.Opened.Add(LimbType.RightArm);
            var vf = new Surgery.OpView { Numb = true, NumbToStart = true, Safe = true };
            foreach (var s in new[] { "surgeryincision", "clampedbleeding", "retractedskin" }) { vf.Set(s.ToIdentifier(), LimbType.RightArm, 100f); }
            vf.Set("foreignbody".ToIdentifier(), LimbType.RightArm, 40f);
            var t1 = Surgery.Next(fb, rules, pf, vf);
            pf.Uses[t1.Key] = fb.Limbs.Count > 0 ? fb.Limbs[0].Ops[0].Steps[0].Repeat : 99;
            var t2 = Surgery.Next(fb, rules, pf, vf);
            Check("異物：撐開後用鑷子，用到上限就縫合", t1.Move == Surgery.Move.Use && t1.Step?.Item == "tweezers" && t2.Move == Surgery.Move.Close, $"{t1} → {t2}");
        }

        /// <summary>On a live bot: the lock on an opened patient, Neurotrauma's surgery skill, the kit's tools by reflection.</summary>
        private static void OperateLiveChecks(MedicalKnowledge.SurgeryRulesRow rules)
        {
            var medic = ManagedBots().FirstOrDefault(c => c.IsMedic && !c.IsDead);
            if (medic != null)
            {
                float skill = NtBridge.SurgerySkill(medic), medical = medic.GetSkillLevel("medical".ToIdentifier());
                Check($"Neurotrauma 的手術技能 = 醫療（沒裝 NT Surgery Plus）：{medic.Name}", Math.Abs(skill - medical) < 0.01f, $"手術 {skill:0.0}、醫療 {medical:0.0}");
            }
            else { Log("略過手術技能的檢查：沒有醫官 bot", Color.Orange); }
            Check("手術包的工具 Neurotrauma 都有程式（反射找得到）", rules.KitTools.All(i => NtBridge.HasKitTool(i.Value)), string.Join(",", rules.KitTools.Where(i => !NtBridge.HasKitTool(i.Value))));
            var p = ManagedBots().FirstOrDefault(c => !c.IsDead && !c.IsMedic && c.CharacterHealth != null && !c.GodMode);
            if (p == null) { Log("略過開刀中的鎖：沒有可以測的 bot", Color.Orange); return; }
            // Run 132: three operations stood still behind a fetch or walk that never finished. The objective now watches
            // them alongside (concurrent) and gives a fetch a time limit.
            if (medic?.AIController is HumanAIController mai)
            {
                var op = new Surgery.Op { Patient = p, Surgeon = medic, Plan = new Surgery.OpPlan() };
                var objective = new AIObjectiveOperate(medic, mai.ObjectiveManager, op);
                double now = GameClock.Now;
                (op.FetchId, op.FetchSince) = ("suture".ToIdentifier(), now - AIObjectiveOperate.FetchLimit - 1.0);
                bool overdue = Surgery.FetchOverdue(op, "suture".ToIdentifier(), now, AIObjectiveOperate.FetchLimit);
                bool other = Surgery.FetchOverdue(op, "drainage".ToIdentifier(), now, AIObjectiveOperate.FetchLimit);
                Surgery.Fetching(op, medic, null, now);
                Check($"開刀的目標同時看著取物和走路（原版的 GetItem、GoTo 沒結束也不會卡住），取物超過 {AIObjectiveOperate.FetchLimit:0} 秒就放棄並寫出原因",
                    objective.ConcurrentObjectives && overdue && !other && op.FetchId == null, $"concurrent {objective.ConcurrentObjectives}、逾時 {overdue}、別的物品 {other}");
            }
            var touched = new Dictionary<Affliction, float>();
            try
            {
                var offered = new Dictionary<Identifier, float> { ["suture".ToIdentifier()] = 50f, ["antibleeding1".ToIdentifier()] = 20f, ["drainage".ToIdentifier()] = 40f };
                MedicalKnowledge.LockOpened(p.CharacterHealth, offered);
                Check("沒開刀時：縫線、引流管不鎖", offered.ContainsKey("suture".ToIdentifier()) && offered.ContainsKey("drainage".ToIdentifier()));
                Afflict(p, "retractedskin", 100f, touched, LimbType.Torso);
                MedicalKnowledge.LockOpened(p.CharacterHealth, offered);
                Check("撐開的病人：別人的急救不用縫線、引流管（繃帶照用）", !offered.ContainsKey("suture".ToIdentifier()) && !offered.ContainsKey("drainage".ToIdentifier()) && offered.ContainsKey("antibleeding1".ToIdentifier()),
                    string.Join(",", offered.Keys));
                var gate = Surgery.PatientGate(p, out _);
                Check("開著的病人（不是 bot 開的）：不開刀", gate != null && gate.Contains("切口"), gate ?? "可以開");
            }
            finally
            {
                Restore(touched, p);
                Surgery.DecideNow();
            }
            var player = Character.CharacterList.FirstOrDefault(c => !c.IsBot && c.IsHuman && !c.IsDead);
            if (player != null) { Check($"玩家 {player.Name}：不開刀", Surgery.PatientGate(player, out _)?.Contains("玩家") == true); }
            else { Log("略過「玩家不開刀」：測試伺服器上沒有玩家（規則：Config.IsManagedBot、Patients.IsPlayerPatient）", Color.Orange); }
        }
    }
}
