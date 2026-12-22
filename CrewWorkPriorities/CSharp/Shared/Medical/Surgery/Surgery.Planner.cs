using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The operation planner (phase 2 of surgery), pure: from what is on a patient (<see cref="Finding"/>: affliction,
    /// strength, limb) and medical.xml's &lt;Operation&gt; rows it decides which operations are needed and on which limb
    /// (torso and head ones on the real Torso or Head, never Waist or Jaw; the arm or leg one is on; not a limb that has
    /// what the row says it mustn't, a cast), the limbs in order
    /// of their most urgent operation (life threats first), and several operations on one limb sharing one opening. What a
    /// surgeon can't do (skill, missing items) is taken out afterwards (<see cref="Restrict"/>). The self-test drives it
    /// with made-up afflictions.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>One affliction on the patient: what, how strong, on which limb (LimbType.None: not on a limb).</summary>
        internal readonly struct Finding
        {
            public readonly Identifier Id;
            public readonly float Strength;
            public readonly LimbType Limb;

            public Finding(Identifier id, float strength, LimbType limb)
            {
                Id = id;
                Strength = strength;
                Limb = limb;
            }
        }

        /// <summary>The operations on one limb, done under one opening, most urgent first.</summary>
        internal sealed class LimbPlan
        {
            public LimbType Limb;
            public readonly List<MedicalKnowledge.OperationRow> Ops = new List<MedicalKnowledge.OperationRow>();
            public int Rank => Ops.Count == 0 ? int.MaxValue : Ops.Min(o => o.Rank);
        }

        /// <summary>What to operate on, in order; and why some needs aren't operated on (skipped).</summary>
        internal sealed class OpPlan
        {
            public readonly List<LimbPlan> Limbs = new List<LimbPlan>();
            public readonly List<string> Skipped = new List<string>();
            public bool Empty => Limbs.Count == 0;
            public bool Urgent => Limbs.Any(l => l.Ops.Any(o => o.Urgent));
            public IEnumerable<MedicalKnowledge.OperationRow> Ops => Limbs.SelectMany(l => l.Ops);
            public string Names => string.Join("、", Limbs.SelectMany(l => l.Ops.Select(o => $"{o.Name}（{LimbName(l.Limb)}）")));
        }

        /// <summary>The six parts Neurotrauma operates on; anything else (a hand, the waist, the jaw) counts as the part it belongs to.</summary>
        internal static LimbType Normalise(LimbType limb) => limb switch
        {
            LimbType.Head or LimbType.Jaw => LimbType.Head,
            LimbType.Torso or LimbType.Waist => LimbType.Torso,
            LimbType.LeftArm or LimbType.LeftForearm or LimbType.LeftHand => LimbType.LeftArm,
            LimbType.RightArm or LimbType.RightForearm or LimbType.RightHand => LimbType.RightArm,
            LimbType.LeftLeg or LimbType.LeftThigh or LimbType.LeftFoot => LimbType.LeftLeg,
            LimbType.RightLeg or LimbType.RightThigh or LimbType.RightFoot => LimbType.RightLeg,
            _ => LimbType.None,
        };

        internal static string LimbName(LimbType limb) => Normalise(limb) switch
        {
            LimbType.Head => "頭",
            LimbType.Torso => "軀幹",
            LimbType.LeftArm => "左手",
            LimbType.RightArm => "右手",
            LimbType.LeftLeg => "左腳",
            LimbType.RightLeg => "右腳",
            _ => limb.ToString(),
        };

        /// <summary>
        /// The plan for these findings. <paramref name="settingOn"/>: whether a Neurotrauma setting is on (an operation
        /// with unless="…" that is on isn't done); <paramref name="allowed"/>: the operation ids allowed (null: all). A row's
        /// without="…" (a cast) only keeps it off a limb nothing else opens: the incision takes the cast off.
        /// </summary>
        internal static OpPlan PlanFor(IEnumerable<Finding> findings, IReadOnlyList<MedicalKnowledge.OperationRow> rows, Func<string, bool> settingOn, ICollection<string> allowed)
        {
            var plan = new OpPlan();
            var list = findings.ToList();
            List<(MedicalKnowledge.OperationRow Row, LimbType Limb)> deferred = null;
            foreach (var row in rows.OrderBy(r => r.Rank))
            {
                var hits = list.Where(f => row.Afflictions.Contains(f.Id) && f.Strength >= row.From).ToList();
                if (hits.Count == 0) { continue; }
                if (allowed != null && !allowed.Contains(row.Id))
                {
                    plan.Skipped.Add($"{row.Name}（<Surgery procedures> 沒開放）");
                    continue;
                }
                if (row.Unless.Length > 0 && settingOn(row.Unless))
                {
                    plan.Skipped.Add($"{row.Name}（Neurotrauma 設定 {row.Unless} 開著，要用別的方法）");
                    continue;
                }
                // 2.22.10.2 K4 (WP-C item 6): said, not skipped silently (medical.xml's loader drops such a row already).
                if (row.Steps.Any(s => MedicalKnowledge.NeverOperate(s.Item)))
                {
                    plan.Skipped.Add($"{row.Name}（要截肢、摘器官或移植，bot 不做）");
                    continue;
                }
                foreach (var hit in hits)
                {
                    var limb = row.Limb == "torso" ? LimbType.Torso : row.Limb == "head" ? LimbType.Head : Normalise(hit.Limb);
                    if (limb == LimbType.None)
                    {
                        plan.Skipped.Add($"{row.Name}（不知道在哪個部位）");
                        continue;
                    }
                    // Being dealt with there already (a cast on that limb): nothing to operate on, unless something else
                    // opens that limb anyway (decided below, once every row is placed).
                    if (row.Without.Length > 0 && list.Any(f => f.Strength > 0f && Normalise(f.Limb) == limb && row.Without.Contains(f.Id)))
                    {
                        (deferred ??= new List<(MedicalKnowledge.OperationRow, LimbType)>()).Add((row, limb));
                        continue;
                    }
                    var lp = plan.Limbs.FirstOrDefault(l => l.Limb == limb);
                    if (lp == null) { plan.Limbs.Add(lp = new LimbPlan { Limb = limb }); }
                    if (!lp.Ops.Contains(row)) { lp.Ops.Add(row); }
                }
            }
            // Neurotrauma's scalpel takes the cast (and the bandage) off the limb it cuts: a limb opened for something else
            // loses its cast, so what the cast was holding (the fracture) is fixed under that same opening.
            foreach (var (row, limb) in deferred ?? Enumerable.Empty<(MedicalKnowledge.OperationRow, LimbType)>())
            {
                if (plan.Limbs.FirstOrDefault(l => l.Limb == limb) is LimbPlan opened && !opened.Ops.Contains(row)) { opened.Ops.Add(row); }
            }
            // 2.22.10.2 K4 (WP-C item 6): what only an operation bots never do cures (<SurgeryRules><Never>: an organ at 99, gangrene
            // from 15) is named with the operations that are done (the start line's "不做：…"). Not on an otherwise empty plan:
            // TryStart would hold every operation back 30 s for it, and medical.xml's <Chronic> says it in the diagnosis there.
            foreach (var f in list)
            {
                if (plan.Limbs.Count == 0) { break; }
                if (MedicalKnowledge.NeverNeed(f.Id, f.Strength) is not string never) { continue; }
                string line = $"{AfflictionName(f.Id)}：要{never}，bot 不做";
                if (!plan.Skipped.Contains(line)) { plan.Skipped.Add(line); }
            }
            foreach (var lp in plan.Limbs) { lp.Ops.Sort((a, b) => a.Rank.CompareTo(b.Rank)); }
            plan.Limbs.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Limb.CompareTo(b.Limb));
            return plan;
        }

        /// <summary>
        /// The plan without what this surgeon can't do: operations needing more skill than <paramref name="skill"/> or an
        /// item <paramref name="has"/> says isn't there (each taken out with why). The opening and the closing must be
        /// doable for anything to remain. <paramref name="openLeast"/>, <paramref name="deepLeast"/>: the settings' least
        /// skill to open and close, and for a step that needs more than that (drilling, implants).
        /// </summary>
        internal static OpPlan Restrict(OpPlan plan, MedicalKnowledge.SurgeryRulesRow rules, float skill, Func<Identifier, bool> has, float openLeast = 0f, float deepLeast = 0f)
        {
            var result = new OpPlan();
            result.Skipped.AddRange(plan.Skipped);
            float open = Math.Max(openLeast, Math.Max(rules.CloseSkill, rules.Open.Select(s => s.Skill).DefaultIfEmpty(0f).Max()));
            if (skill < open)
            {
                result.Skipped.Add($"醫療 {skill:0}／開刀和縫合要 {open:0}");
                return result;
            }
            var missing = rules.Open.Select(s => s.Item).Append(rules.Close).Where(i => !has(i)).Distinct().ToList();
            if (missing.Count > 0)
            {
                result.Skipped.Add($"缺 {string.Join("、", missing.Select(ItemName))}");
                return result;
            }
            foreach (var lp in plan.Limbs)
            {
                var kept = new LimbPlan { Limb = lp.Limb };
                foreach (var op in lp.Ops)
                {
                    float need = op.Skill > open ? Math.Max(op.Skill, deepLeast) : open;
                    if (need > skill) { result.Skipped.Add($"{op.Name}（醫療 {skill:0}／要 {need:0}）"); continue; }
                    var lacking = op.Steps.SelectMany(s => s.Loaded.IsEmpty ? new[] { s.Item } : new[] { s.Item, s.Loaded }).Where(i => !has(i)).Distinct().ToList();
                    if (lacking.Count > 0) { result.Skipped.Add($"{op.Name}（缺 {string.Join("、", lacking.Select(ItemName))}）"); continue; }
                    kept.Ops.Add(op);
                }
                if (kept.Ops.Count > 0) { result.Limbs.Add(kept); }
            }
            return result;
        }

        /// <summary>Every item the plan uses (tools and consumables), with how many of each (a suture per limb, a step's item and what it has to hold once).</summary>
        internal static Dictionary<Identifier, int> ItemsFor(OpPlan plan, MedicalKnowledge.SurgeryRulesRow rules)
        {
            var need = new Dictionary<Identifier, int>();
            if (plan.Empty) { return need; }
            foreach (var s in rules.Open) { need[s.Item] = 1; }
            need[rules.Close] = plan.Limbs.Count;
            foreach (var step in plan.Ops.SelectMany(o => o.Steps))
            {
                need[step.Item] = Math.Max(need.GetValueOrDefault(step.Item), 1);
                // What the item has to hold (the sprayer's saline): one, in it or carried.
                if (!step.Loaded.IsEmpty) { need[step.Loaded] = Math.Max(need.GetValueOrDefault(step.Loaded), 1); }
            }
            return need;
        }

        /// <summary>Opening a patient needs a painkiller to have worked (analgesia) or a really unconscious patient (Neurotrauma: CanPerformSurgeryOn).</summary>
        internal static bool NumbOk(float analgesia, float unconsciousness, float least = 1f) => analgesia >= least || unconsciousness >= 0.1f;

        /// <summary>Retracting and drilling without shock: safe surgery (by a bed) or really unconscious; anaesthesia doesn't count.</summary>
        internal static bool SafeOk(float safesurgery, float unconsciousness) => safesurgery >= 30f || unconsciousness >= 0.1f;

        /// <summary>A painkiller dose may be given: the most it adds keeps the opiate overdose within the limit.</summary>
        internal static bool DoseOk(float overdose, float doseMax, float limit) => overdose + doseMax <= limit;

        /// <summary>An affliction's game name (its id when it isn't loaded).</summary>
        private static string AfflictionName(Identifier id) => AfflictionPrefab.Prefabs.TryGet(id, out var p) ? p.Name.Value : id.Value;

        internal static string ItemName(Identifier id) => ItemPrefab.Prefabs.TryGet(id, out var p) ? p.Name.Value : id.Value;
    }
}
