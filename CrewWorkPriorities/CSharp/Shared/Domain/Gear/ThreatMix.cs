// 2.21.3 C (SPEC v2 4.1, package R3): the threat mixes armour is rated against. Pure: BCL only, no game type, no clock.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3: what a fight hurts with, as affliction identifiers and their weights. Four fixed mixes (Everyday = Outfit's
    /// peace weights, unchanged; Boarders = hostile humans: gunshots and blades; Husks: bites and the infection; Monsters:
    /// bites and lacerations) and <see cref="Blend"/>, the fight's own mix from the known hostiles, each weighted by its combat
    /// strength (<see cref="StrengthWeight"/>, IC2). A blend normalises each part first, so the mix is the share of the
    /// hostiles of each kind, not of the kinds' weight totals. Pure: the caller passes what it knows.
    /// </summary>
    internal readonly struct ThreatMix
    {
        /// <summary>The affliction identifiers (lower case, as the content writes them).</summary>
        private readonly string[] ids;
        /// <summary>Their weights (same order; every one &gt; 0).</summary>
        private readonly float[] weights;

        /// <summary>The mix in a few Traditional Chinese words for the log ("登艦者", "登艦者 67%＋怪物 33%").</summary>
        public readonly string Name;

        /// <summary>Builds a mix from parallel lists (copied; entries with a weight ≤ 0 or no identifier are left out).</summary>
        public ThreatMix(string name, IReadOnlyList<string> affliction, IReadOnlyList<float> weight)
        {
            var i = new List<string>();
            var w = new List<float>();
            int n = Math.Min(affliction?.Count ?? 0, weight?.Count ?? 0);
            for (int k = 0; k < n; k++)
            {
                if (string.IsNullOrEmpty(affliction[k]) || !(weight[k] > 0f)) { continue; }
                i.Add(affliction[k]);
                w.Add(weight[k]);
            }
            ids = i.ToArray();
            weights = w.ToArray();
            Name = name ?? "";
        }

        /// <summary>How many afflictions it weighs (0: empty, the default value).</summary>
        public int Count => ids?.Length ?? 0;

        /// <summary>No affliction at all: nothing known to rate against.</summary>
        public bool IsEmpty => Count == 0;

        /// <summary>The <paramref name="index"/>th affliction identifier.</summary>
        public string Id(int index) => ids[index];

        /// <summary>The <paramref name="index"/>th weight.</summary>
        public float Weight(int index) => weights[index];

        /// <summary>The weight of one affliction (0 when the mix doesn't weigh it).</summary>
        public float WeightOf(string affliction)
        {
            for (int k = 0; k < Count; k++)
            {
                if (string.Equals(ids[k], affliction, StringComparison.OrdinalIgnoreCase)) { return weights[k]; }
            }
            return 0f;
        }

        /// <summary>The weights summed in order, in double as LINQ's float Sum does (the divisor of a protection score; 0 when empty).</summary>
        public float Total
        {
            get
            {
                double total = 0.0;
                for (int k = 0; k < Count; k++) { total += weights[k]; }
                return (float)total;
            }
        }

        /// <summary>The main threat: the heaviest affliction (the first of equals; empty when the mix is).</summary>
        public string Main
        {
            get
            {
                int best = -1;
                for (int k = 0; k < Count; k++)
                {
                    if (best < 0 || weights[k] > weights[best]) { best = k; }
                }
                return best < 0 ? "" : ids[best];
            }
        }

        /// <summary>The same mix by its affliction weights (the name aside).</summary>
        public bool SameWeights(ThreatMix other)
        {
            if (Count != other.Count) { return false; }
            for (int k = 0; k < Count; k++)
            {
                if (!string.Equals(ids[k], other.ids[k], StringComparison.OrdinalIgnoreCase) || weights[k] != other.weights[k]) { return false; }
            }
            return true;
        }

        /// <summary>Everyday (Outfit's ThreatWeights, unchanged since 2.21.1): what a crewmate meets aboard on an ordinary day.</summary>
        public static readonly ThreatMix Everyday = new ThreatMix("日常",
            new[] { "gunshotwound", "bitewounds", "lacerations", "blunttrauma", "explosiondamage", "burn", "bleeding", "concussion", "stun", "huskinfection", "radiationsickness", "acidburn" },
            new[] { 1f, 1f, 1f, 0.8f, 0.6f, 0.5f, 0.5f, 0.3f, 0.3f, 0.3f, 0.2f, 0.2f });

        /// <summary>Boarders (hostile humans: pirates, Home &amp; Harbor's Team2 crews): gunshots and blades.</summary>
        public static readonly ThreatMix Boarders = new ThreatMix("登艦者",
            new[] { "gunshotwound", "lacerations", "blunttrauma", "bleeding", "explosiondamage", "burn", "stun" },
            new[] { 1f, 0.7f, 0.6f, 0.5f, 0.4f, 0.3f, 0.2f });

        /// <summary>Husks: bites and the infection.</summary>
        public static readonly ThreatMix Husks = new ThreatMix("屍殼",
            new[] { "bitewounds", "huskinfection", "lacerations", "bleeding", "blunttrauma" },
            new[] { 1f, 1f, 0.6f, 0.5f, 0.3f });

        /// <summary>Monsters inside (crawlers, mudraptors): bites and lacerations.</summary>
        public static readonly ThreatMix Monsters = new ThreatMix("怪物",
            new[] { "bitewounds", "lacerations", "blunttrauma", "bleeding", "explosiondamage", "acidburn" },
            new[] { 1f, 0.9f, 0.7f, 0.6f, 0.2f, 0.2f });

        /// <summary>The four fixed mixes, Everyday first (every affliction a table must measure is in one of them).</summary>
        public static IReadOnlyList<ThreatMix> Fixed => new[] { Everyday, Boarders, Husks, Monsters };

        /// <summary>Every affliction of the fixed mixes, each once, in first-seen order (Everyday's first).</summary>
        public static IReadOnlyList<string> AllIds
        {
            get
            {
                var seen = new List<string>();
                foreach (var mix in Fixed)
                {
                    for (int k = 0; k < mix.Count; k++)
                    {
                        if (!seen.Exists(s => string.Equals(s, mix.ids[k], StringComparison.OrdinalIgnoreCase))) { seen.Add(mix.ids[k]); }
                    }
                }
                return seen;
            }
        }

        /// <summary>How much one hostile counts in a blend: its combat strength / 100 within [0.5, 20] (NaN or none: 0.5).</summary>
        public static float StrengthWeight(float combatStrength) =>
            float.IsNaN(combatStrength) ? 0.5f : Math.Clamp(combatStrength / 100f, 0.5f, 20f);

        /// <summary>
        /// The fight's mix: each part's weights normalised to sum 1, times the part's weight, summed per affliction; parts
        /// with an empty mix or a weight ≤ 0 are left out. No part left: the empty mix (the caller decides the fallback).
        /// The name gives each kind's share ("登艦者 67%＋怪物 33%"; one kind: its name).
        /// </summary>
        public static ThreatMix Blend(IReadOnlyList<(ThreatMix Mix, float Weight)> parts)
        {
            var ids = new List<string>();
            var sums = new List<float>();
            var kinds = new List<(string Name, float Weight)>();
            float all = 0f;
            foreach (var (mix, weight) in parts ?? Array.Empty<(ThreatMix, float)>())
            {
                float total = mix.Total;
                if (mix.IsEmpty || !(weight > 0f) || !(total > 0f)) { continue; }
                all += weight;
                int at = kinds.FindIndex(x => x.Name == mix.Name);
                if (at < 0) { kinds.Add((mix.Name, weight)); } else { kinds[at] = (mix.Name, kinds[at].Weight + weight); }
                for (int k = 0; k < mix.Count; k++)
                {
                    int i = ids.FindIndex(s => string.Equals(s, mix.ids[k], StringComparison.OrdinalIgnoreCase));
                    float add = weight * mix.weights[k] / total;
                    if (i < 0) { ids.Add(mix.ids[k]); sums.Add(add); } else { sums[i] += add; }
                }
            }
            if (all <= 0f) { return new ThreatMix("沒有已知敵人", Array.Empty<string>(), Array.Empty<float>()); }
            for (int i = 0; i < sums.Count; i++) { sums[i] /= all; }
            var name = new StringBuilder();
            foreach (var (kind, weight) in kinds)
            {
                if (name.Length > 0) { name.Append('＋'); }
                name.Append(kind);
                if (kinds.Count > 1) { name.Append(' ').Append((100f * weight / all).ToString("0", CultureInfo.InvariantCulture)).Append('%'); }
            }
            return new ThreatMix(name.ToString(), ids, sums);
        }
    }
}
