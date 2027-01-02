using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What 無效治療 (<see cref="Efficacy"/>, 2.20.5) asks of the medical knowledge: which affliction an item was just
    /// applied for (the one vanilla's rescuer picks it for there), what it claims to do for it (a fall, or only a state:
    /// a temporary measure, a step), the states it is known to make, and which items medical.xml or Neurotrauma vouch
    /// for. And the two filters at the choke point (<see cref="Adjust"/>): an item that would only treat what it was
    /// learnt not to help there isn't offered, and another mod's item ranks below a proven one for the same affliction (one
    /// used by its derived effects lowest of all).
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>&lt;Medical learn foreignweight settle&gt; (2.20.5): items that do nothing, and other mods' items.</summary>
        internal static partial class Settings
        {
            /// <summary>Learn from each treatment whether it helped; an item that didn't, twice, isn't used for it this round.</summary>
            public static bool Learn = true;
            /// <summary>Another mod's item scores at most this share of a proven one for the same affliction (1: as declared).</summary>
            public static float ForeignWeight = 0.6f;
            /// <summary>Seconds after a treatment before its result is judged (longer for an item that acts over a duration).</summary>
            public static float Settle = 8f;

            private static void LoadLearning(SectionReader r)
            {
                Learn = r.Bool("learn", true);
                ForeignWeight = r.Float("foreignweight", 0.6f, 0f, 1f);
                Settle = r.Float("settle", 8f, 4f, Efficacy.MaxSettle);
            }
        }

        /// <summary>What an item claims to do for one affliction, as judged after it was given.</summary>
        internal sealed class Claim
        {
            /// <summary>It claims to lower it (false: a temporary measure or a step, which only makes a state).</summary>
            public bool ByFall;
            /// <summary>The states it is known to make (medical.xml's given and &lt;Produce&gt;, the item's own effects).</summary>
            public readonly List<Identifier> Markers = new List<Identifier>();
            /// <summary>A medical.xml row's skill check that the user doesn't pass for sure (then a failure says nothing).</summary>
            public bool SkillShort;
        }

        /// <summary>
        /// The affliction the item was just applied for there: the one it counts most against, as vanilla's rescuer picks
        /// (its value there is the same for all of them), a step towards one included; the stronger one on a tie. Vanilla
        /// applies with the affliction's own limb, so a limb (as vanilla gave it, before Neurotrauma's torso) means one on
        /// that limb, and none one on no limb; a caller of its own (a dose on the torso) falls back to those on no limb.
        /// Null: it treats nothing there.
        /// </summary>
        internal static Affliction IntendedFor(CharacterHealth health, Identifier item, Limb limb, Character user)
        {
            Build();
            var on = Present(health, limb).Where(a => !a.Prefab.IsBuff).ToList();
            return Strongest(on.Where(a => limb != null && a.Prefab.LimbSpecific), item, health, limb, user) ??
                Strongest(on.Where(a => !a.Prefab.LimbSpecific), item, health, limb, user);
        }

        /// <summary>Of these, the one the item counts most against (the stronger on a tie); null when it counts against none.</summary>
        private static Affliction Strongest(IEnumerable<Affliction> candidates, Identifier item, CharacterHealth health, Limb limb, Character user)
        {
            Affliction best = null;
            float top = 0f;
            foreach (var a in candidates)
            {
                float f = Factor(item, a, health, limb, user, steps: true);
                if (f > top || (f == top && f > 0f && best != null && a.Strength > best.Strength)) { (best, top) = (a, f); }
            }
            return best;
        }

        /// <summary>
        /// How the item counts against the affliction there, as AfflictionPrefab.GetTreatmentSuitability with CWP's postfix
        /// counts it: its own declaration, CWP's entry whose conditions hold, or (<paramref name="steps"/>) the step it is.
        /// Nothing for a pair learnt not to help.
        /// </summary>
        private static float Factor(Identifier item, Affliction a, CharacterHealth health, Limb limb, Character user, bool steps)
        {
            if (Efficacy.Useless(item, a.Identifier) || ExcludedByTable(item, a.Identifier)) { return 0f; }
            float f = Math.Max(Declared(item, a.Prefab), OwnEffect(a.Prefab, item, health, limb));
            if (steps && makerItems.Contains(item)) { f = Math.Max(f, StepEffect(a.Prefab, item, health, limb, user)); }
            return f;
        }

        /// <summary>The item's own SuitableTreatment for the affliction (by id or type, as vanilla takes the larger).</summary>
        private static float Declared(Identifier item, AfflictionPrefab affliction) =>
            ItemPrefab.Prefabs.TryGet(item, out var prefab) ? Math.Max(prefab.GetTreatmentSuitability(affliction.Identifier), prefab.GetTreatmentSuitability(affliction.AfflictionType)) : 0f;

        /// <summary>
        /// What the item claims for the affliction it was given for there: CWP's own rows for the pair replace its
        /// declaration (a temporary one only makes a state); with neither it was a step (the bandage for the cast). The
        /// states: what the rows say shows it was given, and what the item is known to make (&lt;Produce&gt;, its effects).
        /// </summary>
        internal static Claim ClaimOf(Identifier item, Affliction a, CharacterHealth health, Limb limb, Character user)
        {
            Build();
            var claim = new Claim();
            var rows = Of(a.Identifier)?.Remedies.Where(r => r.Item == item && r.Source != Source.Declared && r.Effect > 0f).ToList() ?? new List<Remedy>();
            bool step = rows.Count == 0 && Declared(item, a.Prefab) <= 0f;
            claim.ByFall = !step && !rows.Any(r => r.Temporary);
            foreach (var r in rows)
            {
                claim.Markers.AddRange(Split(r.Given));
                if (!Sure(r, user)) { claim.SkillShort = true; }
            }
            foreach (var (state, makers) in producers)
            {
                if (makers.Any(m => m.Item == item)) { claim.Markers.Add(state); }
            }
            var distinct = claim.Markers.Distinct().ToList();
            claim.Markers.Clear();
            claim.Markers.AddRange(distinct);
            return claim;
        }

        /// <summary>The item works on this affliction (by id): declared, or known to CWP.</summary>
        internal static bool TreatsId(Identifier item, Identifier affliction) =>
            (AfflictionPrefab.Prefabs.TryGet(affliction, out var prefab) && Declared(item, prefab) > 0f) ||
            (Of(affliction)?.Remedies.Any(r => r.Item == item && r.Effect > 0f) ?? false);

        /// <summary>The items medical.xml has a row for (a treatment or what it makes), and those Neurotrauma's own tables name.</summary>
        internal static (HashSet<Identifier> Table, HashSet<Identifier> Neurotrauma) Vouched()
        {
            Build();
            var table = new HashSet<Identifier>();
            var nt = new HashSet<Identifier>();
            foreach (var r in conditions.Values.SelectMany(c => c.Remedies))
            {
                if (r.Source == Source.Table) { table.Add(r.Item); }
                else if (r.Source == Source.Neurotrauma) { nt.Add(r.Item); }
            }
            foreach (var r in producers.Values.SelectMany(p => p).Where(p => p.Source == Source.Table)) { table.Add(r.Item); }
            return (table, nt);
        }

        /// <summary>
        /// Another mod's item (<see cref="Efficacy.Origin.Foreign"/>) ranks below the proven ones, and an item used by its
        /// derived effects (<see cref="Efficacy.Origin.Derived"/>, 2.20.5) below every other: for each affliction there
        /// that it and a higher-ranked item, which this user can get (<see cref="Stocked"/>), both count against, its
        /// score is brought to at most the weight times the best higher-ranked score (<see cref="Efficacy.ForeignScale"/>).
        /// The foreign ones first, so a derived one is measured against what they score after. Where nothing higher can
        /// be had it stays as it is, so it is still used when nothing else helps. Nothing is looked up unless such an
        /// item is on the list.
        /// </summary>
        private static void RankForeign(CharacterHealth health, List<Affliction> on, Limb limb, Character user, Dictionary<Identifier, float> suitability)
        {
            if (suitability.Count < 2) { return; }
            var stocked = new Dictionary<Identifier, bool>();
            bool Had(Identifier item)
            {
                if (!stocked.TryGetValue(item, out bool had)) { stocked[item] = had = Stocked(item, user, health.Character); }
                return had;
            }
            RankBelow(Efficacy.Origin.Foreign, Settings.ForeignWeight, health, on, limb, suitability, Had);
            RankBelow(Efficacy.Origin.Derived, Settings.DerivedWeight, health, on, limb, suitability, Had);
        }

        /// <summary>A kit can declare a live use and have a different use inferred from effects.</summary>
        internal static Efficacy.Origin TreatmentOrigin(Identifier item, Identifier affliction)
        {
            if (derivedUsed.Contains(item) && Of(affliction) is Condition c &&
                c.Remedies.Exists(r => r.Item == item && r.Source == Source.Derived && r.Effect > 0f))
            {
                return Efficacy.Origin.Derived;
            }
            return Efficacy.OriginOf(item);
        }

        /// <summary>How far down an item's kind ranks: derived lowest, then foreign, then everything proven or declared.</summary>
        private static int Rank(Efficacy.Origin origin) => origin == Efficacy.Origin.Derived ? 0 : origin == Efficacy.Origin.Foreign ? 1 : 2;

        /// <summary>The items of one kind on the list, each scaled against the best item of a higher rank there.</summary>
        private static void RankBelow(Efficacy.Origin kind, float weight, CharacterHealth health, List<Affliction> on, Limb limb,
            Dictionary<Identifier, float> suitability, Func<Identifier, bool> had)
        {
            if (weight >= 1f) { return; }
            List<Identifier> low = null;
            foreach (var (item, value) in suitability)
            {
                if (value > 0f && (Efficacy.OriginOf(item) == kind || (kind == Efficacy.Origin.Derived && derivedUsed.Contains(item)))) { (low ??= new List<Identifier>()).Add(item); }
            }
            if (low == null) { return; }
            int rank = Rank(kind);
            // The same higher-ranked remedy is often compared with several candidates. Cache only the effect
            // for this limb and this call. Re-read the score (earlier adjustments matter), never cache a decision.
            Dictionary<(Identifier, Affliction), float> factors = null;
            float Effect(Identifier item, Affliction a)
            {
                if (low.Count < 2) { return Factor(item, a, health, limb, null, steps: false); }
                factors ??= new Dictionary<(Identifier, Affliction), float>();
                if (!factors.TryGetValue((item, a), out float effect))
                {
                    factors[(item, a)] = effect = Factor(item, a, health, limb, null, steps: false);
                }
                return effect;
            }
            foreach (var f in low)
            {
                float scale = 1f;
                foreach (var a in on)
                {
                    if (!Counted(a) || TreatmentOrigin(f, a.Identifier) != kind) { continue; }
                    float own = Factor(f, a, health, limb, null, steps: false);
                    if (own <= 0f) { continue; }
                    float proven = 0f;
                    foreach (var (item, value) in suitability)
                    {
                        if (value <= 0f || Rank(TreatmentOrigin(item, a.Identifier)) <= rank) { continue; }
                        float score = value * Effect(item, a);
                        if (score > proven && had(item)) { proven = score; }
                    }
                    if (proven > 0f) { scale = Math.Min(scale, Efficacy.ForeignScale(suitability[f], own, proven, weight)); }
                }
                if (scale < 1f) { suitability[f] *= scale; }
            }
        }
    }
}
