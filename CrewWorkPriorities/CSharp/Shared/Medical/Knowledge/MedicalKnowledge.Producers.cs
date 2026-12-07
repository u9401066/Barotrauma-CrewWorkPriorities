using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What makes a state a step needs (the step engine is in MedicalKnowledge.Steps.cs), and how the reports name a
    /// step. Two sources: the items' own effects when applied to someone, read from their XML (a status effect of a
    /// component on use, success or treatment, on the patient or the limb, with nothing required inside and no condition:
    /// Neurotrauma's painkillers give "analgesia"; the component's own RequiredSkill goes with it), and medical.xml's
    /// &lt;Produce&gt; for what a mod's code adds (its bandage: "bandaged" on that limb). Only the states some entry asks
    /// for are looked for, so without such an entry (vanilla) nothing is scanned at all. Which makers a user may take:
    /// one it passes the check of for sure, none an overdose rules out, the gentlest first.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>What makes each state (as entries: the item, where it goes, what it needs itself).</summary>
        private static readonly Dictionary<Identifier, List<Remedy>> producers = new Dictionary<Identifier, List<Remedy>>();
        /// <summary>Every item that makes a state (a step's item is always one of them).</summary>
        private static readonly HashSet<Identifier> makerItems = new HashSet<Identifier>();
        /// <summary>The afflictions with an entry that needs a state first (requires one, or a check eased by one).</summary>
        private static readonly HashSet<Identifier> stepAfflictions = new HashSet<Identifier>();

        private static readonly string[] AppliedWhen = { "onuse", "onsuccess", "ontreatment" };
        private static readonly string[] OnPatient = { "usetarget", "character" }, OnLimb = { "limb", "alllimbs" };

        /// <summary>One maker per item and state: medical.xml's comes first, the scan doesn't repeat it. Never a banned item (2.20.5).</summary>
        private static void AddProducer(Remedy maker)
        {
            if (ItemBans.Banned(maker.Item)) { return; }
            if (!producers.TryGetValue(maker.For, out var list)) { producers[maker.For] = list = new List<Remedy>(); }
            if (list.Any(p => p.Item == maker.Item)) { return; }
            list.Add(maker);
        }

        /// <summary>What makes this state (medical.xml first, then the items' own effects).</summary>
        internal static IReadOnlyList<Remedy> ProducersOf(Identifier state)
        {
            Build();
            return producers.TryGetValue(state, out var list) ? list : (IReadOnlyList<Remedy>)Array.Empty<Remedy>();
        }

        /// <summary>
        /// The items whose own effects put a state some entry asks for on the patient when applied. A state on a limb only
        /// counts when the effect is on that limb (the bandage goes where it is put). The component's RequiredSkill (the
        /// highest, if several) becomes the maker's <see cref="Remedy.Skill"/>: Neurotrauma's opium 40, morphine 50,
        /// fentanyl 72.
        /// </summary>
        private static void ScanProducers()
        {
            // Surgery is never a step: what a surgical entry needs (drainage's case, an opened torso) isn't looked for.
            var wanted = new HashSet<Identifier>();
            foreach (var r in conditions.Values.SelectMany(c => c.Remedies).Where(r => r.Source != Source.Declared && r.Effect > 0f && !IsSurgical(r))
                .Concat(producers.Values.SelectMany(p => p)))
            {
                wanted.UnionWith(Split(r.Requires));
                if (Easable(r)) { wanted.UnionWith(Split(r.Eased)); }
            }
            wanted.ExceptWith(SurgicalStates.Select(s => s.ToIdentifier()));
            if (wanted.Count == 0) { return; }
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                if (!prefab.UseInHealthInterface || prefab.ConfigElement?.Element is not XElement root) { continue; }
                foreach (var component in root.Elements())
                {
                    string skill = null;
                    foreach (var effect in component.Elements().Where(e => Named(e, "StatusEffect")))
                    {
                        if (!AppliedWhen.Contains((Attr(effect, "type") ?? "").ToLowerInvariant())) { continue; }
                        var targets = (Attr(effect, "target") ?? "").ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                        bool patient = targets.Any(OnPatient.Contains), limb = targets.Any(OnLimb.Contains);
                        // Something has to be inside first (an analgesic tank in a bag valve mask), or it only works sometimes.
                        if ((!patient && !limb) || effect.Elements().Any(e => Named(e, "Conditional") || Named(e, "RequiredItem") || Named(e, "RequiredItems"))) { continue; }
                        foreach (var given in effect.Elements().Where(e => Named(e, "Affliction")))
                        {
                            var id = (Attr(given, "identifier") ?? "").ToIdentifier();
                            if (!wanted.Contains(id) || !AfflictionPrefab.Prefabs.TryGet(id, out var state) || (state.LimbSpecific && !limb)) { continue; }
                            if (!float.TryParse(Attr(given, "amount") ?? Attr(given, "strength"), NumberStyles.Float, CultureInfo.InvariantCulture, out float amount) || amount <= 0f) { continue; }
                            skill ??= OwnSkill(component);
                            AddProducer(new Remedy { Item = prefab.Identifier, For = id, Source = Source.Declared, Skill = skill, Note = "物品自己的效果" });
                        }
                    }
                }
            }
        }

        /// <summary>A component's RequiredSkill as "medical:50" (the highest level if several; empty: none).</summary>
        private static string OwnSkill(XElement component)
        {
            string best = "";
            float top = float.NegativeInfinity;
            foreach (var required in component.Elements().Where(e => Named(e, "RequiredSkill")))
            {
                string id = Attr(required, "identifier");
                if (string.IsNullOrWhiteSpace(id) || !float.TryParse(Attr(required, "level"), NumberStyles.Float, CultureInfo.InvariantCulture, out float level) || level <= top) { continue; }
                top = level;
                best = $"{id.Trim()}:{level.ToString(CultureInfo.InvariantCulture)}";
            }
            return best;
        }

        /// <summary>
        /// For the hot path (vanilla's rescuer asks about every affliction and every item every half second): the items
        /// that make a state, and the afflictions with an entry that needs one. A patient without such an affliction has
        /// no steps, and an item that makes nothing is never one.
        /// </summary>
        private static void IndexSteps()
        {
            makerItems.Clear();
            stepAfflictions.Clear();
            foreach (var makers in producers.Values) { makerItems.UnionWith(makers.Select(p => p.Item)); }
            foreach (var c in conditions.Values)
            {
                if (c.Remedies.Any(r => r.Source != Source.Declared && r.Effect > 0f && !IsSurgical(r) && (r.Requires.Length > 0 || Easable(r)))) { stepAfflictions.Add(c.Prefab.Identifier); }
            }
        }

        private static bool Named(XElement e, string name) => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

        /// <summary>An attribute whatever its case (the game reads them so).</summary>
        private static string Attr(XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

        /// <summary>
        /// What the item itself says it makes worse (its negative SuitableTreatment values, summed: Neurotrauma's morphine
        /// 40, opium 50, fentanyl 70).
        /// </summary>
        internal static float Harm(Identifier item) =>
            ItemPrefab.Prefabs.TryGet(item, out var prefab) && ItemCatalog.Of(prefab) is ItemFacts facts ? -facts.Treats.Values.Where(v => v < 0f).Sum() : 0f;

        /// <summary>A maker's step is worth a little less the more it harms, so of two that do it vanilla takes the gentler.</summary>
        private static float Gentle(Identifier item) => 1f / (1f + Harm(item) / 1000f);

        /// <summary>The maker may be used there by this user: not avoided, a skill it could have, no overdose ruling it out.</summary>
        private static bool MakerAllowed(Remedy p, Character user, CharacterHealth health, Limb place) =>
            Avoided(p.Item, place?.type) == null && CouldUse(p, user) && !FirstAidRules.OpiateBlocked(health, p.Item);

        /// <summary>The user passes the maker's check now: a strict one as any strict entry, any other for sure (<see cref="Sure"/>).</summary>
        private static bool MakerSure(Remedy p, Character user, CharacterHealth health) => p.Strict ? Skilled(p, user, health) : Sure(p, user);

        /// <summary>
        /// For cwp_medical and the self-test: each entry for this affliction that needs a state first (requires it, or its
        /// check is eased by it), with what makes it (none known: the reports say "要先有 …"). Surgery is no step.
        /// </summary>
        internal static List<(Remedy Then, Identifier State, bool Eases, IReadOnlyList<Remedy> Makers)> Prerequisites(Identifier affliction)
        {
            var list = new List<(Remedy, Identifier, bool, IReadOnlyList<Remedy>)>();
            foreach (var r in Of(affliction)?.Remedies ?? new List<Remedy>())
            {
                if (r.Source == Source.Declared || r.Effect <= 0f || IsSurgical(r)) { continue; }
                foreach (var state in Split(r.Requires)) { list.Add((r, state, false, ProducersOf(state))); }
                if (!Easable(r)) { continue; }
                foreach (var state in Split(r.Eased)) { list.Add((r, state, true, ProducersOf(state))); }
            }
            return list;
        }

        /// <summary>
        /// For the reports: what has to come first for this entry where the affliction is ("下一步：先用 繃帶（Bandaged），
        /// 再用 石膏"), or why that can't be done ("要先有 Bandaged（船上沒有 繃帶）才能用 石膏"). Brief: the passenger report.
        /// </summary>
        private static string FirstNeed(Remedy r, CharacterHealth health, Affliction a, Character medic, bool brief)
        {
            var place = a.Prefab.LimbSpecific ? health.GetAfflictionLimb(a) : null;
            var on = Present(health, place).ToList();
            var states = Split(r.Requires).Where(id => !on.Any(x => x.Identifier == id)).ToList();
            return Need(states.Count > 0 ? states : Split(r.Requires).ToList(), r, place, health, medic, brief, "、");
        }

        /// <summary>
        /// For the reports: a strict entry this medic can't use now. Too little skill even with what eases it ("扳手 要技能
        /// medical:60（有 Analgesia 時 30）"), or enough with it: then what makes it is the next step.
        /// </summary>
        private static string SkillNeed(Remedy r, CharacterHealth health, Affliction a, Character medic, bool brief)
        {
            string item = brief ? ShortName(r.Item) : ItemName(r.Item);
            string eased = Easable(r) ? $"（有 {string.Join(" 或 ", Split(r.Eased).Select(Name))} 時 {r.EasedSkill:0}）" : "";
            if (!Easable(r) || !CouldUse(r, medic)) { return brief ? $"{item}要技能 {r.Skill}{eased}" : $"{item} 要技能 {r.Skill}{eased}"; }
            return Need(Split(r.Eased).ToList(), r, a.Prefab.LimbSpecific ? health.GetAfflictionLimb(a) : null, health, medic, brief, " 或 ");
        }

        /// <summary>
        /// The next step as the step engine would take it for this medic: a maker it is sure of, can get and no overdose
        /// rules out; else why not (an opiate overdose, the maker's own skill, none to get).
        /// </summary>
        private static string Need(List<Identifier> states, Remedy r, Limb place, CharacterHealth health, Character medic, bool brief, string join)
        {
            string what = string.Join(join, states.Select(Name));
            string item = brief ? ShortName(r.Item) : ItemName(r.Item);
            var makers = states.SelectMany(s => ProducersOf(s)).Where(p => Avoided(p.Item, place?.type) == null && CouldUse(p, medic)).ToList();
            if (makers.Count == 0) { return brief ? $"要先有{what}" : $"要先有 {what} 才能用 {item}"; }
            string Names(IEnumerable<Remedy> list) => string.Join("、", list.Select(p => p.Item).Distinct().Take(2).Select(id => brief ? ShortName(id) : ItemName(id)));
            var sure = makers.Where(p => MakerSure(p, medic, health)).ToList();
            var allowed = sure.Where(p => !FirstAidRules.OpiateBlocked(health, p.Item)).ToList();
            var ready = allowed.Where(p => Stocked(p.Item, medic, health.Character)).OrderByDescending(p => Gentle(p.Item)).ToList();
            if (ready.Count > 0) { return brief ? $"先用{Names(ready)}再用{item}" : $"下一步：先用 {Names(ready)}（{what}），再用 {item}"; }
            if (sure.Count > 0 && allowed.Count == 0) { return brief ? $"鴉片類中毒，暫時不能用{Names(sure)}" : $"鴉片類藥物中毒，暫時不能用 {Names(sure)}（{what}），之後才能用 {item}"; }
            if (sure.Count == 0)
            {
                var easiest = makers.OrderBy(p => SkillCheck(p, out _, out float level) ? level : 0f).First();
                return brief ? $"要先有{what}（{ShortName(easiest.Item)}要技能 {easiest.Skill}）" : $"要先有 {what}（{ItemName(easiest.Item)} 要技能 {easiest.Skill}）才能用 {item}";
            }
            return brief ? $"要先有{what}（缺{Names(allowed)}）" : $"要先有 {what}（船上沒有或拿不到 {Names(allowed)}）才能用 {item}";
        }
    }
}
