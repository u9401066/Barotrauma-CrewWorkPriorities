using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// medical.xml's operations (phase 2 of surgery, Neurotrauma): &lt;SurgeryRules&gt; (the kit and its tools, the closing
    /// item, how ready a state must be, which painkillers may numb a patient and how much overdose each may add, what nobody
    /// else may use on an opened patient), &lt;Open&gt; (the steps that open a limb, in order) and &lt;Operation&gt; with its
    /// &lt;Do&gt; steps (which affliction, on which limb, what is done once the limb is open). Saws, organ scalpels,
    /// transplants and the multiscalpel are refused here whatever the file says. Used by <see cref="Surgery"/>.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        private static readonly string[] SurgicalStates = { "retractedskin", "drilledbones", "surgeryincision", "clampedbleeding" };

        /// <summary>Needs an opened patient: surgery comes first.</summary>
        internal static bool IsSurgical(Remedy r) =>
            Split(r.Requires).Any(id => SurgicalStates.Contains(id.Value)) || r.Skill.StartsWith("surgery", StringComparison.OrdinalIgnoreCase);

        /// <summary>One step of an operation: an item used on the opened limb.</summary>
        internal sealed class OpStepRow
        {
            public Identifier Item;
            /// <summary>The state it makes (an incision, drilled bones); empty for a step that cures.</summary>
            public Identifier State;
            /// <summary>What it cures (empty for a state step).</summary>
            public Identifier[] Cures = Array.Empty<Identifier>();
            public float Skill;
            /// <summary>Only with safe surgery (by a bed) or a really unconscious patient (Neurotrauma's shock rules).</summary>
            public bool Safe;
            /// <summary>A cure step is done once what it cures is below this.</summary>
            public float Until = 1f;
            /// <summary>At most this many uses (tweezers take a few).</summary>
            public int Repeat = 1;
            /// <summary>
            /// What the item has to hold to work, put in before each use and used up by it (Neurotrauma's antiseptic sprayer
            /// washes the abdomen only with saline in it); empty: nothing.
            /// </summary>
            public Identifier Loaded = Identifier.Empty;
            public string Label = "";
        }

        /// <summary>One &lt;Operation&gt;: an affliction only surgery cures, the limb it is done on and its steps.</summary>
        internal sealed class OperationRow
        {
            public string Id = "", Name = "", Note = "";
            public Identifier[] Afflictions = Array.Empty<Identifier>();
            public float From = 1f;
            /// <summary>"torso", "head" or "own" (the arm or leg the affliction is on).</summary>
            public string Limb = "own";
            public int Rank;
            /// <summary>Life-threatening: the operation is the treatment, it comes before first aid that can't cure it.</summary>
            public bool Urgent;
            /// <summary>A Neurotrauma setting that, when on, makes this operation work differently (then it isn't done).</summary>
            public string Unless = "";
            /// <summary>Not on a limb that has one of these (a cast on it: the broken leg is healing already).</summary>
            public Identifier[] Without = Array.Empty<Identifier>();
            /// <summary>
            /// Not to be waited with: a conscious bot goes to the bed for it by itself whatever &lt;Surgery surgery&gt; says short
            /// of "off" (the abdominal infection never heals and turns into sepsis).
            /// </summary>
            public bool Awake;
            /// <summary>
            /// 2.26.0 (X1): can wait, and never heals by itself (broken ribs, neck, skull): an awake bot of the crew is called to the table for
            /// it when the boat is docked and calm (&lt;Surgery elective&gt;, Surgery.Elective.cs).
            /// </summary>
            public bool Elective;
            public readonly List<OpStepRow> Steps = new List<OpStepRow>();
            public float Skill => Steps.Select(s => s.Skill).DefaultIfEmpty(0f).Max();
        }

        /// <summary>&lt;SurgeryRules&gt; with the &lt;Open&gt; steps.</summary>
        internal sealed class SurgeryRulesRow
        {
            public Identifier Kit = Identifier.Empty;
            public HashSet<Identifier> KitTools = new HashSet<Identifier>();
            public Identifier Close = Identifier.Empty;
            public float CloseSkill = 30f, Ready = 99f, OverdoseLimit = 30f;
            /// <summary>Painkiller → the most opiate overdose one dose may add.</summary>
            public Dictionary<Identifier, float> Painkillers = new Dictionary<Identifier, float>();
            /// <summary>
            /// 2.22.10.2 C0 contract (SPEC K4.3; K4 fills it under &lt;CareFixes propofol&gt;, K2's painkiller pick reads it): the
            /// anaesthetics tried after <see cref="Painkillers"/>, when no opiate may be given or the patient is near an overdose
            /// (propofol). Empty in C0 and with the switch off.
            /// </summary>
            public List<Identifier> Anesthetics = new List<Identifier>();
            public HashSet<Identifier> Lock = new HashSet<Identifier>();
            public readonly List<OpStepRow> Open = new List<OpStepRow>();
            public string CloseLabel = "縫合", Note = "";
            /// <summary>
            /// 2.22.10.2 K4 (WP-C item 6): &lt;Never affliction from label&gt; inside &lt;SurgeryRules&gt;: what only an operation
            /// bots never do cures (a transplant, an amputation); the planner says so instead of skipping it silently.
            /// </summary>
            public readonly List<(Identifier Affliction, float From, string Label)> Never = new List<(Identifier, float, string)>();
        }

        /// <summary>Never by a bot, whatever medical.xml says: amputation, organ removal, transplants, the multiscalpel.</summary>
        internal static bool NeverOperate(Identifier item)
        {
            string id = item.Value.ToLowerInvariant();
            return id == "surgerysaw" || id == "multiscalpel" || id.StartsWith("organscalpel") || id.EndsWith("transplant");
        }

        private static SurgeryRulesRow surgeryRules;
        private static readonly List<OperationRow> operations = new List<OperationRow>();

        /// <summary>medical.xml's &lt;SurgeryRules&gt; of an enabled pack, with its &lt;Open&gt; steps; null without one (no operations then).</summary>
        internal static SurgeryRulesRow SurgeryRules
        {
            get
            {
                Build();
                return surgeryRules != null && surgeryRules.Open.Count > 0 && !surgeryRules.Close.IsEmpty ? surgeryRules : null;
            }
        }

        /// <summary>The operations, most urgent (lowest rank) first.</summary>
        internal static IReadOnlyList<OperationRow> Operations
        {
            get
            {
                Build();
                return operations;
            }
        }

        private static void ResetOperations()
        {
            surgeryRules = null;
            operations.Clear();
        }

        private static SurgeryRulesRow Rules() => surgeryRules ??= new SurgeryRulesRow();

        /// <summary>
        /// &lt;SurgeryRules kit close closeskill ready painkillers overdose lockalso note&gt; with &lt;Anesthetic&gt; and
        /// &lt;Never&gt; inside. 2.22.10.2 K4 (WP-C item 1): the kit's tools are Neurotrauma's buttons that require the kit
        /// (NtBridge.KitTools; Ref R155), the lock is every "surgerytool" item (NtBridge.SurgeryTools) plus lockalso (the cast and
        /// the antiseptic carry no tag), both without what bots never use (<see cref="NeverOperate"/>).
        /// </summary>
        private static void SurgeryRulesElement(XElement e)
        {
            var r = Rules();
            r.Kit = ((string)e.Attribute("kit") ?? "").Trim().ToIdentifier();
            r.KitTools = NtBridge.KitTools.Where(i => !NeverOperate(i)).ToHashSet();
            r.Close = ((string)e.Attribute("close") ?? "").Trim().ToIdentifier();
            r.CloseSkill = Number(e, "closeskill", 30f);
            r.CloseLabel = (string)e.Attribute("closelabel") ?? "縫合";
            r.Ready = Number(e, "ready", 99f);
            r.OverdoseLimit = Number(e, "overdose", 30f);
            r.Lock = NtBridge.SurgeryTools.Concat(Ids(e, "lockalso")).Where(i => !NeverOperate(i)).ToHashSet();
            r.Note = (string)e.Attribute("note") ?? "";
            r.Painkillers.Clear();
            foreach (var (id, dose) in Entries(e, "painkillers")) { r.Painkillers[id] = dose; }
            SurgeryRulesChildren(e, r);
            foreach (var id in new[] { r.Kit, r.Close }.Concat(r.Painkillers.Keys).Concat(r.Anesthetics).Where(i => !i.IsEmpty && !ItemPrefab.Prefabs.ContainsKey(i)))
            {
                tableWarnings.Add($"medical.xml：<SurgeryRules> 沒有物品 {id}（模組版本不同？）");
            }
        }

        /// <summary>
        /// 2.22.10.2 K4: &lt;SurgeryRules&gt;'s children. &lt;Anesthetic item fix note&gt; (SPEC K4.3, &lt;CareFixes propofol&gt;): an
        /// anaesthetic K2's painkiller pick tries after the opiates (<see cref="SurgeryRulesRow.Anesthetics"/>), each read only
        /// while its fix switch allows it. &lt;Never affliction from label&gt; (WP-C item 6): what only a transplant or an
        /// amputation cures (<see cref="SurgeryRulesRow.Never"/>).
        /// </summary>
        private static void SurgeryRulesChildren(XElement e, SurgeryRulesRow r)
        {
            r.Anesthetics.Clear();
            r.Never.Clear();
            foreach (var child in e.Elements())
            {
                if (!FixAllows(child)) { continue; }
                switch (child.Name.LocalName)
                {
                    case "Anesthetic":
                        foreach (var id in Ids(child, "item"))
                        {
                            if (!ItemPrefab.Prefabs.ContainsKey(id)) { tableWarnings.Add($"medical.xml：<Anesthetic> 沒有物品 {id}（模組版本不同？）"); }
                            else if (!r.Anesthetics.Contains(id)) { r.Anesthetics.Add(id); }
                        }
                        break;
                    case "Never":
                        string label = (string)child.Attribute("label") ?? "";
                        float from = Number(child, "from", 1f);
                        foreach (var id in Afflictions(child)) { r.Never.Add((id, from, label.Length > 0 ? label : "bot 不做的手術")); }
                        break;
                    default:
                        tableWarnings.Add($"medical.xml：<SurgeryRules> 裡不認得 <{child.Name.LocalName}>");
                        break;
                }
            }
        }

        /// <summary>
        /// 2.22.10.2 K4 (WP-C item 6): the operation bots never do that this affliction at this strength needs (&lt;SurgeryRules&gt;'s
        /// &lt;Never&gt;: "移植", "截肢"), the highest from reached; null: none.
        /// </summary>
        internal static string NeverNeed(Identifier affliction, float strength)
        {
            var rules = SurgeryRules;
            if (rules == null || rules.Never.Count == 0) { return null; }
            string best = null;
            float reached = 0f;
            foreach (var (id, from, label) in rules.Never)
            {
                if (id == affliction && strength >= from && from >= reached) { (best, reached) = (label, from); }
            }
            return best;
        }

        /// <summary>&lt;Open item state skill safe label /&gt;: the next step that opens a limb.</summary>
        private static void OpenElement(XElement e)
        {
            if (OpStep(e, "Open") is OpStepRow step)
            {
                if (step.State.IsEmpty) { tableWarnings.Add($"medical.xml：<Open item=\"{step.Item}\"> 要有 state"); }
                else { Rules().Open.Add(step); }
            }
        }

        /// <summary>&lt;Operation id name affliction from limb rank urgent unless without awake elective note&gt; &lt;Do … /&gt; &lt;/Operation&gt;</summary>
        private static void OperationElement(XElement e)
        {
            string limb = ((string)e.Attribute("limb") ?? "own").Trim().ToLowerInvariant();
            var op = new OperationRow
            {
                Id = ((string)e.Attribute("id") ?? "").Trim().ToLowerInvariant(),
                Name = (string)e.Attribute("name") ?? (string)e.Attribute("id") ?? "?",
                Afflictions = Afflictions(e).ToArray(),
                From = Number(e, "from", 1f),
                Limb = limb,
                Rank = (int)Number(e, "rank", 50f),
                Urgent = string.Equals((string)e.Attribute("urgent"), "true", StringComparison.OrdinalIgnoreCase),
                Unless = ((string)e.Attribute("unless") ?? "").Trim(),
                Without = Ids(e, "without"),
                Awake = string.Equals((string)e.Attribute("awake"), "true", StringComparison.OrdinalIgnoreCase),
                Elective = string.Equals((string)e.Attribute("elective"), "true", StringComparison.OrdinalIgnoreCase),
                Note = (string)e.Attribute("note") ?? "",
            };
            if (op.Id.Length == 0 || op.Afflictions.Length == 0)
            {
                tableWarnings.Add($"medical.xml：<Operation> 要有 id 和現有的 affliction（{op.Id}）");
                return;
            }
            if (limb != "torso" && limb != "head" && limb != "own")
            {
                tableWarnings.Add($"medical.xml：<Operation id=\"{op.Id}\" limb=\"{limb}\"> 不認得（torso、head 或 own）");
                return;
            }
            foreach (var d in e.Elements())
            {
                if (d.Name.LocalName != "Do")
                {
                    tableWarnings.Add($"medical.xml：<Operation id=\"{op.Id}\"> 裡不認得 <{d.Name.LocalName}>");
                    continue;
                }
                if (OpStep(d, $"Operation {op.Id}") is not OpStepRow step) { return; }
                if (step.State.IsEmpty && step.Cures.Length == 0)
                {
                    tableWarnings.Add($"medical.xml：<Operation id=\"{op.Id}\"> 的 <Do item=\"{step.Item}\"> 要有 state 或 cures");
                    return;
                }
                op.Steps.Add(step);
            }
            if (operations.Any(o => o.Id == op.Id)) { tableWarnings.Add($"medical.xml：<Operation id=\"{op.Id}\"> 重複，只用第一個"); return; }
            operations.Add(op);
            operations.Sort((a, b) => a.Rank.CompareTo(b.Rank));
        }

        /// <summary>A step element (&lt;Open&gt; or &lt;Do&gt;); null when its item is missing or one bots never use.</summary>
        private static OpStepRow OpStep(XElement e, string where)
        {
            var item = ((string)e.Attribute("item") ?? "").Trim().ToIdentifier();
            if (item.IsEmpty || !ItemPrefab.Prefabs.ContainsKey(item))
            {
                tableWarnings.Add($"medical.xml：<{where}> 沒有物品 {item}（模組版本不同？）");
                return null;
            }
            if (NeverOperate(item))
            {
                tableWarnings.Add($"medical.xml：<{where}> 的 {item} 是 bot 絕對不用的手術工具（截肢、摘器官、移植），整個術式不做");
                return null;
            }
            var state = ((string)e.Attribute("state") ?? "").Trim().ToIdentifier();
            if (!state.IsEmpty && !AfflictionPrefab.Prefabs.ContainsKey(state))
            {
                tableWarnings.Add($"medical.xml：<{where}> 沒有病症 {state}");
                return null;
            }
            var cures = Ids(e, "cures").Where(id =>
            {
                if (AfflictionPrefab.Prefabs.ContainsKey(id)) { return true; }
                tableWarnings.Add($"medical.xml：<{where}> 的 cures 沒有病症 {id}");
                return false;
            }).ToArray();
            var loaded = ((string)e.Attribute("loaded") ?? "").Trim().ToIdentifier();
            if (!loaded.IsEmpty && !ItemPrefab.Prefabs.ContainsKey(loaded))
            {
                tableWarnings.Add($"medical.xml：<{where}> 的 loaded 沒有物品 {loaded}（模組版本不同？）");
                return null;
            }
            return new OpStepRow
            {
                Item = item,
                State = state,
                Cures = cures,
                Loaded = loaded,
                Skill = Number(e, "skill", 0f),
                Safe = string.Equals((string)e.Attribute("safe"), "true", StringComparison.OrdinalIgnoreCase),
                Until = Number(e, "until", 1f),
                Repeat = Math.Max(1, (int)Number(e, "repeat", 1f)),
                Label = (string)e.Attribute("label") ?? item.Value,
            };
        }

        /// <summary>
        /// Lock on an opened patient (any incision, clamp, retraction or drilled bones on them): nobody's first aid uses
        /// what medical.xml's &lt;SurgeryRules lock&gt; lists (the suture would close them mid-operation, a cast or the
        /// needle can't go there). The operation itself applies its items directly and isn't affected.
        /// </summary>
        internal static void LockOpened(CharacterHealth health, Dictionary<Identifier, float> suitability)
        {
            var rules = SurgeryRules;
            if (rules == null || rules.Lock.Count == 0 || suitability.Count == 0) { return; }
            if (!health.GetAllAfflictions().Any(a => a.Strength > 0.1f && SurgicalStates.Contains(a.Identifier.Value))) { return; }
            foreach (var item in rules.Lock) { suitability.Remove(item); }
        }

        /// <summary>
        /// The affliction is one an operation says not to wait with (&lt;Operation awake="true"&gt;, from its strength on): a
        /// conscious bot walks to the bed for it.
        /// </summary>
        internal static bool AwakeOperation(Affliction a) =>
            a != null && Operations.Any(o => o.Awake && a.Strength >= o.From && o.Afflictions.Contains(a.Identifier));

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes wearoff&gt;): how soon an operation for this affliction at this strength should come (lower
        /// first): urgent ones (&lt;Operation urgent&gt;) by rank, then the others by rank; none written for it last. Review round 5
        /// (medical-r5-2): <paramref name="atLeast"/>, the strength a latched held sign counts as (Triage.Lapse.From).
        /// </summary>
        internal static int OpOrder(Affliction a, float atLeast = 0f)
        {
            int best = int.MaxValue;
            if (a == null) { return best; }
            float x = Math.Max(a.Strength, atLeast);
            foreach (var o in Operations)
            {
                if (x >= o.From && o.Afflictions.Contains(a.Identifier)) { best = Math.Min(best, (o.Urgent ? 0 : 1000) + o.Rank); }
            }
            return best;
        }

        /// <summary>
        /// An operation is written for this affliction at this strength (&lt;Operation from&gt;): surgery is its cure from
        /// there on, however little of it there is (a ruptured aorta is 1, a pneumothorax held by the needle 15). Review round 5
        /// (medical-r5-2): <paramref name="atLeast"/>, the strength a latched held sign counts as (Triage.Lapse.From).
        /// </summary>
        internal static bool Operated(Affliction a, float atLeast = 0f) =>
            a != null && Operations.Any(o => Math.Max(a.Strength, atLeast) >= o.From && o.Afflictions.Contains(a.Identifier));

        /// <summary>The operations' ids (afflictions, states, items) for the self-test's "ids exist" check.</summary>
        internal static IEnumerable<string> OperationIds() =>
            operations.SelectMany(o => o.Afflictions.Concat(o.Without).Select(a => a.Value).Concat(o.Steps.SelectMany(s => new[] { s.Item.Value, s.State.Value, s.Loaded.Value }.Concat(s.Cures.Select(c => c.Value)))))
                .Concat(surgeryRules?.Open.SelectMany(s => new[] { s.Item.Value, s.State.Value }) ?? Enumerable.Empty<string>())
                .Where(s => s.Length > 0).Distinct();
    }
}
