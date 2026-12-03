using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The bandage parts of "medrules" (with DevTest.MedSteps.cs): broken ribs bandaged on the torso once, and not at all
    /// with a bandage on any limb (Neurotrauma looks at the whole body); a dirty bandage replaced only where a wound or an
    /// infection is (every bandage gets dirty: else one was used up every few minutes), never cut off with a cast or a
    /// tourniquet, and the shears and the knife only by who passes their check; a bot CWP doesn't manage keeping the
    /// same conditions; and what only a crewmate carries isn't something a step is done for.
    /// </summary>
    internal static partial class DevTest
    {
        private static void BoneAndDirtSteps(Character p, Character u, Dictionary<Affliction, float> t)
        {
            SetMedical(u, 50f, p);
            var torso = p.AnimController.GetLimb(LimbType.Torso);
            if (Afflict(p, "fracturedribs", 40f, t) != null && torso != null)
            {
                var offered = Ask(p, u, torso);
                bool before = Offers(offered, "antibleeding1");
                Afflict(p, "bandaged", 50f, t, LimbType.LeftArm);
                var elsewhere = Ask(p, u, torso);
                Check("肋骨骨折：軀幹先包繃帶（擋住氣胸）；左手已經有繃帶就不再包（Neurotrauma 看全身）", before && !Offers(elsewhere, "antibleeding1"),
                    $"之前{(before ? "有" : "沒有")}繃帶｜左手有繃帶後{Offered(elsewhere)}");
                Afflict(p, "bandaged", 0f, t, LimbType.LeftArm);
                Afflict(p, "bandaged", 50f, t, LimbType.Torso);
                offered = Ask(p, u, torso);
                Check("肋骨骨折：軀幹包了就不再包", !Offers(offered, "antibleeding1"), Offered(offered));
                Restore(t, p);
            }
            DirtSteps(p, u, t);
            Restore(t, p);
            var cast = Afflict(p, "plastercast", 100f, t, LimbType.RightArm);
            Afflict(p, "fracturedextremity", 20f, t, LimbType.RightArm);
            var dirty = Afflict(p, "bandageddirty", 30f, t, LimbType.RightArm);
            // An infected wound under it: the dirty bandage makes it worse there.
            Afflict(p, "infectedwound", 20f, t, LimbType.RightArm);
            if (cast == null || dirty == null || !ItemPrefab.Prefabs.ContainsKey("traumashears".ToIdentifier())) { return; }
            var right = p.CharacterHealth.GetAfflictionLimb(dirty);
            var onCast = Ask(p, u, right);
            Check("右手有石膏、髒繃帶和感染：換新繃帶，不用創傷剪（會連石膏一起剪掉）", Offers(onCast, "antibleeding1") && !Offers(onCast, "traumashears"), Offered(onCast));
            Afflict(p, "plastercast", 0f, t, LimbType.RightArm);
            if (Afflict(p, "tourniqueted", 100f, t, LimbType.RightArm) != null)
            {
                var onTourniquet = Ask(p, u, right);
                Check("右手有止血帶和髒繃帶：不用創傷剪、潛水刀（會割掉止血帶）", !Offers(onTourniquet, "traumashears") && !Offers(onTourniquet, "divingknife"), Offered(onTourniquet));
            }
        }

        /// <summary>A dirty bandage on a clean limb is left alone; on a wound it is replaced, cut only by who passes the check.</summary>
        private static void DirtSteps(Character p, Character u, Dictionary<Affliction, float> t)
        {
            bool clean = !MedicalKnowledge.NeedsCare(p);
            var dirty = Afflict(p, "bandageddirty", 30f, t, LimbType.LeftLeg);
            if (dirty == null) { return; }
            var leg = p.CharacterHealth.GetAfflictionLimb(dirty);
            // What the dirty-bandage entries look for (ifany): the patient may have a wound there already.
            var wounds = MedicalKnowledge.RemediesFor(dirty.Identifier).SelectMany(r => Ids(r.IfAny)).ToHashSet();
            var there = p.CharacterHealth.GetAllAfflictions().FirstOrDefault(a => a.Strength > 0f && wounds.Contains(a.Identifier.Value) &&
                p.CharacterHealth.GetAfflictionLimb(a)?.HealthIndex == leg?.HealthIndex);
            if (there != null)
            {
                Log($"略過「沒有傷口的髒繃帶」：{p.Name} 左腳已經有 {there.Identifier} {there.Strength:0}", Color.Orange);
                return;
            }
            var offered = Ask(p, u, leg);
            Check("左腳髒繃帶、沒有傷口：不換、不剪（沒傷口時髒繃帶沒有害處，以前每幾分鐘換一卷）",
                !Offers(offered, "antibleeding1") && !Offers(offered, "traumashears") && !Offers(offered, "divingknife"), Offered(offered));
            if (clean) { Check("沒有傷口的髒繃帶：醫官不會為它過來（NeedsCare）", !MedicalKnowledge.NeedsCare(p)); }
            string left = MedicalKnowledge.Leftovers(p, u) ?? "";
            Check("沒有傷口的髒繃帶：「還剩」不提", !Mentions(left, dirty), left);
            if (Afflict(p, "lacerations", 20f, t, LimbType.LeftLeg) == null) { return; }
            offered = Ask(p, u, leg);
            Check("左腳髒繃帶加割傷：換新繃帶", Offers(offered, "antibleeding1"), Offered(offered));
            if (!ItemPrefab.Prefabs.ContainsKey("traumashears".ToIdentifier())) { return; }
            // Neurotrauma's checks: shears medical 10, knife 30, a chance of skill/required; failing cuts the patient.
            foreach (float level in new[] { 5f, 20f })
            {
                float have = SetMedical(u, level, p);
                offered = Ask(p, u, leg);
                if (have < 10f) { Check($"醫療 {have:0}：不用創傷剪、潛水刀（檢定失敗會割傷），用新繃帶", !Offers(offered, "traumashears") && !Offers(offered, "divingknife") && Offers(offered, "antibleeding1"), Offered(offered)); }
                else if (have < 30f) { Check($"醫療 {have:0}：創傷剪可以（要 10），潛水刀不行（要 30）", Offers(offered, "traumashears") && !Offers(offered, "divingknife"), Offered(offered)); }
            }
            SetMedical(u, 50f, p);
        }

        /// <summary>
        /// A bot CWP doesn't manage (another team's) keeps medical.xml's conditions too (they are on every affliction's
        /// list); and an item only a crewmate carries is no reason for a step.
        /// </summary>
        private static void OtherBotSteps(Character p, Character u, Dictionary<Affliction, float> t)
        {
            var dislocation = Afflict(p, "dislocation", 60f, t, LimbType.LeftArm);
            var fracture = Afflict(p, "fracturedextremity", 60f, t, LimbType.LeftLeg);
            if (dislocation != null && fracture != null && Afflict(p, "bandaged", 50f, t, LimbType.LeftArm) != null)
            {
                var onArm = new Dictionary<Identifier, float> { ["antibleeding1".ToIdentifier()] = 900f };
                MedicalKnowledge.Screen(p.CharacterHealth, onArm, p.CharacterHealth.GetAfflictionLimb(dislocation), u);
                var onLeg = new Dictionary<Identifier, float> { ["gypsum".ToIdentifier()] = 3600f };
                MedicalKnowledge.Screen(p.CharacterHealth, onLeg, p.CharacterHealth.GetAfflictionLimb(fracture), u);
                Check("別隊的 bot（CWP 不管的）：包好的脫臼不再包、沒包繃帶的骨折不上石膏（medical.xml 的條件對所有 bot 都算）",
                    onArm.Count == 0 && onLeg.Count == 0, $"脫臼還剩 {string.Join("、", onArm.Keys)}｜骨折還剩 {string.Join("、", onLeg.Keys)}");
            }
            // Something every one of which is on some other character: a step towards it would be a waste.
            var elsewhere = Item.ItemList.Where(i => !i.Removed && i.Condition > 0f).GroupBy(i => i.Prefab.Identifier)
                .FirstOrDefault(g => g.All(i => i.GetRootInventoryOwner() is Character c && c != u && c != p));
            if (elsewhere != null)
            {
                Check($"拿得到的判定：只在別人身上的 {elsewhere.Key} 不算（不為它先做前置步驟）", !RescueGate.Reachable(elsewhere.Key, u),
                    string.Join("、", elsewhere.Select(i => (i.GetRootInventoryOwner() as Character)?.Name).Distinct().Take(3)));
            }
        }
    }
}
