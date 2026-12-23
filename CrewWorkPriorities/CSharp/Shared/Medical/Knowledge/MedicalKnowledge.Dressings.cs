// 2.26.0 (package E, X2): medical.xml's dressings: <Dressing affliction from under fresh> (when a bandage or a cast is old, what under it
// still needs it) and <Undress item takes skill> (what takes them off, what goes along, the check a caregiver has to pass for sure). What a
// dressing holds is not written a second time: it is read from the <Treat given requires givenanywhere> rows, so broken ribs, a broken neck,
// a dislocation and a fracture under its cast keep what they have. The rule is DressingRules (Domain/Medical); the ward round carries it
// out (Rounds.Dressings.cs).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The old dressings of a patient and what this caregiver can do about them (2.26.0, X2).</summary>
    internal static partial class MedicalKnowledge
    {
        internal static partial class Settings
        {
            /// <summary>On the ward round old bandages and the casts of healed limbs come off (false: 2.25.2, they stay for good).</summary>
            public static bool Dressings = true;

            private static void LoadDressings(SectionReader r) => Dressings = r.Bool("dressings", true);
        }

        private static readonly List<DressingKind> dressingKinds = new List<DressingKind>();
        private static readonly List<DressingTool> dressingTools = new List<DressingTool>();
        /// <summary>What the dressings hold, from the table's own rows (null: not asked since the table was read).</summary>
        private static List<DressingHold> dressingHolds;
        /// <summary>The six limbs a dressing can be on, the legs first: only they slow a walker by a cast.</summary>
        private static readonly int[] DressedLimbs =
            { (int)LimbType.LeftLeg, (int)LimbType.RightLeg, (int)LimbType.LeftArm, (int)LimbType.RightArm, (int)LimbType.Torso, (int)LimbType.Head };

        private static void ResetDressings()
        {
            dressingKinds.Clear();
            dressingTools.Clear();
            dressingHolds = null;
        }

        /// <summary>&lt;Dressing affliction="…" from="…" under="…" fresh="…" note /&gt;; without from it is never old itself, a tool may only take it along.</summary>
        private static void DressingElement(XElement e)
        {
            string fresh = ((string)e.Attribute("fresh") ?? "").Trim();
            foreach (var id in Afflictions(e))
            {
                dressingKinds.Add(new DressingKind { Id = id.Value, From = Number(e, "from", 0f), Under = Ids(e, "under").Select(i => i.Value).ToArray(), Fresh = fresh });
            }
        }

        /// <summary>&lt;Undress item="…" takes="…" skill="…" note /&gt;: a tool that takes these off a limb, all at once; tried in the order written.</summary>
        private static void UndressElement(XElement e)
        {
            foreach (var id in Ids(e, "item"))
            {
                if (!ItemPrefab.Prefabs.ContainsKey(id)) { tableWarnings.Add($"medical.xml：<Undress> 沒有物品 {id}（模組版本不同？）"); continue; }
                dressingTools.Add(new DressingTool { Item = id.Value, Takes = Ids(e, "takes").Select(i => i.Value).ToArray(), Skill = Number(e, "skill", 0f) });
            }
        }

        /// <summary>
        /// What the table's own rows need a dressing for: what shows a treatment is on (a bandage on the ribs, the cast on a fracture), and
        /// what one asks for first (the bandage under a cast).
        /// </summary>
        private static List<DressingHold> Holds()
        {
            if (dressingHolds != null) { return dressingHolds; }
            var takes = dressingTools.SelectMany(t => t.Takes).Select(i => i.ToIdentifier()).ToHashSet();
            dressingHolds = new List<DressingHold>();
            foreach (var r in conditions.Values.SelectMany(c => c.Remedies).Where(r => r.Source == Source.Table && r.Effect > 0f))
            {
                var by = Split(r.Given).Concat(Split(r.Requires)).Where(takes.Contains).Select(i => i.Value).Distinct().ToArray();
                if (by.Length > 0) { dressingHolds.Add(new DressingHold(r.For.Value, by, r.GivenAnywhere)); }
            }
            return dressingHolds;
        }

        /// <summary>
        /// What <paramref name="medic"/> can do now about the old dressings of <paramref name="patient"/>, into <paramref name="into"/>: only with
        /// a tool on it (the item, or a surgical kit that stands in for it) whose check it passes for sure, since a failed one cuts the patient.
        /// Returns the limb whose dressing could come off if it had such a tool (null: none).
        /// </summary>
        internal static LimbType? OldDressings(Character patient, Character medic, List<DressingStep> into)
        {
            Build();
            into.Clear();
            var health = patient?.CharacterHealth;
            if (health == null || medic == null || dressingKinds.Count == 0 || dressingTools.Count == 0) { return null; }
            var marks = new List<BodyMark>();
            bool any = false;
            foreach (var a in health.GetAllAfflictions())
            {
                if (a.Strength <= 0f) { continue; }
                var limb = a.Prefab.LimbSpecific && health.GetAfflictionLimb(a) is Limb at ? Surgery.Normalise(at.type) : LimbType.None;
                marks.Add(new BodyMark(a.Identifier.Value, a.Strength, (int)limb));
                any |= limb != LimbType.None && dressingKinds.Any(k => k.From > 0f && a.Strength >= k.From && a.Identifier == k.Id);
            }
            if (!any) { return null; }
            float skill = medic.GetSkillLevel(Tags.MedicalSkill);
            int lacking = DressingRules.Plan(marks, DressedLimbs, dressingKinds, dressingTools, Holds(), t => skill >= t.Skill && Surgery.AtHand(medic, t.Item.ToIdentifier()), into);
            return lacking == 0 ? (LimbType?)null : (LimbType)lacking;
        }

        /// <summary>The tools of &lt;Undress&gt; this caregiver could use, by name (the round's note that one is missing).</summary>
        internal static string UndressTools(Character medic) =>
            string.Join("、", dressingTools.Where(t => medic.GetSkillLevel(Tags.MedicalSkill) >= t.Skill).Select(t => ShortName(t.Item.ToIdentifier())));
    }
}
