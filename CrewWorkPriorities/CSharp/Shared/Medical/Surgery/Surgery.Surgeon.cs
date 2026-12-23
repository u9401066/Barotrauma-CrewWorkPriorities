// 2.22.10.2 K2 (SPEC-2.22.10.2 §2 K2.2, K2.4; moved out of Surgery.Operate.cs, which was at 399 lines): the surgeon's gate,
// the painkiller pick and the bar to start cutting. The gate asks the one supply source (SupplySource.Has/Count with a
// surgery ask: the surgeon takes it, used at the patient's bed or where the patient lies, both dock sides when a life is at
// stake) instead of RescueGate's lookups, and names one explicit reason per missing item (SupplyRules.Words of the copy
// nearest to usable, or "船上沒有"). An anaesthetic of <SurgeryRules> (propofol, <CareFixes propofol>) is tried after the
// opiates: Neurotrauma gives analgesia 5 while its anesthesia is below 15 (Ref R161), so the bar to start is 2 then.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The surgeon's gate and the painkiller (2.22.10.2 K2; from Surgery.Operate.cs).</summary>
    internal static partial class Surgery
    {
        /// <summary>Analgesia to open a limb with (the operation then lasts while it wears off: about 0.3 a second).</summary>
        internal const float StartAnalgesia = 8f;

        /// <summary>
        /// 2.22.10.2 K2 (&lt;CareFixes propofol&gt;): the analgesia to open a limb with under Neurotrauma's anesthesia (it keeps
        /// analgesia at 5 below 15: Functionality.xml anesthesia, Ref R161), above NT's own surgery check of 1 (CanPerformSurgeryOn).
        /// </summary>
        internal const float AnesthesiaStart = 2f;

        private static readonly Identifier Anesthesia = "anesthesia".ToIdentifier();

        /// <summary>The items the last refused surgeon's gate found missing (reused; copied into the patient's record).</summary>
        private static List<Identifier> gateMissing => Mine.gateMissing;
        /// <summary>The reasons of the copies of one item (reused).</summary>
        private static List<(Item Item, SupplyMiss Why)> explained => Mine.explained;

        /// <summary>
        /// The analgesia this patient must have before the first cut: <see cref="StartAnalgesia"/>, or with &lt;CareFixes
        /// propofol&gt; on while Neurotrauma's anesthesia is on them, <see cref="AnesthesiaStart"/>.
        /// </summary>
        internal static float StartBar(float anesthesia) => Fixes.CarePropofol.On && anesthesia > 0f ? AnesthesiaStart : StartAnalgesia;

        /// <summary>The bar for this patient now (<see cref="StartBar(float)"/> of their anesthesia).</summary>
        internal static float StartBar(Character p) => StartBar(MedicalKnowledge.Strongest(p, Anesthesia));

        /// <summary>Why this medic can't operate on this patient now (null: it can; <paramref name="restricted"/> is what it can do).</summary>
        internal static string SurgeonGate(Character m, Character p, OpPlan plan, MedicalKnowledge.SurgeryRulesRow rules, out OpPlan restricted)
        {
            restricted = null;
            var manager = (m.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null) { return "不是 AI"; }
            if (manager.CurrentOrder != null) { return "有玩家命令"; }
            if (Casualty.IsWounded(m) || m.IsIncapacitated) { return "自己受傷"; }
            if (!WorldState.HasHands(m, both: true)) { return "手不能用"; }
            if (Operates(m)) { return "正在替別人開刀"; }
            // 2.22.10.2 K2 (cutinarrest): the one at CPR keeps doing it; another medic cuts.
            if (CprOnlyBy(p, m)) { return "自己正在做 CPR（要別人開刀）"; }
            var ask = AskFor(m, p, plan);
            gateMissing.Clear();
            gateNeed = 1;
            gateSurgeon = m; // 2.22.10.2 recheck 2 (r2a-4): MissingFor asks as this surgeon
            // 2.22.10.2 K2: a kit the way Neurotrauma asks for one (NtBridge.KitCarried: a mod's kit too), or one to fetch.
            bool kit = KitAboard(m, rules, ask);
            bool Has(Identifier i)
            {
                if (SupplySource.Has(i, ask) || (kit && rules.KitTools.Contains(i) && NtBridge.HasKitTool(i.Value))) { return true; }
                if (!gateMissing.Contains(i)) { gateMissing.Add(i); }
                return false;
            }
            float skill = NtBridge.SurgerySkill(m);
            restricted = Restrict(plan, rules, skill, Has, Settings.SkillOpen, Settings.SkillDeep);
            if (restricted.Empty) { return Missed(p, (restricted.Skipped.LastOrDefault() ?? "做不了") + MissWords(ask)); }
            int sutures = SupplySource.Count(rules.Close, ask);
            if (sutures < restricted.Limbs.Count)
            {
                if (!gateMissing.Contains(rules.Close)) { gateMissing.Add(rules.Close); }
                gateNeed = restricted.Limbs.Count; // 2.22.10.2 review (supply-4): the sutures the gate wanted
                return Missed(p, $"{ItemName(rules.Close)}只有 {sutures} 條／要 {restricted.Limbs.Count} 條{MissWords(ask)}");
            }
            if (!NumbOk(MedicalKnowledge.Strongest(p, Analgesia), MedicalKnowledge.Strongest(p, Unconsciousness), StartBar(p)) && Painkiller(m, p, carriedOnly: false) == null)
            {
                string bar = FirstAidRules.AnaesthesiaBar(p.CharacterHealth);
                return Missed(p, $"病人沒有止痛，也沒有能打的止痛藥（醫療 {m.GetSkillLevel("medical".ToIdentifier()):0}、鴉片類中毒 {MedicalKnowledge.Strongest(p, Overdose):0}／上限 {rules.OverdoseLimit:0}{(bar == null ? "" : $"；{bar}")}）");
            }
            gateMissing.Clear();
            return Missed(p, null);
        }

        /// <summary>A surgical kit on this medic or to be had, whose tools stand in for the real ones.</summary>
        private static bool KitAboard(Character m, MedicalKnowledge.SurgeryRulesRow rules, in SupplyAsk ask) =>
            Settings.Kit && !rules.Kit.IsEmpty && (NtBridge.KitCarried(m) || SupplySource.Has(rules.Kit, ask));

        /// <summary>The mildest painkiller of &lt;SurgeryRules&gt; this medic gives for sure, aboard or not (null: none).</summary>
        private static Identifier? FirstPainkiller(Character m, MedicalKnowledge.SurgeryRulesRow rules)
        {
            var makers = MedicalKnowledge.ProducersOf(Analgesia);
            foreach (var (id, _) in rules.Painkillers.OrderBy(x => x.Value))
            {
                if (!ItemBans.Banned(id) && makers.FirstOrDefault(r => r.Item == id) is { } maker && MedicalKnowledge.Sure(maker, m)) { return id; }
            }
            return null;
        }

        /// <summary>
        /// 2.22.10.2 K2 (the K1 leftover: the unproven "缺 Suture" gate): each missing item with the one reason of its copy nearest
        /// to usable (SupplySource.Explain, SupplyRules.Rank), or "船上沒有" when no copy is aboard on either side ("" when none is missing).
        /// </summary>
        private static string MissWords(in SupplyAsk ask)
        {
            if (gateMissing.Count == 0) { return ""; }
            var text = new StringBuilder("（");
            for (int i = 0; i < gateMissing.Count; i++)
            {
                if (i > 0) { text.Append('、'); }
                text.Append(ItemName(gateMissing[i])).Append(' ').Append(BestMiss(gateMissing[i], ask) is SupplyMiss why ? SupplyRules.Words(why) : "船上沒有");
            }
            return text.Append('）').ToString();
        }

        /// <summary>The reason of the copy of <paramref name="id"/> nearest to usable; null: no copy aboard on either side.</summary>
        private static SupplyMiss? BestMiss(Identifier id, in SupplyAsk ask)
        {
            if (SupplySource.Explain(id, ask, explained) == 0) { return null; }
            SupplyMiss best = SupplyMiss.Unreachable;
            int rank = int.MaxValue;
            foreach (var (_, why) in explained)
            {
                int r = SupplyRules.Rank(why);
                if (r < rank) { (best, rank) = (why, r); }
            }
            explained.Clear();
            return best;
        }

        /// <summary>
        /// A painkiller this medic may give the patient now: medical.xml's &lt;SurgeryRules painkillers&gt;, the least
        /// overdose first, one the medic passes the check of for sure, not ruled out by an opiate overdose (FirstAidRules.AnaesthesiaBar), and whose
        /// dose keeps the overdose within &lt;SurgeryRules overdose&gt;; then (2.22.10.2 K2, &lt;CareFixes propofol&gt;) an anaesthetic of
        /// <see cref="MedicalKnowledge.SurgeryRulesRow.Anesthetics"/>, which adds no opiate overdose. Carried (or one the supply source has).
        /// </summary>
        internal static Identifier? Painkiller(Character m, Character p, bool carriedOnly)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null || p?.CharacterHealth == null) { return null; }
            float overdose = MedicalKnowledge.Strongest(p, Overdose);
            var makers = MedicalKnowledge.ProducersOf(Analgesia);
            var ask = carriedOnly ? default : AskFor(m, p, OpOf(p)?.Plan);
            foreach (var (id, dose) in rules.Painkillers.OrderBy(x => x.Value))
            {
                // Review medical-1: anaesthesia keeps the 2.22.7 overdose rule only (opiateguard's hypoxemia bar would stop the cure).
                if (!DoseOk(overdose, dose, rules.OverdoseLimit) || (FirstAidRules.IsOpiate(id) && FirstAidRules.AnaesthesiaBar(p.CharacterHealth) != null)) { continue; }
                var maker = makers.FirstOrDefault(r => r.Item == id);
                if (maker == null || !MedicalKnowledge.Sure(maker, m)) { continue; }
                if (CarriedUsable(m, id) || (!carriedOnly && SupplySource.Has(id, ask))) { return id; }
            }
            if (!Fixes.CarePropofol.On || rules.Anesthetics.Count == 0) { return null; }
            var anaesthetic = MedicalKnowledge.ProducersOf(Anesthesia);
            foreach (var id in rules.Anesthetics)
            {
                // Neurotrauma's propofol has no skill check (Consumables.xml); a row that names one is still asked.
                var maker = anaesthetic.FirstOrDefault(r => r.Item == id);
                if (maker != null && !MedicalKnowledge.Sure(maker, m)) { continue; }
                if (CarriedUsable(m, id) || (!carriedOnly && SupplySource.Has(id, ask))) { return id; }
            }
            return null;
        }

        /// <summary>The medic carries a usable one (condition above 0).</summary>
        private static bool CarriedUsable(Character m, Identifier id) => m?.Inventory?.FindItem(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true) != null;

        /// <summary>The most opiate overdose one dose of <paramref name="id"/> adds ("" for an anaesthetic, which adds none).</summary>
        private static string DoseWords(Identifier id, MedicalKnowledge.SurgeryRulesRow rules) =>
            rules.Painkillers.TryGetValue(id, out float most) ? $"一劑最多 +{most:0}／上限 {rules.OverdoseLimit:0}" : "麻醉藥，不加鴉片類中毒";
    }
}
