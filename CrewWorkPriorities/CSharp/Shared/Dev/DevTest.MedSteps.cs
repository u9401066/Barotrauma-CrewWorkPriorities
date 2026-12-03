using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Neurotrauma's treatment trees (MedicalKnowledge.Steps.cs): the "medrules" step that checks them within one frame,
    /// and the live scenarios "fracture" (bandage, then cast), "dislocation" (painkiller, then wrench, by the medic's
    /// skill, without an overdose) and "infection" (a dirty bandage over a cast is replaced, the cast stays), each logging
    /// every change on the patient (limbs named as Neurotrauma names them) with the second it happened, what was used up
    /// and what both bots are doing.
    /// </summary>
    internal static partial class DevTest
    {
        private static readonly Identifier MedicalSkillId = "medical".ToIdentifier();

        /// <summary>The self-test's part for the steps: what makes the states the trees need, and that the chains resolve.</summary>
        private static void StepSelfTest()
        {
            var bandagers = MedicalKnowledge.ProducersOf("bandaged".ToIdentifier());
            Check("前置步驟：知道什麼會產生 bandaged（medical.xml <Produce>：繃帶）", bandagers.Any(p => p.Item == "antibleeding1"), string.Join("、", bandagers.Select(p => p.Item.Value)));
            var painkillers = MedicalKnowledge.ProducersOf("analgesia".ToIdentifier());
            Check("前置步驟：從物品自己的效果找到會產生 analgesia 的止痛藥", painkillers.Any(p => p.Source == MedicalKnowledge.Source.Declared),
                string.Join("、", painkillers.Select(p => p.Item.Value)));
            var fracture = MedicalKnowledge.Prerequisites("fracturedextremity".ToIdentifier());
            Check("骨折鏈：石膏要先有 bandaged ← 繃帶", fracture.Any(n => n.Then.Item == "gypsum" && n.State == "bandaged" && !n.Eases && n.Makers.Any(m => m.Item == "antibleeding1")), Chain(fracture));
            var dislocation = MedicalKnowledge.Prerequisites("dislocation".ToIdentifier());
            Check("脫臼鏈：扳手 strict 醫療 60、有 analgesia 時 30 ← 止痛藥",
                dislocation.Any(n => n.Eases && n.Then.Strict && n.Then.EasedSkill == 30f && n.State == "analgesia" && n.Makers.Count > 0), Chain(dislocation));
            var wrenches = MedicalKnowledge.RemediesFor("dislocation".ToIdentifier()).Where(r => r.Source != MedicalKnowledge.Source.Declared && r.Strict).ToList();
            Check("Neurotrauma 認得的扳手都照同一條規則（strict、止痛後 30）", wrenches.Count >= 2 && wrenches.All(r => r.EasedSkill == 30f && r.Skill == "medical:60"),
                string.Join("、", wrenches.Select(r => $"{r.Item}（{r.Source}）")));
            Check("前置步驟不會走到開刀（沒有東西算成產生 retractedskin、drilledbones）",
                MedicalKnowledge.ProducersOf("retractedskin".ToIdentifier()).Count == 0 && MedicalKnowledge.ProducersOf("drilledbones".ToIdentifier()).Count == 0);
            var dirt = MedicalKnowledge.RemediesFor("bandageddirty".ToIdentifier()).Where(r => r.Source == MedicalKnowledge.Source.Table).ToList();
            var shears = dirt.FirstOrDefault(r => r.Item == "traumashears");
            var knife = dirt.FirstOrDefault(r => r.Item == "divingknife");
            Check("髒繃帶：創傷剪不用在有石膏、止血帶的部位", shears != null && Ids(shears.Forbids).Contains("plastercast") && Ids(shears.Forbids).Contains("tourniqueted"),
                shears?.Forbids ?? "沒有條目");
            Check("髒繃帶：創傷剪要醫療 10、潛水刀要醫療 30，strict（檢定失敗會割傷）", shears?.Strict == true && shears.Skill == "medical:10" && knife?.Strict == true && knife.Skill == "medical:30",
                $"創傷剪 {shears?.Skill}{(shears?.Strict == true ? " strict" : "")}｜潛水刀 {knife?.Skill}{(knife?.Strict == true ? " strict" : "")}");
            Check("髒繃帶：換新、剪掉都只在有傷口或感染的部位（ifany，不然繃帶換不完）", dirt.Count >= 3 && dirt.All(r => Ids(r.IfAny).Contains("infectedwound") && Ids(r.IfAny).Contains("lacerations")),
                string.Join("；", dirt.Select(r => $"{r.Item} ifany={r.IfAny}")));
            var ribs = MedicalKnowledge.RemediesFor("fracturedribs".ToIdentifier()).FirstOrDefault(r => r.Item == "antibleeding1" && r.Source == MedicalKnowledge.Source.Table);
            Check("肋骨骨折的繃帶：身上任何一處有繃帶就算（givenanywhere，Neurotrauma 看全身）", ribs?.GivenAnywhere == true, ribs == null ? "沒有條目" : $"given={ribs.Given}");
            // Neurotrauma's opiates (MeleeWeapon RequiredSkill): read from the items, not written anywhere in CWP.
            var expected = new[] { ("opium", "medical:40"), ("antidama1", "medical:50"), ("antidama2", "medical:72") };
            var wrong = expected.Where(x => painkillers.FirstOrDefault(p => p.Item == x.Item1) is MedicalKnowledge.Remedy p && p.Skill != x.Item2).Select(x => x.Item1).ToList();
            Check("止痛藥的產生者帶著物品自己的技能要求（鴉片 40、嗎啡 50、芬太尼 72）", painkillers.Any(p => p.Skill.Length > 0) && wrong.Count == 0,
                string.Join("、", painkillers.Select(p => $"{p.Item}{(p.Skill.Length > 0 ? $" {p.Skill}" : "（沒有）")}")));
            var unknown = MedicalKnowledge.ConditionAfflictions().Where(id => !AfflictionPrefab.Prefabs.ContainsKey(id)).ToList();
            Check("medical.xml 條件裡的病症 ID 都存在（requires、forbids、given、ifany、eased…）", unknown.Count == 0, string.Join("、", unknown.Take(6)));
        }

        private static string Chain(IEnumerable<(MedicalKnowledge.Remedy Then, Identifier State, bool Eases, IReadOnlyList<MedicalKnowledge.Remedy> Makers)> needs) =>
            string.Join("；", needs.Select(n => $"{n.Then.Item}{(n.Eases ? "（技能）" : "")} ← {n.State} ← {string.Join(",", n.Makers.Select(m => m.Item.Value))}"));

        /// <summary>
        /// The steps before a treatment, as a managed rescuer would be offered them: the bandage for the cast (scored for
        /// the fracture, so it goes on that leg); for a dislocation, the wrench from 60, a painkiller first from 30 (one
        /// the medic is sure of, the gentlest first, none with an opiate overdose; the wrench once it works) and nothing
        /// below (a bandage holds it); the bandage parts (DevTest.MedBandages.cs); the next step in the reports and the
        /// look-over's plan; and CWP's own look-ups leave the patient vanilla scores items for as it was. The user's
        /// medical skill is set for each case and put back.
        /// </summary>
        private static void StepRules(Character p, Character u, Dictionary<Affliction, float> t)
        {
            if (u.Info?.Job == null) { return; }
            float had = u.Info.Job.GetSkillLevel(MedicalSkillId);
            try
            {
                FractureSteps(p, u, t);
                Restore(t, p);
                DislocationSteps(p, u, t);
                Restore(t, p);
                BoneAndDirtSteps(p, u, t);
                Restore(t, p);
                OtherBotSteps(p, u, t);
            }
            finally
            {
                u.Info.SetSkillLevel(MedicalSkillId, had);
                MedicalKnowledge.Forget(p);
            }
        }

        /// <summary>Sets the medical skill (the job's) and returns what the bot really has now (talents and afflictions count).</summary>
        private static float SetMedical(Character c, float level, Character patient)
        {
            c.Info.SetSkillLevel(MedicalSkillId, level);
            MedicalKnowledge.Forget(patient);
            return c.GetSkillLevel(MedicalSkillId);
        }

        private static void FractureSteps(Character p, Character u, Dictionary<Affliction, float> t)
        {
            var fracture = Afflict(p, "fracturedextremity", 60f, t, LimbType.LeftLeg);
            if (fracture == null) { return; }
            float have = SetMedical(u, 50f, p);
            var leg = p.CharacterHealth.GetAfflictionLimb(fracture);
            var offered = Ask(p, u, leg);
            float step = MedicalKnowledge.StepEffect(fracture.Prefab, "antibleeding1".ToIdentifier(), p.CharacterHealth, leg, u);
            Check($"骨折（醫療 {have:0}）：繃帶是石膏的前置步驟、評分算在骨折上（包在左腳），石膏還不行", Offers(offered, "antibleeding1") && step > 0f && !Offers(offered, "gypsum"),
                $"{Offered(offered)}｜繃帶對骨折 {step:0}");
            var finding = MedicalKnowledge.Assess(p, u, scanner: true).FirstOrDefault(f => f.Affliction == fracture);
            Check("評估：骨折的計畫是「用繃帶再用石膏」", finding != null && finding.Item == "antibleeding1" && finding.Then == "gypsum", Said(finding));
            // The live scenarios' log keys: vanilla's limb for a leg affliction is the thigh (first in ragdoll order).
            var keys = TreeSnapshot(p, new HashSet<string> { "fracturedextremity" });
            Check("情境紀錄：左腳的骨折記成 fracturedextremity@LeftLeg（原版給的是大腿 LeftThigh）", keys.ContainsKey("fracturedextremity@LeftLeg"),
                $"{string.Join("、", keys.Keys)}｜原版部位 {leg?.type}");
            // A look-up for someone else in between (the rescue gate's, the escort's) keeps the patient vanilla scores for.
            Ask(p, u, leg);
            if (ManagedBots().FirstOrDefault(c => c != p && c != u && !c.IsDead) is Character other)
            {
                MedicalKnowledge.CanTreat(other, u);
                RescueGate.Allow(u, other);
                Check("CWP 自己的查詢（能不能治、急救不空轉）不會改掉原版接著評分的病人", MedicalKnowledge.AskedHealth == p.CharacterHealth,
                    $"之後評分的是 {MedicalKnowledge.AskedHealth?.Character?.Name ?? "沒有"}");
            }
            have = SetMedical(u, 20f, p);
            offered = Ask(p, u, leg);
            string left = MedicalKnowledge.Leftovers(p, u) ?? "";
            Check($"醫療 {have:0}（石膏要 40）：不包繃帶也不上石膏，「還剩」說要技能", !Offers(offered, "antibleeding1") && !Offers(offered, "gypsum") && left.Contains("medical:40"),
                $"{Offered(offered)}｜還剩：{left}");
            SetMedical(u, 50f, p);
            Afflict(p, "bandaged", 50f, t, LimbType.LeftLeg);
            offered = Ask(p, u, leg);
            Check("包好了：不再包（不是步驟了），上石膏", !Offers(offered, "antibleeding1") && Offers(offered, "gypsum") &&
                MedicalKnowledge.StepsAt(p.CharacterHealth, leg, u).Count == 0, Offered(offered));
        }

        private static void DislocationSteps(Character p, Character u, Dictionary<Affliction, float> t)
        {
            var dislocation = Afflict(p, "dislocation", 60f, t, LimbType.LeftArm);
            if (dislocation == null) { return; }
            var arm = p.CharacterHealth.GetAfflictionLimb(dislocation);
            // The wrenches: CWP's strict entries for it (the bandage that holds it is an entry too).
            var wrenches = MedicalKnowledge.RemediesFor(dislocation.Identifier).Where(r => r.Source != MedicalKnowledge.Source.Declared && r.Strict).Select(r => r.Item).ToHashSet();
            var painkillers = MedicalKnowledge.ProducersOf("analgesia".ToIdentifier()).Select(r => r.Item).ToHashSet();
            bool Any(Dictionary<Identifier, float> offered, HashSet<Identifier> items) => offered.Any(x => x.Value > 0f && items.Contains(x.Key));
            foreach (float level in new[] { 70f, 55f, 45f, 20f })
            {
                float have = SetMedical(u, level, p);
                var offered = Ask(p, u, arm);
                bool wrench = Any(offered, wrenches), pain = Any(offered, painkillers);
                if (have >= 60f) { Check($"脫臼、醫療 {have:0}：直接用扳手，不先打止痛", wrench && !pain, Offered(offered)); }
                else if (have >= 30f)
                {
                    Check($"脫臼、醫療 {have:0}：先打止痛，還不用扳手", pain && !wrench, Offered(offered));
                    PainkillerChoice(p, u, t, dislocation, offered, have, painkillers, wrenches);
                    Afflict(p, "analgesia", 5f, t);
                    offered = Ask(p, u, arm);
                    Check($"止痛起來了（analgesia 5）：用扳手，不再打止痛", Any(offered, wrenches) && !Any(offered, painkillers), Offered(offered));
                    Afflict(p, "analgesia", 0f, t);
                }
                else
                {
                    Check($"脫臼、醫療 {have:0}：不碰扳手也不打止痛，先包繃帶擋住傷害", !wrench && !pain && Offers(offered, "antibleeding1"), Offered(offered));
                    Afflict(p, "bandaged", 50f, t, LimbType.LeftArm);
                    offered = Ask(p, u, arm);
                    string left = MedicalKnowledge.Leftovers(p, u) ?? "";
                    Check("包好了：不再包，「還剩」說扳手要技能", !Offers(offered, "antibleeding1") && left.Contains("medical:60"), $"{Offered(offered)}｜還剩：{left}");
                    Afflict(p, "bandaged", 0f, t, LimbType.LeftArm);
                }
            }
        }

        /// <summary>
        /// A medic between the wrench's two checks: only painkillers it passes the own check of for sure (a failed opiate
        /// overdoses more), the gentlest first; the look-over says that plan, not the bandage that only holds it; and with
        /// an opiate overdose no painkiller, and the leftovers say why.
        /// </summary>
        private static void PainkillerChoice(Character p, Character u, Dictionary<Affliction, float> t, Affliction dislocation, Dictionary<Identifier, float> offered,
            float have, HashSet<Identifier> painkillers, HashSet<Identifier> wrenches)
        {
            var unsure = MedicalKnowledge.ProducersOf("analgesia".ToIdentifier()).Where(r => !MedicalKnowledge.Sure(r, u)).Select(r => r.Item).ToHashSet();
            Check($"醫療 {have:0}：技能不到的止痛藥不拿來當前置步驟（原版有機會失敗，失敗的鴉片類中毒更重）", !offered.Any(x => x.Value > 0f && unsure.Contains(x.Key)),
                $"{Offered(offered)}｜技能不到：{string.Join("、", unsure)}");
            var given = offered.Where(x => x.Value > 0f && painkillers.Contains(x.Key)).OrderByDescending(x => x.Value).Select(x => x.Key).ToList();
            if (given.Count >= 2)
            {
                Check($"醫療 {have:0}：好幾種止痛藥時先用副作用小的", given.Skip(1).All(g => MedicalKnowledge.Harm(given[0]) <= MedicalKnowledge.Harm(g)),
                    string.Join(" > ", given.Select(g => $"{g}（副作用 {MedicalKnowledge.Harm(g):0}）")));
            }
            var plan = MedicalKnowledge.Assess(p, u, scanner: true).FirstOrDefault(f => f.Affliction == dislocation);
            Check($"評估（醫療 {have:0}）：脫臼的計畫是先止痛再用扳手（bot 真的會這樣做，不是只包繃帶）", plan != null && painkillers.Contains(plan.Item) && wrenches.Contains(plan.Then),
                plan == null ? "沒列出" : $"{Said(plan)}，之後 {(plan.Then.IsEmpty ? "沒有" : plan.Then.Value)}");
            // An opiate overdose: no painkiller (FirstAidRules.OverdoseGuard), and the leftovers say why. Bandaged, so the
            // bandage that holds it isn't something to give either.
            Afflict(p, "bandaged", 50f, t, LimbType.LeftArm);
            Afflict(p, "opiateoverdose", 30f, t);
            var poisoned = Ask(p, u, p.CharacterHealth.GetAfflictionLimb(dislocation));
            string left = MedicalKnowledge.Leftovers(p, u) ?? "";
            Check("鴉片類中毒 30：不打止痛，「還剩」說暫時不能用，不說下一步打止痛", !poisoned.Any(x => x.Value > 0f && painkillers.Contains(x.Key)) && left.Contains("暫時不能用"),
                $"{Offered(poisoned)}｜還剩：{left}");
            Afflict(p, "opiateoverdose", 0f, t);
            Afflict(p, "bandaged", 0f, t, LimbType.LeftArm);
        }

        // ---------------- live scenarios ----------------

        /// <summary>"fracture [off] [weak]": a broken left leg; the medic gets a cast and two bandages. Expected: bandage, then cast.</summary>
        private static void FractureScenario(string[] parts) =>
            TreeScenario("fracture", parts, new[] { "gypsum", "antibleeding1", "antibleeding1" }, parts.Contains("weak") ? 20f : 50f,
                p => Hurt(p, "fracturedextremity", 60f, LimbType.LeftLeg),
                new[] { "fracturedextremity", "bandaged", "bandageddirty", "plastercast" },
                w =>
                {
                    int bandage = w.First("bandaged@LeftLeg"), castAt = w.First("plastercast@LeftLeg");
                    string when = $"包繃帶 {Time(bandage)}、上石膏 {Time(castAt)}";
                    if (parts.Contains("weak")) { return (castAt < 0 && bandage < 0, $"醫療不到 40：不該包也不該上｜{when}"); }
                    return (castAt > 0 && bandage >= 0 && bandage <= castAt, when);
                });

        /// <summary>
        /// "dislocation [skill=45] [off]": a dislocated left arm; the medic gets a wrench, opium, morphine and fentanyl. Only
        /// a painkiller it passes the check of for sure is a step (at 45: opium, not morphine at 50 or fentanyl at 72; the
        /// log's item counts show which was used).
        /// </summary>
        private static void DislocationScenario(string[] parts)
        {
            float skill = parts.Select(s => s.StartsWith("skill=") && float.TryParse(s.Substring(6), out float v) ? v : -1f).FirstOrDefault(v => v >= 0f);
            if (skill <= 0f) { skill = 45f; }
            TreeScenario("dislocation", parts, new[] { "wrench", "opium", "antidama1", "antidama2" }, skill,
                p => Hurt(p, "dislocation", 60f, LimbType.LeftArm),
                new[] { "dislocation", "analgesia", "fracturedextremity", "bandaged", "opiateoverdose" },
                w =>
                {
                    int pain = w.First("analgesia"), reduced = w.Lost("dislocation@LeftArm"), broke = w.First("fracturedextremity@LeftArm");
                    string when = $"止痛 {Time(pain)}、復位 {Time(reduced)}、左手骨折 {Time(broke)}、繃帶 {Time(w.First("bandaged@LeftArm"))}";
                    if (broke > 0) { return (false, $"復位失敗把手弄斷了｜{when}"); }
                    if (skill >= 60f) { return (reduced > 0, when); }
                    // Neurotrauma: from 30 an opiate overdose makes breathing shallow (a failed fentanyl: 40).
                    float overdose = w.Peak("opiateoverdose");
                    if (skill >= 30f) { return (pain > 0 && reduced > 0 && pain <= reduced && overdose <= 30f, $"{when}、鴉片類中毒最高 {overdose:0}（不能超過 30）"); }
                    return (reduced < 0, $"醫療不到 30：不該復位｜{when}");
                });
        }

        /// <summary>
        /// "infection [off]": a cast on the right arm with a dirty bandage and an infected wound; the medic gets trauma
        /// shears, a bandage and ointment. Expected: the dirty bandage replaced, the cast still on. off: CWP's medical
        /// knowledge off (vanilla's own choice: the shears, which cut the cast too).
        /// </summary>
        private static void InfectionScenario(string[] parts) =>
            TreeScenario("infection", parts, new[] { "traumashears", "antibleeding1", "ointment" }, 50f,
                p =>
                {
                    Hurt(p, "fracturedextremity", 20f, LimbType.RightArm);
                    Hurt(p, "plastercast", 100f, LimbType.RightArm);
                    Hurt(p, "bandageddirty", 30f, LimbType.RightArm);
                    Hurt(p, "infectedwound", 40f, LimbType.RightArm);
                },
                new[] { "plastercast", "bandageddirty", "bandaged", "infectedwound", "fracturedextremity" },
                w => (w.Has("plastercast@RightArm") && !w.Has("bandageddirty@RightArm"),
                    $"髒繃帶 {(w.Has("bandageddirty@RightArm") ? "還在" : $"{Time(w.Lost("bandageddirty@RightArm"))} 換掉")}、新繃帶 {Time(w.First("bandaged@RightArm"))}、" +
                    $"石膏 {(w.Has("plastercast@RightArm") ? "還在" : $"{Time(w.Lost("plastercast@RightArm"))} 被拆掉")}、感染 {w.Strength("infectedwound@RightArm"):0}"));

        private static string Time(int sec) => sec < 0 ? "沒有" : $"+{sec}s";

        /// <summary>What a tree scenario saw on the patient: when each watched affliction ("id@limb") appeared and went.</summary>
        private sealed class TreeWatch
        {
            public readonly Dictionary<string, int> Seen = new Dictionary<string, int>(), Gone = new Dictionary<string, int>();
            public Dictionary<string, float> Last = new Dictionary<string, float>();
            /// <summary>The highest strength seen per key.</summary>
            public readonly Dictionary<string, float> Top = new Dictionary<string, float>();
            public float Peak(string key) => Top.TryGetValue(key, out float v) ? v : 0f;
            public void Note(Dictionary<string, float> now) { foreach (var x in now) { Top[x.Key] = Math.Max(Peak(x.Key), x.Value); } }
            public int First(string key) => Seen.TryGetValue(key, out int s) ? s : -1;
            public int Lost(string key) => Gone.TryGetValue(key, out int s) ? s : -1;
            public bool Has(string key) => Last.ContainsKey(key);
            public float Strength(string key) => Last.TryGetValue(key, out float v) ? v : 0f;
        }

        /// <summary>
        /// A patient (not a medic), the medic with <paramref name="items"/> put on it and its medical skill set to
        /// <paramref name="skill"/> (put back at the end); a second later the wounds. Every second for two minutes, what
        /// changed; then the verdict ("off": CWP's steps, or for "infection" its medical knowledge, off as a control).
        /// </summary>
        private static void TreeScenario(string name, string[] parts, string[] items, float skill, Action<Character> wound, string[] watch,
            Func<TreeWatch, (bool Ok, string Why)> verdict)
        {
            if (!NtBridge.Present) { Log($"情境 {name}：要有 Neurotrauma", Color.Orange); return; }
            var patient = ManagedBots().FirstOrDefault(c => !c.IsMedic && !c.IsDead);
            var medic = ManagedBots().FirstOrDefault(c => c.IsMedic && !c.IsDead);
            if (patient == null || medic?.Info?.Job == null) { Log($"情境 {name}：要一個醫師 bot 和一個不是醫師的 bot", Color.Orange); return; }
            bool off = parts.Contains("off");
            bool steps = MedicalKnowledge.Settings.Steps, use = MedicalKnowledge.Settings.Use;
            float had = medic.Info.Job.GetSkillLevel(MedicalSkillId);
            medic.Info.SetSkillLevel(MedicalSkillId, skill);
            if (off && name == "infection") { MedicalKnowledge.Settings.Use = false; }
            else if (off) { MedicalKnowledge.Settings.Steps = false; }
            foreach (var id in items) { if (Prefab(id, out var prefab)) { Entity.Spawner.AddItemToSpawnQueue(prefab, medic.Inventory); } }
            var ids = new HashSet<string>(watch);
            var w = new TreeWatch();
            var counts = items.Distinct().ToDictionary(i => i, i => 0);
            After(1, name + " wound", () =>
            {
                wound(patient);
                MedicalKnowledge.Forget(patient);
                w.Last = TreeSnapshot(patient, ids);
                w.Note(w.Last);
                foreach (var key in w.Last.Keys) { w.Seen[key] = 0; }
                foreach (var i in counts.Keys.ToList()) { counts[i] = MedicalKnowledge.CountAboard(i.ToIdentifier()); }
                Log($"情境 {name}{(off ? " off" : "")}：{patient.Name}（{patient.Info?.Job?.Prefab.Identifier}）{Shown(w.Last)}｜{medic.Name} 醫療 {medic.GetSkillLevel(MedicalSkillId):0}" +
                    $"（{patient.Name} 自己 {patient.GetSkillLevel(MedicalSkillId):0}），身上放了 {string.Join("、", items)}");
            });
            const int Seconds = 120;
            for (int s = 2; s <= Seconds; s++)
            {
                int sec = s - 1;
                After(s, name + " watch", () =>
                {
                    if (patient.Removed || patient.IsDead) { return; }
                    var now = TreeSnapshot(patient, ids);
                    var changes = now.Where(x => !w.Last.ContainsKey(x.Key)).Select(x => $"出現 {x.Key} {x.Value:0}")
                        .Concat(w.Last.Keys.Where(k => !now.ContainsKey(k)).Select(k => $"消失 {k}")).ToList();
                    foreach (var key in now.Keys) { if (!w.Seen.ContainsKey(key)) { w.Seen[key] = sec; } }
                    foreach (var key in w.Last.Keys) { if (!now.ContainsKey(key)) { w.Gone[key] = sec; } }
                    w.Last = now;
                    w.Note(now);
                    var used = new List<string>();
                    foreach (var i in counts.Keys.ToList())
                    {
                        int n = MedicalKnowledge.CountAboard(i.ToIdentifier());
                        if (n != counts[i]) { used.Add($"{i} {counts[i]}→{n}"); counts[i] = n; }
                    }
                    if (changes.Count == 0 && used.Count == 0 && sec % 10 != 0) { return; }
                    Log($"情境 {name} +{sec}s：{(changes.Count > 0 ? string.Join("、", changes) : "沒有變化")}{(used.Count > 0 ? $"｜物品：{string.Join("、", used)}" : "")}" +
                        $"｜現在 {Shown(now)}｜{patient.Name} 做 {Doing(patient)}｜{medic.Name} 做 {Doing(medic)}");
                });
            }
            After(Seconds + 1, name + " end", () =>
            {
                MedicalKnowledge.Settings.Steps = steps;
                MedicalKnowledge.Settings.Use = use;
                if (!medic.Removed) { medic.Info.SetSkillLevel(MedicalSkillId, had); }
                var (ok, why) = verdict(w);
                Log($"情境 {name}{(off ? " off" : "")} 結束：{(off ? "對照" : ok ? "通過" : "失敗")}｜{why}｜{MedicalKnowledge.UseSummary()}",
                    off ? Color.Orange : ok ? Color.LightGreen : Color.Red);
            });
        }

        /// <summary>
        /// The watched afflictions on the patient by "id@limb" (the limb only for one on a limb, named as Neurotrauma names
        /// it: vanilla's limb for a leg affliction is the thigh), strongest per key.
        /// </summary>
        private static Dictionary<string, float> TreeSnapshot(Character p, HashSet<string> watch)
        {
            var health = p.CharacterHealth;
            var now = new Dictionary<string, float>();
            foreach (var a in health.GetAllAfflictions())
            {
                if (a.Strength < 0.5f || !watch.Contains(a.Identifier.Value)) { continue; }
                var limb = a.Prefab.LimbSpecific ? health.GetAfflictionLimb(a) : null;
                string key = a.Prefab.LimbSpecific ? $"{a.Identifier}@{(limb == null ? "?" : MedicalKnowledge.MainLimb(limb.type).ToString())}" : a.Identifier.Value;
                now[key] = Math.Max(now.GetValueOrDefault(key), a.Strength);
            }
            return now;
        }

        private static string Shown(Dictionary<string, float> now) => now.Count == 0 ? "（都沒有）" : string.Join("、", now.OrderBy(x => x.Key).Select(x => $"{x.Key} {x.Value:0}"));
    }
}
