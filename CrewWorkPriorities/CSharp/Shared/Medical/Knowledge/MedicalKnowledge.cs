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
    /// run time (what suture and drainage close, its blood packs and wrenches). Nothing here acts yet; cwp_medical shows
    /// it all, including the afflictions nothing is known to treat.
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
                p.Patch(typeof(AIObjectiveRescue), "CheckObjectiveState", typeof(MedicalKnowledge), postfix: nameof(RescueDonePostfix));
            }
        };

        public enum Source { Declared, Table, Neurotrauma, Learned }

        private static readonly string[] SourceNames = { "物品宣告", "medical.xml", "Neurotrauma", "觀察學到" };

        /// <summary>One way to treat an affliction: an item, under what conditions.</summary>
        internal sealed class Remedy
        {
            public Identifier Item;
            /// <summary>How well it works (vanilla's suitability scale; negative: it makes it worse).</summary>
            public float Effect;
            public Source Source;
            /// <summary>Where it goes ("torso", "arms,legs"…; empty: anywhere, or the affliction's own limb).</summary>
            public string Limb = "";
            /// <summary>Afflictions that have to be there first / mustn't be (comma-separated ids).</summary>
            public string Requires = "", Forbids = "";
            /// <summary>"medical:40", "surgery:30": the skill check it makes (failing can hurt).</summary>
            public string Skill = "";
            /// <summary>Only buys time; the real treatment comes after (<see cref="Then"/>).</summary>
            public bool Temporary;
            public string Then = "", Note = "";
            /// <summary>The affliction it is for (set when added).</summary>
            public Identifier For;
            /// <summary>Only from this strength of <see cref="For"/> on (blood only from 45 blood loss)…</summary>
            public float From;
            /// <summary>…unless one of these is there (fibrillation, cardiac arrest).</summary>
            public string OrWith = "";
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
        private static readonly List<string> tableWarnings = new List<string>();
        private static bool built;

        public static void Reset()
        {
            built = false;
            leftoverSaid.Clear();
            added.Clear();
            dropped.Clear();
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
            if (built) { return; }
            built = true;
            conditions.Clear();
            avoid.Clear();
            procedures.Clear();
            holds.Clear();
            tableWarnings.Clear();
            try
            {
                foreach (var prefab in AfflictionPrefab.Prefabs)
                {
                    if (prefab.IsBuff) { continue; }
                    var nt = NtBridge.Present ? NtBridge.Affliction(prefab.Identifier.Value) : null;
                    conditions[prefab.Identifier] = new Condition
                    {
                        Prefab = prefab,
                        Mod = (NtBridge.Present ? NtBridge.AfflictionMod(prefab.Identifier.Value) : null) ?? prefab.ContentPackage?.Name ?? "?",
                        Hidden = prefab.ShowIconToOthersThreshold > prefab.MaxStrength,
                        ScannerShows = prefab.ShowInHealthScannerThreshold <= prefab.MaxStrength,
                        Symptom = nt?.Symptom == true,
                    };
                }
                if (NtBridge.Present)
                {
                    foreach (var id in NtBridge.AnalyzerShows())
                    {
                        if (conditions.TryGetValue(id.ToIdentifier(), out var shown)) { shown.Analyzer = true; }
                    }
                }
                AddDeclared();
                LoadTable();
                if (NtBridge.Present) { AddNeurotrauma(); }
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

        /// <summary>What Neurotrauma says at run time: suture and drainage tables, blood packs, wrenches.</summary>
        private static void AddNeurotrauma()
        {
            foreach (var (affliction, _) in NtBridge.Clears(drainage: false))
            {
                if (conditions.TryGetValue(affliction.ToIdentifier(), out var c))
                {
                    Add(c, new Remedy { Item = "suture".ToIdentifier(), Effect = 100f, Source = Source.Neurotrauma, Requires = "retractedskin", Note = "開刀撐開後縫合時清除（一般傷口另有物品自己的宣告）" });
                }
            }
            foreach (var (affliction, required) in NtBridge.Clears(drainage: true))
            {
                if (conditions.TryGetValue(affliction.ToIdentifier(), out var c))
                {
                    Add(c, new Remedy { Item = "drainage".ToIdentifier(), Effect = 100f, Source = Source.Neurotrauma, Limb = "torso", Requires = required, Note = "引流：軀幹開刀撐開後" });
                }
            }
            if (conditions.TryGetValue("bloodloss".ToIdentifier(), out var bloodloss))
            {
                foreach (var pack in NtBridge.BloodPacks())
                {
                    Add(bloodloss, new Remedy { Item = pack.ToIdentifier(), Effect = 100f, Source = Source.Neurotrauma, From = 45f, OrWith = "fibrillation,cardiacarrest",
                        Note = "血型要相容；失血 45 以上（或心室顫動、心跳停止）才用，30–45 先打食鹽水" });
                }
            }
            if (conditions.TryGetValue("dislocation".ToIdentifier(), out var dislocation))
            {
                foreach (var wrench in NtBridge.Wrenches())
                {
                    Add(dislocation, new Remedy { Item = wrench.ToIdentifier(), Effect = 50f, Source = Source.Neurotrauma, Skill = "medical:60", Note = "失敗會骨折；先止痛可降到 30" });
                }
            }
        }

        /// <summary>Adds the remedy unless the same item from the same source is there already.</summary>
        private static void Add(Condition c, Remedy remedy)
        {
            remedy.For = c.Prefab.Identifier;
            if (c.Remedies.Any(r => r.Item == remedy.Item && r.Source == remedy.Source)) { return; }
            c.Remedies.Add(remedy);
        }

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

        private static string SourceName(Source s) => SourceNames[(int)s];
    }
}
