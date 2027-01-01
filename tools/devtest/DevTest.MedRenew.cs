using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.10.1: the medrules steps for a hold that wears off (Neurotrauma's chest needle) and the renewal's lower start
    /// (split from DevTest.MedRules.cs at review round 7). Asked as that file's steps are: set, ask, check, put back.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Exactly one active table row per condition. Renewal uses a strength limit instead of the
        /// unconditional given marker. Check both sides with the same predicate used by treatment.
        /// </summary>
        private static void NeedleGuardSelfTest()
        {
            bool renew = Fixes.CareNeedleRenew.On;
            foreach (string condition in new[] { "pneumothorax", "tamponade" })
            {
                var rows = MedicalKnowledge.RemediesFor(condition.ToIdentifier())
                    .Where(r => r.Item == "needle" && r.Source == MedicalKnowledge.Source.Table).ToList();
                var row = rows.FirstOrDefault();
                bool valid = rows.Count == 1 && row.Temporary && Ids(row.Forbids).Contains("retractedskin");
                if (valid && renew)
                {
                    bool Blocked(float marker) => Ids(row.Forbids).Any(part =>
                        MedicalKnowledge.ForbidHolds(part, id => id == "needlec" ? marker : 0f));
                    valid = !Ids(row.Given).Any() && Ids(row.Forbids).Contains("needlec:30") &&
                        Triage.RenewBelow == 30f && Blocked(100f) && Blocked(31f) && !Blocked(29f) && !Blocked(0f);
                }
                else if (valid)
                {
                    valid = Ids(row.Given).Contains("needlec") && Triage.RenewBelow == 0f &&
                        !MedicalKnowledge.ForbidIds(row.Forbids).Contains("needlec".ToIdentifier());
                }
                Check($"medical.xml：needle 治 {condition}，{(renew ? "needlec 仍高時不重插，快失效時才允許換針" : "有 needlec 時算已用過、不再用")}",
                    valid, $"條目 {rows.Count}，given={row?.Given}，forbids={row?.Forbids}");
            }
        }

        /// <summary>
        /// 2.22.10.1 review round 7 (correct-r7-1, medical-r7-1): the renewal's 2 lower start is only for a hold marker
        /// (needlec). Saline and Ringer's forbid bloodpressure:110, which is above 0 on every living patient: at blood loss 29
        /// with blood pressure 100 neither is given (their from is 30, with every switch on or off).
        /// </summary>
        private static void SwingRules(Character p, Character u, Dictionary<Affliction, float> t)
        {
            if (Afflict(p, "bloodloss", 29f, t) == null || Afflict(p, "bloodpressure", 100f, t) == null) { return; }
            Afflict(p, "afsaline", 0f, t);
            Afflict(p, "afringerssolution", 0f, t);
            var fluids = Ask(p, u, null);
            Check("失血 29、血壓 100：還不到 30，食鹽水、林格氏液都不給（血壓不是換針的標記）",
                !Offers(fluids, "antibloodloss1") && !Offers(fluids, "ringerssolution"), Offered(fluids));
        }

        /// <summary>
        /// 2.22.10.1 review round 5 (medical-r5-1, play 12-21): a needle that may be renewed (needlec 25) holding a tamponade at
        /// 7, below vanilla's treatment threshold, at full vitality: vanilla says "no target" without calling it minor; with
        /// &lt;CareFixes wearoff&gt; on the first-aid check takes the renewal on (with it off: vanilla's no). Asked only where the
        /// gates after the rules let this user go (the needle at hand, the Treat lease), so the answer is the rule's own.
        /// Review round 8 (medical-r8-2): the gates ask for the needle's score, the very thing under test, so the needle's own
        /// checks (<see cref="RenewOffered"/>, <see cref="RenewLowStep"/>) run first and whatever the gates say.
        /// </summary>
        private static void RenewTarget(Character p, Character u, Dictionary<Affliction, float> t)
        {
            Afflict(p, "pneumothorax", 0f, t);
            Afflict(p, "needlec", 25f, t);
            if (Afflict(p, "tamponade", 7f, t) == null || u.AIController is not HumanAIController ai) { return; }
            p.CharacterHealth.CalculateVitality();
            Triage.Forget(p);
            bool renew = Triage.WearingOff(p);
            RenewOffered(p, u, 7f);
            if (!AIObjectiveRescueAll.IsValidTargetForAI(p, ai, false) || (renew && !(RescueGate.Allows(u, p) && FirstAidRules.MayGo(u, p))))
            {
                Log($"略過換針目標的檢查：{u.Name} 現在不能去處理 {p.Name}（急救閘門、工作板或 vanilla 的目標條件）", Color.Orange);
            }
            else
            {
                bool target = false, minor = false;
                FirstAidRules.RescueTargetPostfix(p, u, ref minor, false, ref target, __runOriginal: true);
                RescueGate.ClearWait(u, p);
                Check($"針快退了（心包填塞 7、needlec 25，生命值滿，vanilla 說不是急救目標）：{(renew ? "CWP 還是當急救目標，去換針" : "<CareFixes wearoff> 關著，照 vanilla")}",
                    target == renew && !minor, $"要換針={renew} 目標={target} 輕傷={minor}");
            }
            RenewLowStep(p, u, t);
        }

        /// <summary>
        /// Review round 8 (medical-r8-1): Neurotrauma's needle declares needlec −100, so with the old needle in (needlec 25)
        /// vanilla scored it about −2500 and nothing ever offered the renewal. With &lt;CareFixes needlerenew&gt; and
        /// &lt;CareFixes wearoff&gt; on (and the skill for it) the needle is offered for the held tamponade at
        /// <paramref name="tamponade"/>; off: not while the needle is in, as in 2.22.10.
        /// </summary>
        private static void RenewOffered(Character p, Character u, float tamponade)
        {
            var torso = p.AnimController.GetLimb(LimbType.Torso);
            if (torso == null) { return; }
            var row = MedicalKnowledge.RemediesFor("tamponade".ToIdentifier()).FirstOrDefault(r => r.Item == "needle" && r.Source == MedicalKnowledge.Source.Table);
            bool expect = Fixes.CareNeedleRenew.On && Fixes.CareWearOff.On && row != null && MedicalKnowledge.Skilled(row, u);
            var offered = Ask(p, u, torso);
            Check($"針還在（needlec 25、心包填塞 {tamponade:0.#}）：{(expect ? "給換針（needlec 的 −100 不算）" : "不給（needlerenew 或 wearoff 關著，或技能不到）")}",
                Offers(offered, "needle") == expect, Offered(offered));
        }

        /// <summary>
        /// 2.22.10.1 review round 6 (medical-r6-1): Neurotrauma swings a held tamponade around 5 (4.3/6.3); on the low step
        /// (4.3, needlec 25) the renewal is still offered (with &lt;CareFixes needlerenew&gt; on and the skill for it; off: the
        /// old row, never while the needle is in). Review round 7 (medical-r7-1): and &lt;CareFixes wearoff&gt; on (off: the
        /// row's own from 5, as in 2.22.10).
        /// </summary>
        private static void RenewLowStep(Character p, Character u, Dictionary<Affliction, float> t)
        {
            if (Afflict(p, "tamponade", 4.3f, t) != null) { RenewOffered(p, u, 4.3f); }
        }
    }
}
