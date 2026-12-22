// 2.22.10.2 K4 (SPEC-2.22.10.2 §2 K4.1; the scope proposal's WP-C items 2 and 5): Neurotrauma's and the items' own data as
// the source. AddNeurotrauma and its gates moved here from MedicalKnowledge.cs (unchanged). New: the skill a medical.xml row
// needs comes from the item's own SkillRequirementHint (vanilla ItemPrefab.SkillRequirementHints, read from
// <SkillRequirementHint identifier level>; the official source's ItemPrefab.cs), medical.xml only where it is stricter; and a
// variant (ItemPrefab.VariantOf) of an item Neurotrauma runs code for, that has no code of its own and only that inherited
// declaration, is never used to treat (it replaces the per-item <Avoid> rows of 2.20.5). Ref R153: ItemPrefab.cs
// SkillRequirementHint, SkillRequirementHints, VariantOf.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The medical knowledge's Neurotrauma rows, the items' own skill hints, and the inherited-declaration rule.</summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>
        /// One medical.xml row's skill against the item's hint, for cwp_medical's old-vs-new table: the row's own value
        /// (empty: none written), the item's hint (empty: none) and the value used.
        /// </summary>
        private static readonly List<(Identifier Item, Identifier For, string Row, string Hint, string Used)> skillHints = new List<(Identifier, Identifier, string, string, string)>();
        /// <summary>Variants with only an inherited declaration (<see cref="FindInherited"/>): why they aren't used.</summary>
        private static readonly Dictionary<Identifier, string> inherited = new Dictionary<Identifier, string>();

        /// <summary>From Build: the lists above start over.</summary>
        private static void ResetNtData()
        {
            skillHints.Clear();
            inherited.Clear();
        }

        /// <summary>
        /// Entries of Neurotrauma's suture and drainage tables that only count with one of its settings (NTItemsData;
        /// NT_HardmodeAorticRupture keeps suture from closing an aortic rupture). Kept when the setting (false when missing)
        /// equals When. The tamponade changed twice: 2.0.13 suture with the setting off and drainage with it on; 2.0.14h1
        /// both with it off; 2.0.18 drainage with it off, suture only with it on ("Open / Close Surgery" cures it). This is
        /// 2.0.18's; until 2.20.1 it was 2.0.13's, which hid the drainage that works by default.
        /// </summary>
        private static readonly (string Affliction, bool Drainage, string Setting, bool When)[] NeurotraumaGates =
        {
            ("tamponade", false, "NT_OpenCloseTamponade", true),
            ("tamponade", true, "NT_OpenCloseTamponade", false),
            ("aorticrupture", false, "NT_HardmodeAorticRupture", false),
        };

        private static bool Gated(string affliction, bool drainage) =>
            NeurotraumaGates.Any(g => g.Affliction == affliction && g.Drainage == drainage && (NtBridge.Setting(g.Setting) is true) != g.When);

        /// <summary>
        /// What Neurotrauma says at run time: suture and drainage tables, blood packs, wrenches. Its tables' own conditions
        /// are code CWP can't read; what they share is the skin opened and held back there (retractedskin). A drainage
        /// entry's Case is what must be there for it, which for Neurotrauma's own is the affliction itself.
        /// </summary>
        private static void AddNeurotrauma()
        {
            foreach (var (affliction, _) in NtBridge.Clears(drainage: false))
            {
                if (!Gated(affliction, drainage: false) && conditions.TryGetValue(affliction.ToIdentifier(), out var c))
                {
                    Add(c, new Remedy { Item = "suture".ToIdentifier(), Effect = 100f, Source = Source.Neurotrauma, Requires = "retractedskin", Note = "開刀撐開後縫合時清除（一般傷口另有物品自己的宣告）" });
                }
            }
            foreach (var (affliction, required) in NtBridge.Clears(drainage: true))
            {
                if (Gated(affliction, drainage: true) || !conditions.TryGetValue(affliction.ToIdentifier(), out var c)) { continue; }
                // With only the Case required (the affliction itself) drainage "held" on a closed chest, was picked over the
                // needle (100 against 60) and did nothing, every 2 s (Neurotrauma neither drains then nor uses it up).
                string requires = required.Length > 0 && required != affliction ? $"retractedskin,{required}" : "retractedskin";
                Add(c, new Remedy { Item = "drainage".ToIdentifier(), Effect = 100f, Source = Source.Neurotrauma, Limb = "torso", Requires = requires, Note = "引流：軀幹開刀撐開後" });
            }
            foreach (var pack in NtBridge.BloodPacks()) { bloodPacks.Add(pack.ToIdentifier()); }
            if (conditions.TryGetValue("bloodloss".ToIdentifier(), out var bloodloss))
            {
                foreach (var pack in bloodPacks)
                {
                    Add(bloodloss, new Remedy { Item = pack, Effect = 100f, Source = Source.Neurotrauma, From = 40f, OrWith = "fibrillation,cardiacarrest",
                        Note = "血型要相容；失血 40 以上（或心室顫動、心跳停止）才用，30–40 先打食鹽水" });
                }
            }
            if (conditions.TryGetValue("dislocation".ToIdentifier(), out var dislocation))
            {
                // Every wrench Neurotrauma knows (an add-on can add some) follows medical.xml's entry for one of them; without
                // one, its code (NTItemsData WrenchFunctionality): 60, 30 with a painkiller or adrenaline working, a chance
                // of skill/required, and failing breaks the limb, so only someone sure of it reduces.
                var wrenches = NtBridge.Wrenches().Select(w => w.ToIdentifier()).ToList();
                var rule = dislocation.Remedies.FirstOrDefault(r => r.Source == Source.Table && wrenches.Contains(r.Item)) ?? new Remedy
                {
                    Effect = 50f, Skill = "medical:60", Strict = true, Eased = "analgesia,afadrenaline", EasedSkill = 30f, Kit = false,
                    Note = "失敗會骨折；有止痛（或腎上腺素）時只要 30",
                };
                foreach (var wrench in wrenches)
                {
                    if (!ItemPrefab.Prefabs.ContainsKey(wrench) || dislocation.Remedies.Any(r => r.Item == wrench && r.Source == Source.Table)) { continue; }
                    Add(dislocation, rule.CopyFor(wrench, Source.Neurotrauma));
                }
            }
        }

        /// <summary>
        /// After LoadTable, before Neurotrauma's rows (its wrenches copy the wrench row): each medical.xml &lt;Treat&gt; row's
        /// skill. With none written the item's own hint is used (the medical one when it has several); with the same skill
        /// written the higher of the two (CWP keeps only its stricter values); another skill written (surgery:30 on the
        /// tweezers, for NT Surgery Plus) stays. Strict stays as written. Recorded for cwp_medical.
        /// </summary>
        private static void ApplySkillHints()
        {
            foreach (var c in conditions.Values)
            {
                foreach (var r in c.Remedies)
                {
                    if (r.Source != Source.Table || !ItemPrefab.Prefabs.TryGet(r.Item, out var prefab)) { continue; }
                    var hints = prefab.SkillRequirementHints;
                    if (hints.IsDefaultOrEmpty) { continue; }
                    bool written = SkillCheck(r, out var skill, out float level);
                    Identifier hintSkill = Identifier.Empty;
                    float hintLevel = 0f;
                    foreach (var h in hints)
                    {
                        if (h.Skill.IsEmpty || h.Level <= 0f) { continue; }
                        if (written ? h.Skill == skill : hintSkill.IsEmpty || h.Skill == Tags.MedicalSkill)
                        {
                            hintSkill = h.Skill;
                            hintLevel = h.Level;
                        }
                    }
                    string row = r.Skill;
                    string hint = hintSkill.IsEmpty ? "" : SkillText(hintSkill, hintLevel);
                    if (!written && !hintSkill.IsEmpty) { r.Skill = hint; }
                    else if (written && !hintSkill.IsEmpty && hintLevel > level) { r.Skill = hint; }
                    if (hint.Length == 0 && written) { hint = SkillText(hints[0].Skill, hints[0].Level); }
                    skillHints.Add((r.Item, c.Prefab.Identifier, row, hint, r.Skill));
                }
            }
        }

        /// <summary>"medical:40" (the format medical.xml's skill attribute and SkillCheck use).</summary>
        private static string SkillText(Identifier skill, float level) => $"{skill.Value}:{level.ToString("0.##", CultureInfo.InvariantCulture)}";

        /// <summary>
        /// Every variant (ItemPrefab.VariantOf, up the chain) of an item Neurotrauma runs code for that has no code of its own,
        /// declares a treatment and whose own effects back none of it (<see cref="Backed"/>): Neurotrauma's code only looks at
        /// the item's own identifier, so the inherited declaration does nothing (2.20.5's audit: wrenchdementonite,
        /// divingknifedementonite). Never used to treat (<see cref="Avoided"/>); still a tool and a weapon.
        /// </summary>
        private static void FindInherited()
        {
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                if (prefab.VariantOf.IsEmpty || Derivation.Coded(prefab.Identifier)) { continue; }
                if (ItemCatalog.Of(prefab) is not ItemFacts facts || !facts.Treats.Values.Any(v => v > 0f)) { continue; }
                var parent = CodedAncestor(prefab);
                if (parent.IsEmpty || BackedAny(prefab.Identifier, facts)) { continue; }
                inherited[prefab.Identifier] = $"繼承了 {ItemName(parent)} 的治療宣告，但 Neurotrauma 的程式只認 {parent} 這個 ID，它用了什麼都不會發生（繼承、沒有根據；用 {ItemName(parent)}）";
            }
        }

        /// <summary>The nearest ancestor (VariantOf, up to eight steps) Neurotrauma runs code for; empty: none.</summary>
        private static Identifier CodedAncestor(ItemPrefab prefab)
        {
            var id = prefab.VariantOf;
            for (int i = 0; i < 8 && !id.IsEmpty; i++)
            {
                if (Derivation.Coded(id)) { return id; }
                if (!ItemPrefab.Prefabs.TryGet(id, out var parent)) { break; }
                id = parent.VariantOf;
            }
            return Identifier.Empty;
        }

        /// <summary>One of the item's positive declarations is backed by its own effects on some loaded affliction it names.</summary>
        private static bool BackedAny(Identifier item, ItemFacts facts)
        {
            foreach (var (key, value) in facts.Treats)
            {
                if (value <= 0f) { continue; }
                foreach (var c in conditions.Values)
                {
                    if ((c.Prefab.Identifier == key || c.Prefab.AfflictionType == key) && Backed(item, c.Prefab)) { return true; }
                }
            }
            return false;
        }

        /// <summary>The variants never used to treat because their declaration is only inherited (item → why).</summary>
        internal static IReadOnlyDictionary<Identifier, string> Inherited
        {
            get
            {
                Build();
                return inherited;
            }
        }

        /// <summary>Each medical.xml row's skill: what the row says, the item's hint and what is used (cwp_medical, the NT contract check).</summary>
        internal static IReadOnlyList<(Identifier Item, Identifier For, string Row, string Hint, string Used)> SkillHints
        {
            get
            {
                Build();
                return skillHints;
            }
        }
    }
}
