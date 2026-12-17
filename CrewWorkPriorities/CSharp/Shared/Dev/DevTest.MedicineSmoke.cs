using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1 醫療 hotfix: the medicine check on what is really loaded (cwp_board check, cwp:selftest). 12-09: Ignis Latex
    /// burns had no treatment CWP would use, while ointment lowers them through Neurotrauma's code, and the Foam CWP asked
    /// for only treats its user. Each item here is compared along two independent ways or with what happened this round:
    /// "really lowers" is read from the game's own loaded StatusEffect objects (an item's instance, or its prefab's
    /// definition loaded by vanilla's loader), never from CWP's XML reading.
    /// S1 every harmful affliction has a treatment that works and that CWP uses (or a &lt;Chronic&gt;); S2 what is listed
    /// works: (a) a declaration CWP uses lowers it, (b) one CWP put aside really doesn't, (c) a row expanded by type or
    /// derived lowers it, (d) a Neurotrauma-coded item with a row for K is listed for every harmful affliction of type K;
    /// S3 each crewmate's missing list; S4 the applications this round (the right affliction, limb and patient); S6 (only
    /// information) what can't be had aboard. The whole list goes to medcheck.txt beside meditems.txt.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The game's own effects per item prefab, for one run.</summary>
        private static readonly Dictionary<Identifier, List<StatusEffect>> medEffects = new Dictionary<Identifier, List<StatusEffect>>();

        private static void MedicineSmoke()
        {
            if (!MedicalKnowledge.Settings.Use || Submarine.MainSub == null) { Check("醫藥：略過（沒有回合或醫療知識關閉）", true); return; }
            medEffects.Clear();
            var report = new List<string>();
            var conds = MedicalKnowledge.Conditions;
            var harmful = conds.Values.Where(c => !c.Prefab.IsBuff && !c.Symptom && !MedicalKnowledge.Ignored(c.Prefab.Identifier) && !MedicalKnowledge.HeldAffliction(c.Prefab.Identifier) &&
                (c.Danger > 0f || Triage.SignIds.Contains(c.Prefab.Identifier.Value) || (NtBridge.Present && NtBridge.Affliction(c.Prefab.Identifier.Value) != null && c.Matters))).ToList();
            var s1 = new List<string>();
            foreach (var c in harmful)
            {
                var id = c.Prefab.Identifier;
                // A <Chronic> with from counts too when it starts where the affliction starts to matter (gangrene from 1).
                if (MedicalKnowledge.ChronicCovers(c.Prefab)) { continue; }
                var listed = c.Remedies.Where(r => r.Effect > 0f).ToList();
                if (listed.Any(r => r.From < 999f && !MedicalKnowledge.NoUse(r.Item, id, null, null) && Works(r, c.Prefab))) { continue; }
                s1.Add($"醫藥：{c.Prefab.Name.Value}[{id}]（{c.Mod}）沒有任何真的有效、CWP 會用的治法（列出的：{(listed.Count == 0 ? "無" : string.Join("、", listed.Take(4).Select(r => $"{MedName(r.Item)}＝{Why(r, c.Prefab)}")))}）");
            }
            Sweep("醫藥 S1 每個有害病症都有治法", s1, harmful.Count, "種");
            var s2 = new List<string>();
            int pairs = 0, coded = 0, byType = 0, unbacked = 0;
            foreach (var c in conds.Values)
            {
                foreach (var r in c.Remedies.Where(r => r.Effect > 0f && r.From < 999f))
                {
                    pairs++;
                    if (!ItemPrefab.Prefabs.TryGet(r.Item, out var prefab)) { continue; }
                    bool isCoded = Derivation.Coded(r.Item);
                    if (isCoded) { coded++; }
                    if (!r.ByType.IsEmpty) { byType++; }
                    var (patient, _) = Lowers(prefab, c.Prefab);
                    string why = MedicalKnowledge.Unbacked(r.Item, c.Prefab.Identifier);
                    if (why != null) { unbacked++; }
                    if (r.Source == MedicalKnowledge.Source.Declared && !isCoded && why == null && !c.Remedies.Any(o => o.Source != MedicalKnowledge.Source.Declared && o.Item == r.Item) && !patient)
                    {
                        s2.Add($"醫藥：{MedName(r.Item)} 宣告能治 {c.Prefab.Name.Value}[{c.Prefab.Identifier}]（{r.Effect:0}），效果裡沒有降它");
                    }
                    if (why != null && patient) { s2.Add($"醫藥：{MedName(r.Item)} 對 {c.Prefab.Identifier} 被 CWP 停用（{why}），但遊戲的效果其實會降它"); }
                    if ((r.Source == MedicalKnowledge.Source.Derived || !r.ByType.IsEmpty) && !isCoded && !r.Temporary && r.Requires.Length == 0 && r.Given.Length == 0 && !patient)
                    {
                        s2.Add($"醫藥：{MedName(r.Item)} 列為治 {c.Prefab.Identifier}（{(r.ByType.IsEmpty ? "自動判讀" : $"依類型 {r.ByType}")}），效果裡沒有降它");
                    }
                    report.Add($"{c.Prefab.Identifier}\t{r.Item}\t{r.Source}{(r.ByType.IsEmpty ? "" : $"(type {r.ByType})")}\t{(isCoded ? "NT 程式" : patient ? "效果會降" : "效果不降")}\t{why ?? ""}");
                }
            }
            s2.AddRange(TypeRule(conds, harmful));
            Sweep("醫藥 S2 列出的治療都真的有效", s2, pairs, "組");
            Sweep("醫藥 S3 這一局病人的缺藥名單", MissingSmoke(), Character.CharacterList.Count(Patients.IsCrew), "人");
            Sweep("醫藥 S4 這一局實際的施用", AppliedSmoke(), Efficacy.AppliedLog.Count, "次");
            foreach (var line in SupplyInfo()) { Log(line, Color.Yellow); report.Add($"# {line}"); }
            Log($"醫藥：病症 {harmful.Count} 個、治療 {pairs} 組、Neurotrauma 程式 {coded} 組（依類型 {byType} 組）、宣告不實 {unbacked} 組（{(MedicalKnowledge.Settings.Verify ? "已停用" : "verify 關閉，照用")}）", Color.LightBlue);
            try { File.WriteAllLines(Path.Combine(Config.ModDir ?? "", "medcheck.txt"), s1.Concat(s2).Concat(report)); }
            catch (Exception e) { Log($"medcheck.txt 寫不了：{e.Message}", Color.Orange); }
        }

        /// <summary>
        /// The remedy does something for the affliction by the game's own effects, or it can't be read that way and is
        /// knowledge of its own: Neurotrauma's code, a step (requires, given, temporary), surgery.
        /// </summary>
        private static bool Works(MedicalKnowledge.Remedy r, AfflictionPrefab p) =>
            Derivation.Coded(r.Item) || r.Temporary || r.Requires.Length > 0 || r.Given.Length > 0 ||
            (ItemPrefab.Prefabs.TryGet(r.Item, out var prefab) && Lowers(prefab, p).Patient) || (r.Source == MedicalKnowledge.Source.Table && r.ByType.IsEmpty);

        /// <summary>Why a listed remedy doesn't count (for S1's text).</summary>
        private static string Why(MedicalKnowledge.Remedy r, AfflictionPrefab p) =>
            r.From >= 999f ? "明確不用" : MedicalKnowledge.Unbacked(r.Item, p.Identifier) ?? (MedicalKnowledge.NoUse(r.Item, p.Identifier, null, null) ? "學到沒效" : "效果不降");

        /// <summary>
        /// S2(d): a Neurotrauma-coded item with a medical.xml or Neurotrauma row for K, while another harmful affliction Y
        /// has type K: its code lowers K through ReduceAfflictionOnLimb, which matches Y's type, so Y must be listed for it.
        /// </summary>
        private static IEnumerable<string> TypeRule(IReadOnlyDictionary<Identifier, MedicalKnowledge.Condition> conds, List<MedicalKnowledge.Condition> harmful)
        {
            foreach (var c in conds.Values)
            {
                var k = c.Prefab.Identifier;
                foreach (var item in c.Remedies.Where(r => r.Effect > 0f && r.From < 999f && r.Source is MedicalKnowledge.Source.Table or MedicalKnowledge.Source.Neurotrauma && Derivation.Coded(r.Item)).Select(r => r.Item).Distinct())
                {
                    foreach (var y in harmful.Where(y => y.Prefab.AfflictionType == k && y.Prefab.Identifier != k))
                    {
                        if (y.Remedies.Any(r => r.Item == item)) { continue; }
                        yield return $"醫藥：{MedName(item)} 在 medical.xml 治 {k}，Neurotrauma 程式用 ReduceAfflictionOnLimb(\"{k}\") 降它，原版依類型也會降 {y.Prefab.Name.Value}[{y.Prefab.Identifier}]，但 CWP 沒有把它列為治療";
                    }
                }
            }
        }

        /// <summary>S3: each crewmate's missing list, as their caregiver sees it.</summary>
        private static List<string> MissingSmoke()
        {
            var failures = new List<string>();
            foreach (var patient in Character.CharacterList.Where(c => Patients.IsCrew(c) && !c.IsDead && c.CharacterHealth != null))
            {
                var medic = WorldState.caregivers.FirstOrDefault(m => m != patient) ?? patient;
                foreach (var f in MedicalKnowledge.Assess(patient, medic))
                {
                    foreach (var id in f.Missing)
                    {
                        if (!ItemPrefab.Prefabs.TryGet(id, out var prefab)) { continue; }
                        var (lowers, user) = Lowers(prefab, f.Affliction.Prefab);
                        string bad = MedicalKnowledge.Avoided(id, null) != null ? "是 <Avoid> 的物品"
                            : ItemBans.Banned(id) ? "是禁用的物品"
                            : patient != medic && user && !lowers ? "它只作用在使用的人自己身上"
                            : !lowers && !Derivation.Coded(id) && !(MedicalKnowledge.Of(f.Affliction.Identifier)?.Remedies.Any(r => r.Item == id && r.Source != MedicalKnowledge.Source.Declared) ?? false) ? "它的效果不降這個病症" : null;
                        if (bad != null) { failures.Add($"醫藥：{patient.Name} 的 {f.Name} {f.Affliction.Strength:0}：缺藥名單有 {MedName(id)}，{bad}"); }
                    }
                }
            }
            return failures;
        }

        /// <summary>S4: what managed bots really gave this round.</summary>
        private static List<string> AppliedSmoke()
        {
            var failures = new List<string>();
            foreach (var x in Efficacy.AppliedLog)
            {
                if (x.Patient == null || !ItemPrefab.Prefabs.TryGet(x.Item, out var prefab) || !AfflictionPrefab.Prefabs.TryGet(x.Affliction, out var p)) { continue; }
                var (lowers, user) = Lowers(prefab, p);
                bool known = Derivation.Coded(x.Item) || MedicalKnowledge.Of(x.Affliction)?.Remedies.Any(r => r.Item == x.Item && r.Source != MedicalKnowledge.Source.Declared) == true || MedicalKnowledge.IsMaker(x.Item);
                string who = $"{x.User?.Name} 對 {x.Patient.Name} 用 {MedName(x.Item)}（{p.Name.Value}）";
                if (!lowers && !known) { failures.Add($"醫藥：{who}：效果裡沒有降它"); }
                if (p.LimbSpecific && x.GivenIndex >= 0 && x.AfflictionIndex >= 0 && x.GivenIndex != x.AfflictionIndex) { failures.Add($"醫藥：{who}：給在部位 {x.GivenIndex}，病症在部位 {x.AfflictionIndex}"); }
                if (x.User != x.Patient && user && !lowers && !Derivation.Coded(x.Item)) { failures.Add($"醫藥：{who}：效果只作用在使用的人自己身上"); }
            }
            return failures;
        }

        /// <summary>S6 (information only): a crewmate's harmful affliction whose treatments are neither aboard nor makeable nor sold.</summary>
        private static IEnumerable<string> SupplyInfo()
        {
            var said = new HashSet<Identifier>();
            foreach (var patient in Character.CharacterList.Where(c => Patients.IsCrew(c) && !c.IsDead && c.CharacterHealth != null))
            {
                foreach (var a in patient.CharacterHealth.GetAllAfflictions().Where(a => a.Strength >= 5f && !a.Prefab.IsBuff))
                {
                    if (!said.Add(a.Identifier) || MedicalKnowledge.Ignored(a.Identifier) || MedicalKnowledge.Chronic(a.Identifier) != null) { continue; }
                    var items = MedicalKnowledge.RemediesFor(a.Identifier).Where(r => r.From < 999f && !MedicalKnowledge.NoUse(r.Item, a.Identifier, null, null)).Select(r => r.Item).Distinct().ToList();
                    if (items.Count == 0 || items.Any(i => MedicalKnowledge.CountAboard(i) > 0 || MedicalKnowledge.ObtainRank(i) <= 2)) { continue; }
                    yield return $"{a.Prefab.Name.Value}：船上沒有、做不出來 → {MedicalKnowledge.Obtain(items[0])}";
                }
            }
        }

        /// <summary>
        /// By the game's own loaded effects (use, success, failure, treatment): whether the item lowers the affliction (its id
        /// or type, or a marker it adds whose effects do) on the patient, and whether only on its user.
        /// </summary>
        private static (bool Patient, bool User) Lowers(ItemPrefab prefab, AfflictionPrefab p)
        {
            bool onPatient = false, onUser = false;
            foreach (var se in EffectsOf(prefab))
            {
                if (se.Type is not (ActionType.OnUse or ActionType.OnSuccess or ActionType.OnFailure or ActionType.OnTreatment)) { continue; }
                bool patient = se.HasTargetType(StatusEffect.TargetType.UseTarget) || se.HasTargetType(StatusEffect.TargetType.Limb) ||
                    se.HasTargetType(StatusEffect.TargetType.AllLimbs) || se.HasTargetType(StatusEffect.TargetType.NearbyCharacters);
                bool user = !patient && se.HasTargetType(StatusEffect.TargetType.Character);
                if (!patient && !user) { continue; }
                bool hit = Hits(se, p) || (patient && se.Afflictions.Any(a => a?.Prefab != null && a.Strength > 0f && a.Prefab != p &&
                    a.Prefab.Effects.SelectMany(e => e.StatusEffects).Concat(a.Prefab.PeriodicEffects.SelectMany(e => e.StatusEffects)).Any(x => Hits(x, p))));
                if (!hit) { continue; }
                if (patient) { onPatient = true; } else { onUser = true; }
            }
            return (onPatient, onUser);
        }

        /// <summary>The effect lowers the affliction: ReduceAffliction by its id or type, or the affliction itself below 0.</summary>
        private static bool Hits(StatusEffect se, AfflictionPrefab p) =>
            se.ReduceAffliction.Any(r => r.AfflictionIdentifier == p.Identifier || r.AfflictionIdentifier == p.AfflictionType) ||
            se.Afflictions.Any(a => a != null && a.Strength < 0f && a.Prefab == p);

        /// <summary>The item's status effects as the game loaded them: an instance's, else the prefab's definition through vanilla's loader.</summary>
        private static List<StatusEffect> EffectsOf(ItemPrefab prefab)
        {
            if (medEffects.TryGetValue(prefab.Identifier, out var known)) { return known; }
            var list = new List<StatusEffect>();
            if (Item.ItemList.FirstOrDefault(i => !i.Removed && i.Prefab == prefab) is Item item)
            {
                foreach (var c in item.Components.Where(c => c.statusEffectLists != null)) { list.AddRange(c.statusEffectLists.Values.SelectMany(v => v)); }
            }
            else if (prefab.ConfigElement != null)
            {
                foreach (var se in prefab.ConfigElement.Elements().SelectMany(c => c.Elements()).Where(e => e.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase)))
                {
                    try { list.Add(StatusEffect.Load(se, $"CWP medcheck {prefab.Identifier}")); }
                    catch (Exception) { /* a definition vanilla can't load does nothing in play either */ }
                }
            }
            return medEffects[prefab.Identifier] = list;
        }

        private static string MedName(Identifier id) => ItemPrefab.Prefabs.TryGet(id, out var p) ? $"{p.Name.Value}[{id}]" : id.Value;
    }
}
