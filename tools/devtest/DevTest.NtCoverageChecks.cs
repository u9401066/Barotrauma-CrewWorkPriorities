using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.5's Neurotrauma coverage: the rules added so that every condition has its treatment
    /// at the strength Neurotrauma's code makes it matter. Pure, with or without Neurotrauma: an item too worn to work,
    /// two entries of one item being different cases, what is worth the trip to the bed, and the vital signs for what
    /// bleeds a crewmate to death at full vitality. With Neurotrauma: medical.xml's rows and operations themselves.
    /// </summary>
    internal static partial class DevTest
    {
        private static void NtCoverageChecks()
        {
            Check("耐久不夠的物品沒有作用（冰敷袋 25）：20 不用、25 和 100 可以；沒寫 mincondition 的不管耐久",
                MedicalKnowledge.TooWorn(20f, 25f) && !MedicalKnowledge.TooWorn(25f, 25f) && !MedicalKnowledge.TooWorn(100f, 25f) && !MedicalKnowledge.TooWorn(0f, 0f));
            var shallow = new MedicalKnowledge.Remedy { UpTo = 50f };
            var deep = new MedicalKnowledge.Remedy { From = 50.01f, Requires = "retractedskin" };
            Check("同一個物品對同一個病症：from、upto、limb、requires 都一樣才算重複；有一樣不同就是另一種情況",
                MedicalKnowledge.SameCase(shallow, new MedicalKnowledge.Remedy { UpTo = 50f }) && !MedicalKnowledge.SameCase(shallow, deep) &&
                !MedicalKnowledge.SameCase(shallow, new MedicalKnowledge.Remedy { UpTo = 50f, Limb = "torso" }) &&
                !MedicalKnowledge.SameCase(deep, new MedicalKnowledge.Remedy { From = 50.01f }));
            Check("要不要為它去病床：有術式的病症不看強度（主動脈破裂 1、針頭壓著的氣胸 15：原版門檻 30、不扣生命）",
                MedicalKnowledge.WorthSurgery(1f, 0f, true, true) && MedicalKnowledge.WorthSurgery(15f, 0f, false, true));
            Check("要不要為它去病床：沒有術式的照舊（5 以上；不扣生命的要 20；要到原版的治療門檻）",
                !MedicalKnowledge.WorthSurgery(15f, 0f, true, false) && MedicalKnowledge.WorthSurgery(25f, 0f, true, false) && !MedicalKnowledge.WorthSurgery(4f, 2f, true, false) &&
                MedicalKnowledge.WorthSurgery(10f, 2f, true, false) && !MedicalKnowledge.WorthSurgery(25f, 0f, false, false));
            SignChecks();
            Func<Identifier, float> pressure127 = id => id == "bloodpressure" ? 127f : 0f, pressure100 = id => id == "bloodpressure" ? 100f : 0f;
            Check("補液的血壓上限：血壓 127 不打、100 可以（bloodpressure:110）",
                MedicalKnowledge.ForbidHolds("bloodpressure:110", pressure127) && !MedicalKnowledge.ForbidHolds("bloodpressure:110", pressure100));
            if (!NtBridge.Present) { Log("略過 Neurotrauma 的 2.20.5 治療項目（沒有安裝）", Color.Orange); return; }
            CoverageTableChecks();
            CoverageOperationChecks();
        }

        /// <summary>The vital signs 2.20.5 added or corrected (pure).</summary>
        private static void SignChecks()
        {
            var cut = Triage.Classify(Strengths(("arterialcut", 30f)), null);
            var bound = Triage.Classify(Strengths(("arterialcut", 100f), ("tourniqueted", 100f)), Strengths(("arterialcut", 100f), ("tourniqueted", 100f)));
            Check("生命徵象：動脈出血沒上止血帶 → 危急、算急救、停工；上了止血帶（不再上升）→ 嚴重、暫時壓住、不算急救",
                cut.Critical && cut.Acute && cut.OffDuty && bound.Serious && !bound.Critical && !bound.Acute && !bound.OffDuty, $"{cut.Text}｜{bound.Text}");
            int[] left = { 3 }, both = { 3, 4 }, none = Array.Empty<int>();
            Check("生命徵象：止血帶只壓住自己那隻手腳的動脈出血：兩腳都斷動脈、只綁左腳 → 沒壓住；兩腳都綁 → 壓住；沒有動脈出血 → 不算",
                !Triage.HeldEverywhere(both, left) && Triage.HeldEverywhere(both, both) && Triage.HeldEverywhere(left, both) &&
                !Triage.HeldEverywhere(none, both) && !Triage.HeldEverywhere(left, none));
            var carotid = Triage.Classify(Strengths(("carotidarterialcut", 1f)), null);
            Check("生命徵象：頸動脈出血 1 → 危急、算急救", carotid.Critical && carotid.Acute, carotid.Text);
            var donor = Triage.Classify(Strengths(("bloodloss", 30f)), Strengths(("bloodloss", 0f)));
            var steady = Triage.Classify(Strengths(("bloodloss", 40f)), Strengths(("bloodloss", 40f)));
            var bleeding = Triage.Classify(Strengths(("bloodloss", 40f)), Strengths(("bloodloss", 37f)));
            var low = Triage.Classify(Strengths(("bloodloss", 55f)), null);
            Check("生命徵象：失血 30（剛捐血）→ 沒事；40 不再上升 → 嚴重、照常工作；40 還在上升 → 算急救、停工；55 → 危急",
                donor.Level == Triage.Gravity.None && steady.Serious && !steady.Critical && !steady.OffDuty && !steady.Acute &&
                bleeding.Acute && bleeding.OffDuty && low.Critical && !low.Acute, $"{steady.Text}｜{bleeding.Text}｜{low.Text}");
            var seep = Triage.Classify(Strengths(("internalbleeding", 11f)), null);
            var bleed = Triage.Classify(Strengths(("internalbleeding", 12f)), null);
            var heavy = Triage.Classify(Strengths(("internalbleeding", 30f)), null);
            var flood = Triage.Classify(Strengths(("internalbleeding", 40f)), null);
            Check("生命徵象：內出血 11 → 沒事；12 → 嚴重、停工；30 → 危急；40 → 算急救",
                seep.Level == Triage.Gravity.None && bleed.Serious && !bleed.Critical && bleed.OffDuty && heavy.Critical && !heavy.Acute && flood.Acute,
                $"{bleed.Text}｜{heavy.Text}｜{flood.Text}");
            var shock = Triage.Classify(Strengths(("traumaticshock", 31f)), null);
            var mild = Triage.Classify(Strengths(("traumaticshock", 25f)), null);
            Check("生命徵象：創傷性休克 31（隨時呼吸停止）→ 危急、算急救；25 → 嚴重", shock.Critical && shock.Acute && mild.Serious && !mild.Critical, $"{shock.Text}｜{mild.Text}");
            var infarct = Triage.Classify(Strengths(("heartattack", 20f)), Strengths(("heartattack", 25f)));
            Check("生命徵象：心肌梗塞 20（自己在退）→ 還是危急、算急救（鏈激酶只在這一分鐘有用）", infarct.Critical && infarct.Acute && infarct.OffDuty, infarct.Text);
        }

        private static List<MedicalKnowledge.Remedy> Rows(string affliction, string item) =>
            MedicalKnowledge.RemediesFor(affliction.ToIdentifier()).Where(r => r.Item == item && r.Source == MedicalKnowledge.Source.Table).ToList();

        private static MedicalKnowledge.Remedy Row(string affliction, string item) => Rows(affliction, item).FirstOrDefault();

        private static string RowText(MedicalKnowledge.Remedy r) =>
            r == null ? "沒有條目" : $"from {r.From} upto {r.UpTo} {r.Limb} skill {r.Skill}{(r.Strict ? " strict" : "")} forbids {r.Forbids} given {r.Given} requires {r.Requires}";

        /// <summary>medical.xml's 2.20.5 rows (with Neurotrauma).</summary>
        private static void CoverageTableChecks()
        {
            var lung = Row("pneumothorax", "needle");
            var heart = Row("tamponade", "needle");
            Check("medical.xml：針頭對氣胸 15 起、心包填塞 5 起，醫療 20 strict（失敗會器官損傷、出血）",
                lung != null && heart != null && lung.From == 15f && heart.From == 5f && lung.Strict && heart.Strict && lung.Skill == "medical:20" && lung.Temporary,
                $"{RowText(lung)}｜{RowText(heart)}");
            var pack = Row("bloodloss", "antibloodloss2");
            var saline = Row("bloodloss", "antibloodloss1");
            var ringer = Row("bloodloss", "ringerssolution");
            Check("medical.xml：血袋失血 40 起（Neurotrauma 的其他血袋也是）；補液 30 起、血壓超過 110 不打",
                pack != null && pack.From == 40f && MedicalKnowledge.RemediesFor("bloodloss".ToIdentifier()).Where(r => r.Source == MedicalKnowledge.Source.Neurotrauma).All(r => r.From == 40f) &&
                saline != null && ringer != null && saline.From == 30f && saline.Forbids.Contains("bloodpressure:110") && ringer.Forbids.Contains("bloodpressure:110"),
                $"{RowText(pack)}｜{RowText(saline)}");
            var acid = Row("acidosis", "ringerssolution");
            var alkali = Row("alkalosis", "antibloodloss1");
            Check("medical.xml：酸中毒 30 起打林格氏液、鹼中毒 30 起打食鹽水（藥效還在不再打）",
                acid != null && alkali != null && acid.From == 30f && alkali.From == 30f && Ids(acid.Given).Contains("afringerssolution") && Ids(alkali.Given).Contains("afsaline"),
                $"{RowText(acid)}｜{RowText(alkali)}");
            var clot = Row("heartattack", "streptokinase");
            var reaction = Row("hemotransfusionshock", "streptokinase");
            Check("medical.xml：鏈激酶對心肌梗塞：有中風、內出血 5 以上、出血 20 以上不打；輸血反應只擋中風",
                clot != null && reaction != null && Ids(clot.Forbids).SequenceEqual(new[] { "stroke", "internalbleeding:5", "bleeding:20" }) && reaction.Forbids == "stroke" &&
                Ids(clot.Given).Contains("afstreptokinase"), $"{RowText(clot)}｜{RowText(reaction)}");
            var kidney = Rows("kidneydamage", "thiamine");
            // 2.21.3: organdamage no longer has to be a <Chronic>: 2.21.1 gave it deusizine (medical.xml) and removed the
            // <Chronic> "沒有專用的藥" this check still asked for, so it failed with every row right.
            var organ = Row("organdamage", "thiamine");
            var bone = Row("bonedamage", "thiamine");
            Check("medical.xml：硫胺不治 organdamage，治骨質損傷；腎損傷分 50 以下和 51 以上兩條（50 到 51 不會好）",
                organ == null && bone != null && kidney.Count == 2 &&
                kidney.Any(r => r.UpTo > 49f && r.UpTo < 50f && r.From == 0f) && kidney.Any(r => r.From > 51f && r.From < 52f && r.UpTo == 98f),
                $"organdamage {(organ == null ? "沒有" : "有")}、bonedamage {(bone == null ? "沒有" : "有")}｜{string.Join("｜", kidney.Select(RowText))}");
            var ice = Row("internalbleeding", "gelipack");
            Check("medical.xml：內出血 10 起軀幹冰敷（暫時；iced 還在不再冰；耐久 25 以下不用；不列入整備）",
                ice != null && ice.From == 10f && ice.Limb == "torso" && ice.Temporary && ice.MinCondition == 25f && Ids(ice.Given).Contains("iced") && !ice.Kit, RowText(ice));
            var mannitol = Row("neurotrauma", "mannitol");
            Check("medical.xml：甘露醇腦損傷 40 起（以下自己退，不值得賠心臟和腎臟）", mannitol != null && mannitol.From == 40f, RowText(mannitol));
            var plasti = Rows("burn", "antibleeding2");
            var glue = Row("burn", "antibleeding3");
            var glueBleeding = Row("bleeding", "antibleeding3");
            Check("medical.xml：燒傷：藥膏、Plastiseal 只到 50；50 以上 Plastiseal 要先撐開（手術）；抗生素膠醫療 55 strict，燒傷 50 以上、出血 24 以上才用",
                Row("burn", "ointment")?.UpTo == 50f && plasti.Count == 2 && plasti.Any(r => r.UpTo == 50f && r.Requires.Length == 0) &&
                plasti.Any(r => r.From > 50f && Ids(r.Requires).Contains("retractedskin")) && glue != null && glue.Strict && glue.Skill == "medical:55" &&
                glue.From > 50f && glue.From < 51f && glueBleeding?.Strict == true && glueBleeding.From > 24f && glueBleeding.From < 25f,
                $"{string.Join("｜", plasti.Select(RowText))}｜{RowText(glue)}｜{RowText(glueBleeding)}");
            var fast = Row("increasedheartrate", "aed");
            var flutter = Row("fibrillation", "aed");
            Check("medical.xml：AED 對心搏過速 70 起（只是歸零），心室顫動一有就電", fast != null && flutter != null && fast.From == 70f && flutter.From == 0f, $"{RowText(fast)}｜{RowText(flutter)}");
            var naloxone = Row("opiateoverdose", "antinarc");
            var morphine = Row("traumaticshock", "antidama1");
            Check("medical.xml：納洛酮中毒 30 起；休克 30 起先給止痛（strict、已有鎮靜不給、中毒 10 以上不給、暫時）",
                naloxone != null && naloxone.From == 30f && morphine != null && morphine.From == 30f && morphine.Strict && morphine.Temporary &&
                Ids(morphine.Given).Contains("analgesia") && morphine.Forbids.Contains("opiateoverdose:10") && Row("traumaticshock", "opium")?.Strict == true,
                $"{RowText(naloxone)}｜{RowText(morphine)}");
            // The raw table must retain the exclusion, and neither its declaration nor the row may be offered for care.
            void CheckVeto(string affliction, string item)
            {
                var id = affliction.ToIdentifier();
                var drug = item.ToIdentifier();
                var veto = MedicalKnowledge.Of(id)?.Remedies.FirstOrDefault(r =>
                    r.Item == drug && r.Source == MedicalKnowledge.Source.Table && r.From >= 999f);
                Check($"medical.xml：不算數的宣告（from 999）{item} 對 {affliction}，查得到原始限制且急救不採用",
                    veto != null && !MedicalKnowledge.RemediesFor(id).Any(r => r.Item == drug) &&
                    !Resuscitation.SaversFor(id).Contains(drug) && MedicalKnowledge.NoUse(drug, id, null, null), RowText(veto));
            }
            CheckVeto("aorticrupture", "tourniquet");
            CheckVeto("carotidarterialcut", "tourniquet");
            CheckVeto("infectedwound", "antisepticspray");
            CheckVeto("internaldamage", "tonicliquid");
            Check("medical.xml：主動脈支架要先有氣球",
                Ids(Row("aorticrupture", "medstent")?.Requires ?? "").Contains("balloonedaorta"), RowText(Row("aorticrupture", "medstent")));
            string Note(string id, float strength) => AfflictionPrefab.Prefabs.TryGet(id.ToIdentifier(), out var p) ? MedicalKnowledge.Chronic(p.Instantiate(strength)) : null;
            Check("「還剩」：中風 5 說自己會退、8 說要開顱；腎損傷 60 沒有固定的話（硫胺）", Note("stroke", 5f)?.Contains("退") == true && Note("stroke", 8f)?.Contains("開顱") == true &&
                Note("kidneydamage", 60f) == null, $"{Note("stroke", 5f)}｜{Note("stroke", 8f)}");
        }

        /// <summary>medical.xml's 2.20.5 operations (with Neurotrauma).</summary>
        private static void CoverageOperationChecks()
        {
            var ops = MedicalKnowledge.Operations;
            MedicalKnowledge.OperationRow Op(string id) => ops.FirstOrDefault(o => o.Id == id);
            var inner = Op("internal");
            var stroke = Op("stroke");
            Check("<Operation>：內出血 12 起、清醒的人也去；中風 6 起、頭部、撐開後縫合；動脈算急、清醒的人也去（止血帶不能久留）",
                inner != null && inner.From == 12f && inner.Awake && inner.Urgent && stroke != null && stroke.From == 6f && stroke.Limb == "head" && stroke.Awake &&
                stroke.Steps.Count == 0 && Op("artery")?.Awake == true && Op("artery")?.Urgent == true, $"internal from {inner?.From} awake={inner?.Awake}｜stroke from {stroke?.From} {stroke?.Limb}");
            Check("medical.xml：止血帶動脈出血 1 起就上、只在還沒有止血帶的手腳上（已經有的部位再上沒有作用，也不會用掉）",
                Row("arterialcut", "tourniquet")?.From == 1f && Ids(Row("arterialcut", "tourniquet")?.Given ?? "").Contains("tourniqueted"), RowText(Row("arterialcut", "tourniquet")));
            var burn = Op("burn");
            var wound = Op("deepwound");
            Check("<Operation>：燒傷 50 以上在那個部位用 Plastiseal；內傷 50 起用鑷子清到 45 以下（最多 10 次）",
                burn != null && burn.From > 50f && burn.Limb == "own" && burn.Steps.Count == 1 && burn.Steps[0].Item == "antibleeding2" &&
                wound != null && wound.From == 50f && wound.Steps.Count == 1 && wound.Steps[0].Item == "tweezers" && wound.Steps[0].Until == 45f && wound.Steps[0].Repeat == 10,
                $"burn from {burn?.From}｜deepwound until {wound?.Steps.FirstOrDefault()?.Until}");
            bool Operated(string id, float strength) => AfflictionPrefab.Prefabs.TryGet(id.ToIdentifier(), out var p) && MedicalKnowledge.Operated(p.Instantiate(strength));
            Check("有術式的病症：內出血 12（11 不算）、主動脈破裂 1、氣胸 15、中風 6（5 不算）、燒傷 51（50 不算）",
                Operated("internalbleeding", 12f) && !Operated("internalbleeding", 11f) && Operated("aorticrupture", 1f) && Operated("pneumothorax", 15f) &&
                Operated("stroke", 6f) && !Operated("stroke", 5f) && Operated("burn", 51f) && !Operated("burn", 50f));
            Surgery.OpPlan Plan(params Surgery.Finding[] f) => Surgery.PlanFor(f, ops, _ => false, null);
            var head = Plan(F("stroke", 10f), F("burn", 60f, LimbType.Head));
            Check("計畫：中風 10 加頭部燒傷 60 → 頭只開一次，先中風再燒傷；中風 5、燒傷 50 → 不開",
                head.Limbs.Count == 1 && head.Limbs[0].Limb == LimbType.Head && head.Limbs[0].Ops.Select(o => o.Id).SequenceEqual(new[] { "stroke", "burn" }) && head.Urgent &&
                Plan(F("stroke", 5f), F("burn", 50f, LimbType.Head)).Empty, PlanText(head));
            var leg = Plan(F("fracturedextremity", 60f, LimbType.LeftThigh));
            var cast = Plan(F("fracturedextremity", 60f, LimbType.LeftThigh), F("plastercast", 100f, LimbType.LeftLeg));
            var other = Plan(F("fracturedextremity", 60f, LimbType.LeftThigh), F("plastercast", 100f, LimbType.RightArm));
            Check("計畫：左腳骨折 → 左腳鑽骨、骨內固定；左腳已經上石膏 → 不開；石膏在右手不影響左腳",
                leg.Limbs.Count == 1 && leg.Limbs[0].Limb == LimbType.LeftLeg && leg.Limbs[0].Ops[0].Id == "limb" &&
                leg.Limbs[0].Ops[0].Steps.Select(s => s.Item.Value).SequenceEqual(new[] { "surgicaldrill", "osteosynthesisimplants" }) && cast.Empty && other.Limbs.Count == 1,
                $"{PlanText(leg)}｜{PlanText(cast)}｜{PlanText(other)}");
            var opened = Plan(F("fracturedextremity", 20f, LimbType.LeftThigh), F("plastercast", 100f, LimbType.LeftLeg), F("internaldamage", 60f, LimbType.LeftThigh));
            Check("計畫：左腳上了石膏又有內傷 60 → 清創要切開左腳、手術刀會拆掉石膏，所以同一次也打骨釘（先清創 rank 12，再骨內固定 rank 13）",
                opened.Limbs.Count == 1 && opened.Limbs[0].Limb == LimbType.LeftLeg && opened.Limbs[0].Ops.Select(o => o.Id).SequenceEqual(new[] { "deepwound", "limb" }), PlanText(opened));
            var limbs = Plan(F("internaldamage", 70f, LimbType.LeftThigh), F("burn", 80f, LimbType.RightArm));
            Check("計畫：左腳內傷 70、右手燒傷 80 → 各開各的部位（先燒傷，rank 11；再清創，rank 12）",
                limbs.Limbs.Count == 2 && limbs.Limbs[0].Limb == LimbType.RightArm && limbs.Limbs[1].Limb == LimbType.LeftLeg && !limbs.Urgent, PlanText(limbs));
        }
    }
}
