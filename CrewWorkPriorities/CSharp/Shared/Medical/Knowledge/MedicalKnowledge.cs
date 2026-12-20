using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 醫療知識 (medical knowledge): every affliction the game knows (vanilla, Neurotrauma, any mod), what it is, and what
    /// treats it, with where that came from. Built once per round from: the items' own declared treatments
    /// (SuitableTreatment, as vanilla bots use them), CWP's table in medical.xml (for what a mod keeps in code, such as
    /// Neurotrauma's casts, surgery and drainage: only the packs whose mod is enabled), and what Neurotrauma tells at
    /// run time (what suture and drainage close, its blood packs and wrenches). medical.xml also says what isn't a
    /// problem (&lt;Ignore&gt;: a trial drug's state, a good gene) and what only a hospital cures (&lt;Chronic&gt;: a mission
    /// patient's illness), and what an item makes that a later step needs (&lt;Produce&gt;: Neurotrauma's treatments are
    /// trees, a bandage before the cast). A reusable device counts aboard whatever its condition, a cooldown for
    /// Neurotrauma's AED and AutoPulse. How bots use it is in the other parts; cwp_medical shows it all, including the
    /// afflictions nothing is known to treat.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        internal static Module Register() => new Module("醫療知識")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Medical", Settings.Load) },
            Patches = p =>
            {
                p.Patch(typeof(AfflictionPrefab), nameof(AfflictionPrefab.RefreshTreatmentSuitabilities), typeof(MedicalKnowledge), postfix: nameof(RefreshPostfix));
                p.Patch(typeof(AfflictionPrefab), nameof(AfflictionPrefab.GetTreatmentSuitability), typeof(MedicalKnowledge), postfix: nameof(SuitabilityPostfix), args: new[] { typeof(Item) });
                // 2.22.6 K2 (SPEC-2.22.6 §3.9): RescueDonePostfix is called from the merged CheckObjectiveState patch (RescuePatches).
            }
        };

        public enum Source { Declared, Table, Neurotrauma, Learned, Derived }

        private static readonly string[] SourceNames = { "物品宣告", "medical.xml", NtContract.ModName, "觀察學到", "自動判讀" };

        /// <summary>One way to treat an affliction: an item, under what conditions.</summary>
        internal sealed partial class Remedy
        {
            public Identifier Item;
            /// <summary>How well it works (vanilla's suitability scale; negative: it makes it worse).</summary>
            public float Effect;
            public Source Source;
            /// <summary>Where it goes ("torso", "arms,legs"…; empty: anywhere, or the affliction's own limb).</summary>
            public string Limb = "";
            /// <summary>Afflictions that have to be there first / mustn't be (comma-separated ids).</summary>
            public string Requires = "", Forbids = "";
            /// <summary>
            /// What shows it was given already and still works (a drug's marker, a cast): not given again meanwhile, and the
            /// reports say to wait. Unlike <see cref="Forbids"/>, which is what it mustn't be used with (a stroke).
            /// </summary>
            public string Given = "";
            /// <summary>
            /// <see cref="Given"/> is looked for on the whole patient, not only where it goes (Neurotrauma's broken ribs and
            /// neck stop doing harm with a bandage on any limb).
            /// </summary>
            public bool GivenAnywhere;
            /// <summary>
            /// Only where one of these is (comma-separated ids), else it isn't needed there: unlike <see cref="Requires"/> no
            /// step makes them (a dirty bandage only harms a limb with a wound or an infection).
            /// </summary>
            public string IfAny = "";
            /// <summary>"medical:40", "surgery:30": the skill check it makes (failing can hurt).</summary>
            public string Skill = "";
            /// <summary>Failing the check wastes it (a cast): only someone with the whole <see cref="Skill"/> uses it.</summary>
            public bool Strict;
            /// <summary>
            /// With one of these on the patient (at least <see cref="EasedFrom"/>) the check is only <see cref="EasedSkill"/>
            /// (Neurotrauma's wrench on a dislocation: 60, or 30 with a painkiller working). A strict entry then has a step
            /// first for someone in between: what makes one of these.
            /// </summary>
            public string Eased = "";
            public float EasedSkill;
            /// <summary>In the port checklist's medical kit (false: the checklist counts it already, bandages).</summary>
            public bool Kit = true;
            /// <summary>How many the kit wants aboard (kit="4"; 0: as many as &lt;Medical kit&gt; says for every item).</summary>
            public int KitNeed;
            /// <summary>Only buys time; the real treatment comes after (<see cref="Then"/>).</summary>
            public bool Temporary;
            public string Then = "", Note = "";
            /// <summary>The affliction it is for (set when added).</summary>
            public Identifier For;
            /// <summary>Only from this strength of <see cref="For"/> on (blood only from 40 blood loss)…</summary>
            public float From;
            /// <summary>Only up to this strength of <see cref="For"/> (0: no limit; antibiotics clear an infection up to 20).</summary>
            public float UpTo;
            /// <summary>Only a caregiver (the medic or the acting medic) uses it (mannitol: anyone else only does harm).</summary>
            public bool MedicOnly;
            /// <summary>…unless one of these is there (fibrillation, cardiac arrest).</summary>
            public string OrWith = "";
            /// <summary>The item does nothing below this condition (Neurotrauma's ice pack below 25); 0: any.</summary>
            public float MinCondition;

            /// <summary>The same rule for another item (another of Neurotrauma's wrenches).</summary>
            public Remedy CopyFor(Identifier item, Source source)
            {
                var copy = (Remedy)MemberwiseClone();
                copy.Item = item;
                copy.Source = source;
                return copy;
            }
        }

        /// <summary>What CWP knows about one affliction.</summary>
        internal sealed class Condition
        {
            public AfflictionPrefab Prefab;
            /// <summary>The content package that defines it, or the mod that registered it with Neurotrauma.</summary>
            public string Mod;
            /// <summary>Not shown when looking at someone else's health; a scanner or analyser may show it.</summary>
            public bool Hidden;
            public bool ScannerShows;
            /// <summary>Neurotrauma: a symptom of something else, not a condition of its own.</summary>
            public bool Symptom;
            /// <summary>
            /// The most vitality it takes (0 outside a round: vanilla only loads afflictions' effects when a round starts,
            /// and clears them when it ends).
            /// </summary>
            public float Danger => Prefab.Effects.Select(e => e.MaxVitalityDecrease * (e.MultiplyByMaxVitality ? 100f : 1f)).DefaultIfEmpty(0f).Max();
            /// <summary>Worth treating: it costs vitality, or someone can see or detect it (else mostly a mod's internal state).</summary>
            public bool Matters => !Symptom && (Danger > 0f || !Hidden || ScannerShows || Analyzer);
            /// <summary>Neurotrauma's blood analyser shows it.</summary>
            public bool Analyzer;
            public readonly List<Remedy> Remedies = new List<Remedy>();
        }

        private static readonly Dictionary<Identifier, Condition> conditions = new Dictionary<Identifier, Condition>();
        private static readonly List<(Identifier Item, string Limb, string Why)> avoid = new List<(Identifier, string, string)>();
        private static readonly List<(string Id, string Steps, string Note)> procedures = new List<(string, string, string)>();
        /// <summary>medical.xml &lt;Hold&gt;: while one of these is on someone, nobody treats them (a stasis bag).</summary>
        private static readonly List<(Identifier Affliction, string Why, Identifier[] Items)> holds = new List<(Identifier, string, Identifier[])>();
        /// <summary>medical.xml &lt;Ignore&gt;: not a problem worth naming (a trial drug's state, a gene), and why.</summary>
        private static readonly Dictionary<Identifier, string> ignored = new Dictionary<Identifier, string>();
        /// <summary>medical.xml &lt;Chronic&gt;: nothing aboard cures it (a mission patient's illness); what to say instead.</summary>
        private static readonly Dictionary<Identifier, string> chronic = new Dictionary<Identifier, string>();
        private static readonly List<string> tableWarnings = new List<string>();
        /// <summary>Neurotrauma's blood packs (asked once per round: first aid asks about every item it considers).</summary>
        private static readonly HashSet<Identifier> bloodPacks = new HashSet<Identifier>();
        private static bool built;

        public static void Reset()
        {
            built = false;
            leftoverSaid.Clear();
            added.Clear();
            dropped.Clear();
            cared.Clear();
            ResetSteps();
            EffectScan.Reset();
        }

        public static IReadOnlyDictionary<Identifier, Condition> Conditions
        {
            get
            {
                Build();
                return conditions;
            }
        }

        public static Condition Of(Identifier affliction) => Conditions.TryGetValue(affliction, out var c) ? c : null;

        private static void Build()
        {
            if (built && !FixesChanged()) { return; }
            built = true;
            conditions.Clear();
            avoid.Clear();
            procedures.Clear();
            holds.Clear();
            ignored.Clear();
            chronic.Clear();
            chronicFrom.Clear();
            tableWarnings.Clear();
            bloodPacks.Clear();
            producers.Clear();
            ResetSalvage();
            ResetBeds();
            devices.Clear();
            ResetDerived();
            ResetBans();
            try
            {
                foreach (var prefab in AfflictionPrefab.Prefabs)
                {
                    if (prefab.IsBuff) { continue; }
                    var nt = NtBridge.Affliction(prefab.Identifier.Value); // null without its assembly (2.22.10, §3.10)
                    conditions[prefab.Identifier] = new Condition
                    {
                        Prefab = prefab,
                        Mod = NtBridge.AfflictionMod(prefab.Identifier.Value) ?? prefab.ContentPackage?.Name ?? "?",
                        Hidden = prefab.ShowIconToOthersThreshold > prefab.MaxStrength,
                        ScannerShows = prefab.ShowInHealthScannerThreshold <= prefab.MaxStrength,
                        Symptom = nt?.Symptom == true,
                    };
                }
                if (NtBridge.Present) // R37 nt-presence: what its blood analyser shows, from its own item code
                {
                    foreach (var id in NtBridge.AnalyzerShows())
                    {
                        if (conditions.TryGetValue(id.ToIdentifier(), out var shown)) { shown.Analyzer = true; }
                    }
                }
                AddDeclared();
                LoadTable();
                if (NtBridge.Present) { AddNeurotrauma(); } // R37 nt-presence: the rows its own code needs (suture, drainage, its registries)
                AddDerived(); // what declares nothing and has no row: by its own effects
                VerifyDeclared(); // 2.21.1: what the items' own effects don't back
                // Last: only the states the entries above ask for are looked for in the items.
                ScanProducers();
                IndexSteps();
            }
            catch (Exception e) { ModLog.Error("MedicalKnowledge.Build", e); }
        }

        /// <summary>The items' own SuitableTreatment entries (by affliction id or type), as vanilla bots read them.</summary>
        private static void AddDeclared()
        {
            foreach (var item in ItemPrefab.Prefabs)
            {
                if (ItemCatalog.Of(item) is not ItemFacts facts) { continue; }
                foreach (var pair in facts.Treats)
                {
                    foreach (var c in conditions.Values)
                    {
                        if (c.Prefab.Identifier != pair.Key && c.Prefab.AfflictionType != pair.Key) { continue; }
                        Add(c, new Remedy { Item = item.Identifier, Effect = pair.Value, Source = Source.Declared });
                    }
                }
            }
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
        /// Adds the remedy unless that item from that source is there already (one item's different cases: <see cref="SameCase"/>) or it is banned (2.20.5).
        /// </summary>
        private static void Add(Condition c, Remedy remedy)
        {
            remedy.For = c.Prefab.Identifier;
            if (c.Remedies.Any(r => r.Item == remedy.Item && r.Source == remedy.Source && (r.Source != Source.Table || SameCase(r, remedy)))) { return; }
            if (!Banned(c, remedy)) { c.Remedies.Add(remedy); }
        }

        /// <summary>
        /// Two entries for the same item and affliction are the same case (the second is a repeat): the same strengths,
        /// limb and requirements. Plastiseal on a burn up to 50 and, on an opened limb, on one above 50 are two cases.
        /// Checked by cwp:selftest.
        /// </summary>
        internal static bool SameCase(Remedy a, Remedy b) => a.From == b.From && a.UpTo == b.UpTo && a.Limb == b.Limb && a.Requires == b.Requires;

        /// <summary>The ways known to treat it, best first (only those that help).</summary>
        public static IEnumerable<Remedy> RemediesFor(Identifier affliction) =>
            Of(affliction)?.Remedies.Where(r => r.Effect > 0f).OrderByDescending(r => r.Effect) ?? Enumerable.Empty<Remedy>();

        /// <summary>Why nobody should treat this patient now (medical.xml &lt;Hold&gt;), or null.</summary>
        public static string OnHold(Character patient)
        {
            Build();
            if (holds.Count == 0 || patient?.CharacterHealth == null) { return null; }
            foreach (var a in patient.CharacterHealth.GetAllAfflictions())
            {
                if (a.Strength <= 0.1f) { continue; }
                foreach (var (id, why, _) in holds) { if (a.Identifier == id) { return why; } }
            }
            return null;
        }

        /// <summary>Not a problem worth naming (medical.xml &lt;Ignore&gt;).</summary>
        internal static bool Ignored(Identifier affliction)
        {
            Build();
            return ignored.ContainsKey(affliction);
        }

        /// <summary>What to say about it instead of a treatment (medical.xml &lt;Chronic&gt;), or null.</summary>
        internal static string Chronic(Identifier affliction)
        {
            Build();
            return chronic.TryGetValue(affliction, out var note) ? note : null;
        }

        /// <summary>What was wrong in medical.xml (for the self-test; cwp_medical lists them too).</summary>
        internal static IReadOnlyList<string> TableWarnings
        {
            get
            {
                Build();
                return tableWarnings;
            }
        }

        /// <summary>Never use this item there (medical.xml &lt;Avoid&gt;): why, or null.</summary>
        public static string Avoided(Identifier item, LimbType? limb)
        {
            Build();
            foreach (var (id, where, why) in avoid)
            {
                if (id == item && (where.Length == 0 || (limb.HasValue && LimbMatches(where, limb.Value)))) { return why; }
            }
            return null;
        }

        /// <summary>"torso", "head", "arms", "legs", "leftarm"…, comma-separated.</summary>
        internal static bool LimbMatches(string where, LimbType limb)
        {
            foreach (var part in where.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                switch (part.ToLowerInvariant())
                {
                    case "arms": if (limb is LimbType.LeftArm or LimbType.RightArm or LimbType.LeftHand or LimbType.RightHand or LimbType.LeftForearm or LimbType.RightForearm) { return true; } break;
                    case "legs": if (limb is LimbType.LeftLeg or LimbType.RightLeg or LimbType.LeftFoot or LimbType.RightFoot or LimbType.LeftThigh or LimbType.RightThigh) { return true; } break;
                    default: if (Enum.TryParse(part, ignoreCase: true, out LimbType named) && named == limb) { return true; } break;
                }
            }
            return false;
        }

        /// <summary>
        /// The limb a limb health is named after, as Neurotrauma names it (HF.NormalizeLimbType): vanilla's
        /// GetAfflictionLimb returns the first limb of that health in ragdoll order, which for a leg is the thigh.
        /// </summary>
        internal static LimbType MainLimb(LimbType limb) => limb switch
        {
            LimbType.LeftHand or LimbType.LeftForearm => LimbType.LeftArm,
            LimbType.RightHand or LimbType.RightForearm => LimbType.RightArm,
            LimbType.LeftThigh or LimbType.LeftFoot => LimbType.LeftLeg,
            LimbType.RightThigh or LimbType.RightFoot => LimbType.RightLeg,
            LimbType.Waist => LimbType.Torso,
            _ => limb,
        };
    }
}
