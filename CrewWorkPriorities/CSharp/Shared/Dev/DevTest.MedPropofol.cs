// 2.22.10.2 K4 (SPEC-2.22.10.2 §2 K4.3, §4 acceptance): the medrules cases for <CareFixes propofol> and <CareFixes pressure>.
// propofol is an anaesthetic for the operation only (Neurotrauma CS 2.1.1 runs code for it and it declares nothing), so first
// aid never offers it, also when no opiate may be given; with the switch on it is on <SurgeryRules>'s anaesthetics list.
// pressure is not built in 2.22.10.2 (Neurotrauma's bloodpressure is a buff no Treat row can target): high blood pressure
// gets no nitroglycerin (an explosive in Neurotrauma) and, as before, no saline. Ref R156 (Neurotrauma CS 2.1.1 propofol,
// anesthesia, bloodpressure).
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>medrules: propofol and blood pressure (2.22.10.2 K4).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Shock 40 with an opiate overdose of 25 (an opiate would cross the surgery limit of 30): first aid offers no
        /// propofol; the anaesthetics list has it exactly while &lt;CareFixes propofol&gt; is on. High blood pressure (150):
        /// no nitroglycerin, no pressure medicine, no saline.
        /// </summary>
        private static void PropofolRules(Character p, Character u, Dictionary<Affliction, float> t)
        {
            var propofol = "propofol".ToIdentifier();
            if (!ItemPrefab.Prefabs.ContainsKey(propofol)) { return; }
            var rules = MedicalKnowledge.SurgeryRules;
            bool listed = rules != null && rules.Anesthetics.Contains(propofol);
            Check($"propofol 在開刀的麻醉藥清單裡 ⇔ <CareFixes propofol> 開著（現在{(Fixes.CarePropofol.On ? "開" : "關")}）", listed == Fixes.CarePropofol.On,
                rules == null ? "沒有 <SurgeryRules>" : $"麻醉藥：{string.Join("、", rules.Anesthetics)}");
            if (Afflict(p, "traumaticshock", 40f, t) == null || Afflict(p, "opiateoverdose", 25f, t) == null) { return; }
            var offered = Ask(p, u, null);
            Check("休克 40、鴉片中毒 25：急救不拿 propofol（只在開刀時麻醉用）", !Offers(offered, "propofol"), Offered(offered));
            Afflict(p, "traumaticshock", 0f, t);
            Afflict(p, "opiateoverdose", 0f, t);
            if (Afflict(p, "bloodpressure", 150f, t) == null) { return; }
            offered = Ask(p, u, null);
            var given = new[] { "nitroglycerin", "pressuremeds", "antibloodloss1", "ringerssolution" }.Where(i => Offers(offered, i)).ToList();
            Check("血壓 150：不打硝化甘油、降壓藥（<CareFixes pressure> 留到 2.23），也不打食鹽水", given.Count == 0,
                $"{(given.Count > 0 ? $"給了 {string.Join("、", given)}｜" : "")}{Offered(offered)}");
        }
    }
}
