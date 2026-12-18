using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The treatment beds' self-test, part 2: the hooks on vanilla's rescue really take the rescues first aid makes
    /// (built by vanilla's own RescueAll loop, whose children have no SourceObjective: in live run 132 no transfer ever
    /// started because of that), what counts as being about a patient for the drag guard, why nobody is taken to a bed
    /// (every "no" has a reason for the log), and how long a medic treats in place before the drag.
    /// </summary>
    internal static partial class DevTest
    {
        private static void BedHookSelfTest()
        {
            var bots = ManagedBots().Where(c => !c.IsDead && c.CharacterHealth != null).ToList();
            var medic = bots.FirstOrDefault(c => WorldState.IsCaregiver(c)) ?? bots.FirstOrDefault();
            var patient = bots.FirstOrDefault(c => c != medic);
            if (medic?.AIController is not HumanAIController ai || patient == null) { Log("略過病床掛鉤的檢查：要兩個 bot", Color.Orange); return; }
            var manager = ai.ObjectiveManager;
            // Vanilla's own loop, as first aid runs it: its children get no SourceObjective.
            var all = new AIObjectiveRescueAll(medic, manager);
            all.Targets.Add(patient);
            all.CreateObjectives();
            var child = all.SubObjectives.OfType<AIObjectiveRescue>().FirstOrDefault(r => r.Target == patient);
            Check("原版急救（RescueAll 迴圈）建立的 rescue：SourceObjective 是空的，病床的掛鉤照樣接手（拖去病床、救治先不算完成）",
                child != null && child.SourceObjective == null && Surgery.FirstAidRescue(child) && Surgery.Steers(child),
                child == null ? "沒有建立 rescue" : $"SourceObjective={child.SourceObjective?.Identifier.Value ?? "null"}");
            var parent = new AIObjectiveGoTo(patient, medic, manager);
            var other = new AIObjectiveRescue(medic, patient, manager);
            parent.AddSubObjective(other);
            Check("別的目標加的 rescue（例如陪同出艙的）：病床的掛鉤不管", !Surgery.FirstAidRescue(other) && !Surgery.Steers(other), other.SourceObjective?.Identifier.Value ?? "null");
            var self = new AIObjectiveRescue(medic, medic, manager);
            Check("替自己治療的 rescue：病床的掛鉤不管", !Surgery.Steers(self));
            // The drag guard: what has to do with the patient (else a holder doing something else lets go).
            var toBed = new AIObjectiveToBed(medic, manager, patient, null, 0f, keepHold: false);
            Check("拖行守衛：急救、送病床都算和病人有關；去別處（GoTo）、別人的急救不算",
                Surgery.About(child ?? other, patient) && Surgery.About(other, patient) && Surgery.About(toBed, patient) &&
                !Surgery.About(parent, patient) && !Surgery.About(new AIObjectiveRescue(medic, medic, manager), patient));
            if (patient.CurrentHull != null)
            {
                var stretcher = new AIObjectiveToBed(medic, manager, patient, patient.CurrentHull, 0f);
                Check("拖行守衛：擔架（送病床的房間模式）也算和病人有關", Surgery.About(stretcher, patient) && stretcher.Mode == AIObjectiveToBed.Modes.Room);
            }
        }

        /// <summary>On a downed bot (paralysis on): every "no" has a reason, and the in-place treatment before a surgery drag ends.</summary>
        private static void BedReasonChecks(Character p, Dictionary<Affliction, float> t, IReadOnlyList<Surgery.Station> stations)
        {
            Surgery.DecideNow();
            if (Surgery.NeedOf(p, null, true, true) is Surgery.Need had) { Log($"略過「沒有要用病床的傷也寫原因」：{p.Name} 本來就有（{had.Why}）", Color.Orange); }
            else
            {
                var d = Surgery.Decide(p, null, true, out var plan);
                Check("倒下但沒有要用病床的傷：不送，也寫出原因（不再沒有任何紀錄）", d == Surgery.Decision.None && !string.IsNullOrEmpty(plan?.Why), $"{d}：{plan?.Why ?? "沒有原因"}");
            }
            if (Afflict(p, "respiratoryarrest", 100f, t) != null && Afflict(p, "cardiacarrest", 50f, t) != null)
            {
                Surgery.DecideNow();
                string why = Surgery.NoNeed(p, true);
                Check("呼吸停止加心跳停止：原因寫「床幫不上」（心跳停止排除了通氣那一列）", why.Contains("床幫不上") || !Surgery.Settings.Ventilate, why);
                Afflict(p, "cardiacarrest", 0f, t);
                Afflict(p, "respiratoryarrest", 0f, t);
            }
            var medic = ManagedBots().FirstOrDefault(c => c != p && WorldState.IsCaregiver(c) && !c.IsIncapacitated && !c.IsDead);
            if (medic == null || stations.Count == 0 || Afflict(p, "fracturedribs", 60f, t) == null)
            {
                Log("略過「就地處置有時限」：沒有醫官、病床或肋骨骨折", Color.Orange);
                return;
            }
            try
            {
                bool atHand = Surgery.AtHand(p, medic);
                if (!atHand) { Log($"略過「就地處置有時限」：{medic.Name} 身上沒有能給 {p.Name} 的東西（要去拿的不算：拿了會帶到病床）", Color.Orange); return; }
                Surgery.DecideNow();
                Surgery.SetTreatingFirst(p, Timing.TotalTime);
                var first = Surgery.Decide(p, medic, true, out var pf);
                if (first == Surgery.Decision.InPlace && pf?.Why != Surgery.TreatFirstNote)
                {
                    Log($"略過「就地處置有時限」：送病床前還有別的原因（{pf?.Why}）", Color.Orange);
                    return;
                }
                Check($"肋骨骨折、{medic.Name} 身上有能用的：先就地處置", first == Surgery.Decision.InPlace && pf?.Why == Surgery.TreatFirstNote, $"{first}：{pf?.Why}");
                Surgery.SetTreatingFirst(p, Timing.TotalTime - Surgery.TreatFirstFor - 1.0);
                var later = Surgery.Decide(p, medic, true, out var pl);
                Check($"就地處置 {Surgery.TreatFirstFor:0} 秒後：不再等，送病床（之後在床邊繼續處置）", later == Surgery.Decision.Go, $"{later}：{pl?.Why}");
            }
            finally
            {
                Surgery.SetTreatingFirst(p, double.NaN);
                Afflict(p, "fracturedribs", 0f, t);
                Surgery.DecideNow();
            }
        }
    }
}
