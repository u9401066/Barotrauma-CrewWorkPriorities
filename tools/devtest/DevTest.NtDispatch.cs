using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Medical dispatch regression for an isolated Neurotrauma server. All changes last one frame.</summary>
    internal static partial class DevTest
    {
        /// <summary>Exercise the Treat cost and board cells with a conscious respiratory arrest, then test follow-up exclusion.</summary>
        internal static void NtDispatchChecks()
        {
            if (!WorkBoard.IsOn(WorkKind.Treat) || !NtBridge.Present || !Triage.VitalsActive ||
                !Fixes.CareArrestFirst.On || WorldState.Intruders.Count != 0)
            {
                Log("情境 ntdispatch：略過，需要 NT、生命徵象、優先搶救、救治工作板，且無敵人登船", Color.Orange);
                return;
            }
            var bots = ManagedBots().Where(c => c.IsHuman && !c.Removed && !c.IsDead && !c.GodMode && !c.IsIncapacitated &&
                c.CharacterHealth != null && !c.CharacterHealth.Unkillable && !Triage.Held(c) && !Triage.Serious(c)).ToList();
            var medic = bots.Where(c => c.IsMedic).OrderByDescending(c => c.GetSkillLevel(Tags.MedicalSkill)).FirstOrDefault();
            var helper = bots.Where(c => !WorldState.IsCaregiver(c) && Config.GetProfile(c)?.FirstAid == true &&
                c.GetSkillLevel(Tags.MedicalSkill) < 40f).OrderBy(c => c.GetSkillLevel(Tags.MedicalSkill)).FirstOrDefault();
            var p = bots.FirstOrDefault(c => c != medic && c != helper && CarePlan.Of(c) == null &&
                !WorkFeed.TryGet(Patients.TreatKey(c), out _) && Leases.Holder(Patients.TreatKey(c)) == null &&
                CarePlan.PrimaryCare(c) == null && !Resuscitation.Ventilated(c));
            if (medic == null || helper == null || p == null || medic.GetSkillLevel(Tags.MedicalSkill) <= helper.GetSkillLevel(Tags.MedicalSkill))
            {
                Log("情境 ntdispatch：略過，需要醫官、醫療低於 40 的急救助手和一位尚未派工的健康船員", Color.Orange);
                return;
            }

            pass = fail = 0;
            bool mode = Patients.CaregiversBySkill;
            var touched = new Dictionary<Affliction, float>();
            var key = Patients.TreatKey(p);
            var w = Weights.Default;
            try
            {
                Patients.CaregiversBySkill = false;
                bool profile = Patients.MayTreatAtAll(medic, true) && Patients.MayTreatAtAll(helper, true);
                Patients.CaregiversBySkill = true;
                Check("依設定或依技能派工，都保留醫官與急救助手救人的資格",
                    profile && Patients.MayTreatAtAll(medic, true) && Patients.MayTreatAtAll(helper, true));
                Patients.CaregiversBySkill = mode;
                float near = Patients.ApproachSeconds(helper, helper.CurrentHull, helper.WorldPosition, true, out _);
                float far = Patients.ApproachSeconds(helper, helper.CurrentHull, helper.WorldPosition + Vector2.UnitX * (Patients.HandoffRange * 2f), true, out _);
                Check("同艙移近病人會縮短抵達時間，已在身旁不用再走", near == 0f && far > near && float.IsFinite(far), $"{near:0.00} / {far:0.00}");

                float baseline = Patients.TreatmentSeconds(helper, p, true, 0f);
                Afflict(p, "respiratoryarrest", 100f, touched);
                Afflict(p, "hypoxemia", 75f, touched);
                Triage.Forget(p);
                Check("病人清醒、呼吸停止、需要救援，尚不需要 CPR", !p.IsIncapacitated && Triage.VitalsOf(p).Arrest && !Resuscitation.NeedsCpr(p));
                float assist = Patients.TreatmentSeconds(helper, p, true, 0f);
                float doctor = Patients.TreatmentSeconds(medic, p, true, 0f);
                Check("未通氣的呼吸停止才需要估算主救交接，普通處置不受影響",
                    assist > baseline && assist <= w.WorkTreat && Patients.TreatmentSeconds(helper, p, false, 0f) == baseline,
                    $"{helper.Name} {helper.GetSkillLevel(Tags.MedicalSkill):0}，{assist:0.00} 秒");

                var stake = Patients.StakeOf(p, true, Triage.Of(p), 400f, out float clock);
                var offer = new WorkOffer(key, "救治", "ntdispatch", 400f, clock, p.CurrentHull.ID, WorkClass.Life, WorkNeeds.BothHands, stake: stake);
                var cells = new List<CellTerms>();
                Appraisal Cost(float seconds) => new Appraisal(seconds, false, 0f, default, 0f, 0f);
                ClearingHouse.CellsOf(offer, stake, new[] { Cost(assist), Cost(doctor) }, false, w, cells);
                Check("同距離由醫療技能較高者主救", cells[1].Total > cells[0].Total, $"{helper.Name} {cells[0].Total:0.000} / {medic.Name} {cells[1].Total:0.000}");
                float late = Patients.TreatmentSeconds(medic, p, true, w.WorkTreat + 1f);
                ClearingHouse.CellsOf(offer, stake, new[] { Cost(assist), Cost(late) }, false, w, cells);
                Check("醫官太遠時可由近處助手直接接手", cells[0].Total > cells[1].Total && float.IsFinite(cells[0].Total));
                Afflict(p, "artificialventilation", 1f, touched);
                Triage.Forget(p);
                Check("呼吸器已保護病人，助手不再多算交接時間", Resuscitation.Ventilated(p) && Patients.TreatmentSeconds(helper, p, true, 0f) == baseline);
                Restore(touched, p);

                NtHandoff(medic, helper, p, offer);
                NtIncisionPulse(medic, helper, p, touched);
                NtCondensedDose(helper, p, touched);
                WorkFeed.Publish(offer);
                var help = Resuscitation.HelpKey(p);
                if (!WorkFeed.TryGet(help, out var previous) || !previous.IsLive)
                {
                    try
                    {
                        WorkFeed.Publish(new WorkOffer(help, "ntdispatch-runner", "ntdispatch", 400f, clock, p.CurrentHull.ID, WorkClass.Life));
                        string board = BoardConsole.Command("emergency");
                        Check("同一傷患的主救與送藥只列在同一組", board.Contains($"#{p.ID} {p.Name}") &&
                            board.Contains("ntdispatch-runner") && board.IndexOf($"#{p.ID} ") == board.LastIndexOf($"#{p.ID} "));
                    }
                    finally { WorkFeed.Resolve(help, WorkOutcome.Gone); }
                }
                Check("同一人已有急救工作時不再派延後複診", CarePlan.PrimaryCare(p) != null);
                WorkFeed.Resolve(key, WorkOutcome.Gone);
                Check("急救工作解除後複診可恢復", CarePlan.PrimaryCare(p) == null);
                Check("送藥任務取消後不會留在急救板上", !BoardConsole.Command("emergency").Contains("ntdispatch-runner"));
            }
            catch (Exception e) { Check("ntdispatch 例外", false, e.ToString()); }
            finally
            {
                Patients.CaregiversBySkill = mode;
                WorkFeed.Resolve(key, WorkOutcome.Gone);
                Restore(touched, p);
            }
            Log($"情境 ntdispatch 結果：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
        }

        /// <summary>Follow the active override, without administering the drug or changing any settings.</summary>
        private static void NtCondensedDose(Character helper, Character p, Dictionary<Affliction, float> touched)
        {
            var item = "scp_condenseddeusizine".ToIdentifier();
            var entry = MedicalKnowledge.Of("hypoxemia".ToIdentifier())?.Remedies.FirstOrDefault(r =>
                r.Item == item && r.Source == MedicalKnowledge.Source.Table);
            // Patch 2.1.1 also replaces surgerykit. Compare the same syringe against the actual winning package.
            var owner = ItemPrefab.Prefabs.TryGet(item, out var prefab)
                ? Mods.All.FirstOrDefault(m => m.Package == prefab.ContentPackage) : null;
            bool patched = owner?.Id == "3857459586";
            bool active = Mods.Of("enhancedarmaments")?.On == true && Fixes.CareDeusizine.On && patched;
            bool otherOwner = Mods.All.Any(m => m != owner && !string.IsNullOrEmpty(m.Id) && Mods.OwnsItem(m.Id, item));
            Check("只在 EA 的 NTCS 覆寫實際生效時限制濃縮神效劑",
                active == (entry != null) && patched == Mods.OwnsItem("3857459586", item) && !otherOwner, owner?.Name ?? "無");
            if (!active || entry == null) { return; }
            Check("濃縮神效劑限醫療 75 的照護者，助手不能代打",
                entry.MedicOnly && entry.Strict && entry.Skill == "medical:75" && !MedicalKnowledge.CouldUse(entry, helper));
            try
            {
                Afflict(p, "bloodpressure", 95f, touched);
                var lack = Afflict(p, "hypoxemia", 27f, touched);
                MedicalKnowledge.NotYet(item, lack, p.CharacterHealth, out bool mild);
                Afflict(p, "hypoxemia", 40f, touched);
                MedicalKnowledge.NotYet(item, lack, p.CharacterHealth, out bool severe);
                Afflict(p, "bloodpressure", 111f, touched);
                MedicalKnowledge.NotYet(item, lack, p.CharacterHealth, out bool high);
                Check("缺氧血症 27 不催藥、40 可評估、血壓超過 110 禁用", mild && !severe && high);
            }
            finally { Restore(touched, p); }
        }

        /// <summary>Check the injury log filter without damaging the patient or changing friendly fire counters.</summary>
        private static void NtIncisionPulse(Character medic, Character other, Character p, Dictionary<Affliction, float> touched)
        {
            var cut = Afflict(p, "surgeryincision", 10f, touched);
            if (cut == null) { Check("可建立手術切口", false); return; }
            var original = cut.Source;
            try
            {
                cut.Source = medic;
                var stun = AfflictionPrefab.Prefabs["stun".ToIdentifier()].Instantiate(1f);
                var pulse = new[] { stun };
                Check("切口的被動暈眩不計入誤傷", InjuryLog.IncisionPulse(p, medic, false, 0f, pulse));
                Check("他人、武器、實際傷害或混合效果仍要記錄",
                    !InjuryLog.IncisionPulse(p, other, false, 0f, pulse) && !InjuryLog.IncisionPulse(p, medic, true, 0f, pulse) &&
                    !InjuryLog.IncisionPulse(p, medic, false, 1f, pulse) && !InjuryLog.IncisionPulse(p, medic, false, 0f, new[] { stun, cut }));
                cut.Strength = 0f;
                Check("縫合後相同暈眩仍要記錄", !InjuryLog.IncisionPulse(p, medic, false, 0f, pulse));
            }
            finally { cut.Source = original; Restore(touched, p); }
        }

        /// <summary>Exercise the actual operation objective and both offer readers without ticking the AI or applying a dose.</summary>
        private static void NtHandoff(Character medic, Character other, Character p, WorkOffer offer)
        {
            var manager = ((HumanAIController)medic.AIController).ObjectiveManager;
            var op = new Surgery.Op { Patient = p, Surgeon = medic, Plan = new Surgery.OpPlan(), LastActed = GameClock.Now };
            op.Objective = new AIObjectiveOperate(medic, manager, op);
            var otherOffer = new WorkOffer(Patients.TreatKey(other), "救治", "ntdispatch", 400f, 1f, 0, WorkClass.Life);
            var runner = new WorkOffer(Resuscitation.HelpKey(p), "送藥", "ntdispatch", 400f, 1f, 0, WorkClass.Life);
            var lease = new BoardLease { Key = offer.Key, Bot = medic, Live = true };
            Check("有效主救可以接手，不能照顧另一個目標", OpenWork.LeaseDoes(lease, offer) && !OpenWork.LeaseDoes(lease, otherOffer));
            lease.Live = false;
            Check("失效主救不能壓掉空窗警報", !OpenWork.LeaseDoes(lease, offer));
            Surgery.WithTestOperation(op, () =>
            {
                Check("手術已排隊但尚未接手仍須求援", Casualty.Bedside(p) == null);
                manager.Objectives.Add(op.Objective);
                Check("主救放手後手術接手，同一病人的事故、人手和時鐘都認得醫官",
                    Casualty.Bedside(p) == medic && OpenWork.Carrier(offer)?.Contains(medic.Name) == true && Outcomes.CarriesOffer(offer));
                Check("手術不能算成另一名病人的救治或同一人的送藥",
                    OpenWork.TreatmentHand(otherOffer) != medic && OpenWork.TreatmentHand(runner) == null);
                op.FetchId = "scalpel".ToIdentifier();
                Check("醫官離開取工具仍須求援", OpenWork.TreatmentHand(offer) == null);
                op.FetchId = null;
                op.Closer = other;
                Check("已更換收刀者時原醫官的舊動作不算接手", Casualty.Bedside(p) == null);
                manager.Objectives.Remove(op.Objective);
                var closer = ((HumanAIController)other.AIController).ObjectiveManager;
                op.Objective = new AIObjectiveOperate(other, closer, op);
                closer.Objectives.Add(op.Objective);
                Check("收刀者實際接手後改由他負責", Casualty.Bedside(p) == other && OpenWork.TreatmentHand(offer) == other);
                op.Finished = true;
                Check("收刀完成後沒有新照護者就不能沿用舊手術", Casualty.Bedside(p) == null && OpenWork.TreatmentHand(offer) == null);
            });
        }
    }

    internal static partial class Surgery
    {
        /// <summary>Install one operation for this frame. Never replace a real operation or let the test objective run.</summary>
        internal static void WithTestOperation(Op op, Action inspect)
        {
            ops.Add(op.Patient, op);
            try { inspect(); }
            finally
            {
                ops.Remove(op.Patient);
                ((HumanAIController)op.Objective.character.AIController).ObjectiveManager.Objectives.Remove(op.Objective);
            }
        }
    }
}
