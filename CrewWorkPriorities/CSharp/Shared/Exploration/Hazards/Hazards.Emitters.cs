using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What an item aboard does to everyone near it (2.21.1 醫療 hotfix: not only radiation). Play 12-09: the captain put two
    /// Ignis Latex Canisters (Enhanced Armaments) in a medkit; out of a Containment Toolbox each one contaminates whoever is
    /// within 2 m every 5 s, the contamination turns into latex burns that never heal, and the crew stowed the medkit in
    /// the cargo hold and kept going there for medicine. 2.21.0 skipped every effect with a condition and only knew
    /// radiation sickness, so the canister was never found. Now (&lt;Hazards emitters&gt;):
    /// - an Always effect on nearby characters whose only conditions are "not in a container tagged X" (vanilla's
    ///   targetcontainer: only the container right above counts) is a source while the item isn't in such a container;
    /// - what it gives counts when it costs vitality, is radiation sickness, or is a marker whose own effects give
    ///   something that costs vitality (the contamination → the latex burn); a status tag that keeps that off (the CBRN
    ///   suit's "cbrnsuit") is checked by the game's own conditional, so a crewmate wearing one isn't kept out.
    /// </summary>
    internal static partial class Hazards
    {
        /// <summary>What an item prefab does to everyone near it, always (null in the cache: nothing).</summary>
        private sealed class SourceKind
        {
            public float Radius, PerSecond;
            /// <summary>What it gives directly (radiation sickness, the latex contamination).</summary>
            public Identifier Affliction;
            /// <summary>What does the harm when <see cref="Affliction"/> is only a marker (the latex burn; empty: the affliction itself).</summary>
            public Identifier Harm;
            public string What;
            /// <summary>A container tagged with one of these stops it (Enhanced Armaments' radiationshielding: the Containment Toolbox).</summary>
            public Identifier[] ShieldTags = Array.Empty<Identifier>();
            /// <summary>Whoever fails one of these (a status tag such as the CBRN suit's) gets no harm from the marker.</summary>
            public List<PropertyConditional> Guards = new List<PropertyConditional>();
            /// <summary>"Containment Toolbox、化學工作站": the items whose tags stop it (at most three).</summary>
            public string Shields = "";
        }

        /// <summary>
        /// The prefab's own effect on everyone near it wherever it is: an Always effect on nearby characters (per second: an
        /// interval's dose spread over it, by the chance of each affliction). Without &lt;Hazards emitters&gt;: only
        /// radiation sickness and no conditions at all (2.21.0).
        /// </summary>
        private static SourceKind KindOf(Item item)
        {
            if (testSources.Count > 0 && testSources.TryGetValue(item, out var test)) { return test; }
            if (sourceKinds.TryGetValue(item.Prefab, out var kind)) { return kind; }
            foreach (var component in item.Components)
            {
                if (component.statusEffectLists == null || !component.statusEffectLists.TryGetValue(ActionType.Always, out var effects)) { continue; }
                foreach (var e in effects)
                {
                    if (!e.HasTargetType(StatusEffect.TargetType.NearbyCharacters) || e.Range <= 0f) { continue; }
                    var shields = Array.Empty<Identifier>();
                    if (e.HasConditions && (!Settings.Emitters || (shields = ShieldTagsOf(e)) == null)) { continue; }
                    foreach (var group in e.Afflictions.Where(a => a?.Prefab != null && a.Strength > 0f && !a.Prefab.IsBuff).GroupBy(a => a.Identifier))
                    {
                        var given = group.First().Prefab;
                        AfflictionPrefab harm = null;
                        List<PropertyConditional> guards = null;
                        if (given.Identifier == Radiation) { harm = given; }
                        else if (!Settings.Emitters) { continue; }
                        else if (CostsVitality(given)) { harm = given; }
                        else if (!Feeds(given, out harm, out guards)) { continue; }
                        float rate = SourceRate(group.Sum(a => a.Strength * Math.Clamp(a.Probability, 0f, 1f)), e.Interval, e.disableDeltaTime);
                        if (kind != null && rate <= kind.PerSecond) { continue; }
                        kind = new SourceKind
                        {
                            Radius = Math.Min(e.Range, MaxRadius), PerSecond = rate, Affliction = given.Identifier, ShieldTags = shields,
                            Harm = harm == given ? Identifier.Empty : harm.Identifier,
                            What = harm == given ? given.Name.Value : $"{harm.Name.Value}（經由 {given.Name.Value}）",
                            Guards = guards ?? new List<PropertyConditional>(),
                            Shields = ShieldNames(shields),
                        };
                    }
                }
            }
            // 2.22.6 K2 (SPEC-2.22.6 §3.13, D-5.15): an item an adapter declared as an emitter (HazardEmitters), when the scan
            // above did not classify it. None is declared today (count 0): inert.
            if (kind == null && Settings.Emitters && HazardEmitters.Count > 0 && HazardEmitters.Of(item.Prefab.Identifier) is string word) { kind = DeclaredKind(item, word); }
            return sourceKinds[item.Prefab] = kind;
        }

        /// <summary>
        /// 2.22.6 K2: a declared emitter's reach and dose, from its own Always effects on nearby characters, whatever their
        /// conditions and whether what they give costs vitality (the adapter said it hurts): the strongest one, named with the
        /// declared word ("輻射"). Its "not in a container tagged X" conditions still shield it. Null: it has no such effect.
        /// </summary>
        private static SourceKind DeclaredKind(Item item, string word)
        {
            SourceKind kind = null;
            foreach (var component in item.Components)
            {
                if (component.statusEffectLists == null || !component.statusEffectLists.TryGetValue(ActionType.Always, out var effects)) { continue; }
                foreach (var e in effects)
                {
                    if (!e.HasTargetType(StatusEffect.TargetType.NearbyCharacters) || e.Range <= 0f) { continue; }
                    var shields = e.HasConditions ? ShieldTagsOf(e) ?? Array.Empty<Identifier>() : Array.Empty<Identifier>();
                    foreach (var group in e.Afflictions.Where(a => a?.Prefab != null && a.Strength > 0f && !a.Prefab.IsBuff).GroupBy(a => a.Identifier))
                    {
                        var given = group.First().Prefab;
                        float rate = SourceRate(group.Sum(a => a.Strength * Math.Clamp(a.Probability, 0f, 1f)), e.Interval, e.disableDeltaTime);
                        if (kind != null && rate <= kind.PerSecond) { continue; }
                        kind = new SourceKind
                        {
                            Radius = Math.Min(e.Range, MaxRadius), PerSecond = rate, Affliction = given.Identifier, ShieldTags = shields,
                            Harm = Identifier.Empty,
                            What = word.Length > 0 ? $"{given.Name.Value}（{word}）" : given.Name.Value,
                            Shields = ShieldNames(shields),
                        };
                    }
                }
            }
            return kind;
        }

        /// <summary>
        /// 2.22.6 K2 (live check 醫藥 (i)): how many declared emitters name no loaded item or affliction (0: every one is
        /// found; a renamed or removed prefab otherwise). Reads every prefab once: the live check only.
        /// </summary>
        internal static int DeclaredEmittersMissing()
        {
            if (HazardEmitters.Count == 0) { return 0; }
            int found = 0;
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                if (HazardEmitters.Of(prefab.Identifier) != null) { found++; }
            }
            foreach (var prefab in AfflictionPrefab.Prefabs)
            {
                if (HazardEmitters.Of(prefab.Identifier) != null) { found++; }
            }
            return Math.Max(0, HazardEmitters.Count - found);
        }

        /// <summary>
        /// The effect's conditions, when every one of them is "the container right above isn't tagged X" (targetcontainer,
        /// hastag, not equal): those tags; any other kind of condition: null (not read, as in 2.21.0).
        /// </summary>
        private static Identifier[] ShieldTagsOf(StatusEffect e)
        {
            if (e.propertyConditionals == null || e.propertyConditionals.Count == 0) { return Array.Empty<Identifier>(); }
            var tags = new List<Identifier>();
            foreach (var pc in e.propertyConditionals)
            {
                if (!pc.TargetContainer || pc.Type != PropertyConditional.ConditionType.HasTag || pc.ComparisonOperator != PropertyConditional.ComparisonOperatorType.NotEquals) { return null; }
                tags.AddRange(pc.AttributeValueAsTags);
            }
            return tags.Distinct().ToArray();
        }

        /// <summary>Some stage of it takes vitality.</summary>
        private static bool CostsVitality(AfflictionPrefab prefab) => prefab.Effects.Any(x => x.MaxVitalityDecrease > 0f);

        /// <summary>
        /// Its own effects (stages and periodic ones) give an affliction that takes vitality: that one, and the status-tag
        /// conditions ("neq cbrnsuit") that keep it off.
        /// </summary>
        private static bool Feeds(AfflictionPrefab marker, out AfflictionPrefab harm, out List<PropertyConditional> guards)
        {
            harm = null;
            guards = null;
            var effects = marker.Effects.SelectMany(x => x.StatusEffects).Concat(marker.PeriodicEffects.SelectMany(p => p.StatusEffects));
            foreach (var se in effects)
            {
                var hit = se.Afflictions.FirstOrDefault(a => a?.Prefab != null && a.Strength > 0f && !a.Prefab.IsBuff && a.Prefab != marker && CostsVitality(a.Prefab));
                if (hit == null) { continue; }
                harm = hit.Prefab;
                guards = (se.propertyConditionals ?? new List<PropertyConditional>())
                    .Where(pc => pc.Type == PropertyConditional.ConditionType.HasStatusTag && pc.ComparisonOperator == PropertyConditional.ComparisonOperatorType.NotEquals).ToList();
                return true;
            }
            return false;
        }

        /// <summary>The names of up to three items whose tags include one of these ("Containment Toolbox、化學工作站").</summary>
        private static string ShieldNames(Identifier[] tags) =>
            tags.Length == 0 ? "" : string.Join("、", ItemPrefab.Prefabs.Where(p => p.Tags.Any(t => tags.Contains(t))).Select(p => p.Name.Value).Where(n => n.Length > 0).Distinct().Take(3));

        /// <summary>Gives it now: nothing stops it, or the container right above (vanilla's targetcontainer) has none of its shield tags.</summary>
        private static bool Emitting(Item item, SourceKind kind) =>
            kind.ShieldTags.Length == 0 || item.Container is not Item box || !box.Prefab.Tags.Any(t => kind.ShieldTags.Contains(t));

        /// <summary>What the marker gives is kept off this crewmate by the game's own condition (a CBRN suit's status tag).</summary>
        private static bool Guarded(Character c, SourceKind kind)
        {
            if (kind.Guards.Count == 0 || c == null) { return false; }
            try { return kind.Guards.Any(pc => !pc.Matches(c)); }
            catch (Exception) { return false; }
        }

        /// <summary>How much of it (and of its harm) is on them now, all limbs together.</summary>
        private static float Strength(Character c, Identifier id) =>
            id.IsEmpty ? 0f : c?.CharacterHealth?.GetAfflictionStrengthByIdentifier(id, allowLimbAfflictions: true) ?? 0f;

        /// <summary>
        /// The worst single limb (or the whole-body value) of an affliction: a limb-specific harm such as Ignis Latex
        /// burns is spread over six limbs, so the sum overstates it against a whole-body limit (12-09 review).
        /// </summary>
        private static float Worst(Character c, Identifier id)
        {
            if (id.IsEmpty || c?.CharacterHealth == null) { return 0f; }
            float worst = 0f;
            foreach (var a in c.CharacterHealth.GetAllAfflictions(a => a.Identifier == id))
            {
                if (a.Strength > worst) { worst = a.Strength; }
            }
            return worst;
        }

        /// <summary>
        /// The item is a source now, or holds one (in its own inventory, any depth): not carried, stowed or moved by the
        /// crew (12-09: the medkit with the canisters was stowed in the cargo hold), nor taken from (<see cref="RescueGate"/>).
        /// </summary>
        internal static bool CarriesSource(Item item)
        {
            if (item == null || !Settings.Enabled || !Settings.Aboard || !Settings.Emitters || sourceItems.Count == 0) { return false; }
            foreach (var source in sourceItems)
            {
                for (var at = source; at != null; at = at.Container)
                {
                    if (at == item) { return true; }
                }
            }
            return false;
        }

        /// <summary>The item is within a known aboard source's reach (where it lies; carried items are where their holder is).</summary>
        internal static bool NearSource(Item item)
        {
            if (item == null || !Settings.Emitters || hazards.Count == 0) { return false; }
            var root = item.GetRootInventoryOwner() as ISpatialEntity ?? item;
            var hull = (root as Item)?.CurrentHull ?? (root as Character)?.CurrentHull;
            return hazards.Any(h => h.Aboard && h.Source != null && h.Covers(root.WorldPosition, hull));
        }

        /// <summary>
        /// Not to be taken for a rescue (2.21.1): what holds it is (or holds) a source, or it lies in a known source's reach.
        /// 12-09: the medic went to the medkit with the canisters for medicine again and again and burned each time.
        /// </summary>
        internal static bool Unsafe(Item item) => item != null && (CarriesSource(item.RootContainer ?? item) || NearSource(item));

        /// <summary>
        /// A known source aboard still gives this patient this affliction (what it gives, or its harm) and the patient is in
        /// its reach or within 3 m of it: "貨艙 醫療箱 裡的 Ignis Latex Canister" (null: none). For the medical report.
        /// </summary>
        internal static string FeedingSource(Character patient, Identifier affliction)
        {
            if (!Settings.Emitters || patient == null || hazards.Count == 0) { return null; }
            foreach (var h in hazards)
            {
                if (!h.Aboard || h.Source == null || KindOf(h.Source) is not SourceKind kind || (kind.Affliction != affliction && kind.Harm != affliction)) { continue; }
                if (Vector2.DistanceSquared(h.World, patient.WorldPosition) > (h.Radius + 300f) * (h.Radius + 300f)) { continue; }
                return $"{Where(h.Source)}的 {h.Source.Name}";
            }
            return null;
        }

        /// <summary>The affliction's name as the game shows it.</summary>
        private static string AfflictionName(Identifier id) => AfflictionPrefab.Prefabs.TryGet(id, out var p) ? p.Name.Value : id.Value;

        /// <summary>The sources that give something now (rebuilt with the list).</summary>
        private static readonly HashSet<Item> sourceItems = new HashSet<Item>();
    }
}
