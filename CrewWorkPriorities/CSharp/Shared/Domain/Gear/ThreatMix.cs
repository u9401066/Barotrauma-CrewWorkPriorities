using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3 (C, smarter ratings): what a fight's damage is made of, as affliction identifiers with weights. Four kinds
    /// (SPEC 4.1): Everyday (Outfit's 2.21.2 threat weights, unchanged: what peace swaps rate by), Boarders (hostile
    /// humans: guns and blades), Husks (bites and the infection) and Monsters (bites and lacerations). A fight's mix is
    /// the <see cref="Blend"/> of its known hostiles' kinds, each counted by its combat strength
    /// (<see cref="StrengthShare"/>); a mix with no hostile is <see cref="IsEmpty"/> (the caller decides what to rate by
    /// then, and counts it). Pure: plain values, no game type, no clock.
    /// </summary>
    internal readonly struct ThreatMix
    {
        /// <summary>The mix in words for the log ("登艦者", or a blend's shares "登艦者 70%、屍殼 30%").</summary>
        public readonly string Name;
        /// <summary>The affliction identifiers (lower case, as in the game's content).</summary>
        private readonly string[] ids;
        /// <summary>The weight of each identifier (same order as <see cref="ids"/>).</summary>
        private readonly float[] weights;

        /// <summary>A mix of these identifiers and weights (copied; weights below 0 count as 0).</summary>
        public ThreatMix(string name, IReadOnlyList<(string Id, float Weight)> parts)
        {
            Name = name ?? "";
            int n = parts?.Count ?? 0;
            ids = new string[n];
            weights = new float[n];
            for (int i = 0; i < n; i++)
            {
                ids[i] = parts[i].Id ?? "";
                weights[i] = float.IsNaN(parts[i].Weight) ? 0f : Math.Max(0f, parts[i].Weight);
            }
        }

        /// <summary>How many identifiers it weighs.</summary>
        public int Count => ids?.Length ?? 0;

        /// <summary>No identifier with a weight above 0: no known hostile made it.</summary>
        public bool IsEmpty => Total <= 0f;

        /// <summary>The identifier at <paramref name="i"/>.</summary>
        public string IdAt(int i) => ids[i];

        /// <summary>The weight at <paramref name="i"/>.</summary>
        public float WeightAt(int i) => weights[i];

        /// <summary>The sum of the weights (0 for an empty mix).</summary>
        public float Total
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < Count; i++) { sum += weights[i]; }
                return sum;
            }
        }

        /// <summary>The weight of one identifier (0 if the mix doesn't weigh it).</summary>
        public float Weight(string id)
        {
            for (int i = 0; i < Count; i++)
            {
                if (string.Equals(ids[i], id, StringComparison.OrdinalIgnoreCase)) { return weights[i]; }
            }
            return 0f;
        }

        /// <summary>The main threat: the identifier with the highest weight (the first one on a tie; "" for an empty mix).</summary>
        public string Main
        {
            get
            {
                string best = "";
                float top = 0f;
                for (int i = 0; i < Count; i++)
                {
                    if (weights[i] > top) { top = weights[i]; best = ids[i]; }
                }
                return best;
            }
        }

        /// <summary>Everyday: Outfit's 2.21.2 threat weights, in their order (peace swaps; every combat score with &lt;GearFixes rating="false"&gt;).</summary>
        public static readonly ThreatMix Everyday = new ThreatMix("平時", new (string, float)[]
        {
            ("gunshotwound", 1f), ("bitewounds", 1f), ("lacerations", 1f), ("blunttrauma", 0.8f), ("explosiondamage", 0.6f),
            ("burn", 0.5f), ("bleeding", 0.5f), ("concussion", 0.3f), ("stun", 0.3f), ("huskinfection", 0.3f),
            ("radiationsickness", 0.2f), ("acidburn", 0.2f)
        });

        /// <summary>Boarders (hostile humans: pirates, Home &amp; Harbor's attack crews): guns first, then blades and blows.</summary>
        public static readonly ThreatMix Boarders = new ThreatMix("登艦者", new (string, float)[]
        {
            ("gunshotwound", 1f), ("lacerations", 0.7f), ("blunttrauma", 0.6f), ("bleeding", 0.5f), ("explosiondamage", 0.4f),
            ("burn", 0.3f), ("stun", 0.2f)
        });

        /// <summary>Husks: their bite and the infection it carries.</summary>
        public static readonly ThreatMix Husks = new ThreatMix("屍殼", new (string, float)[]
        {
            ("bitewounds", 1f), ("huskinfection", 1f), ("lacerations", 0.6f), ("bleeding", 0.5f), ("blunttrauma", 0.3f)
        });

        /// <summary>Monsters inside (crawlers, mudraptors): bites, claws and blows.</summary>
        public static readonly ThreatMix Monsters = new ThreatMix("怪物", new (string, float)[]
        {
            ("bitewounds", 1f), ("lacerations", 0.9f), ("blunttrauma", 0.7f), ("bleeding", 0.6f), ("explosiondamage", 0.2f),
            ("acidburn", 0.2f)
        });

        /// <summary>The four kinds, in this order: Everyday, Boarders, Husks, Monsters.</summary>
        public static IReadOnlyList<ThreatMix> Kinds => new[] { Everyday, Boarders, Husks, Monsters };

        /// <summary>A mix with nothing in it (no known hostile).</summary>
        public static ThreatMix Empty(string name) => new ThreatMix(name, Array.Empty<(string, float)>());

        /// <summary>How much one hostile counts in a blend: its combat strength / 100 within [0.5, 20] (unknown or NaN: 0.5).</summary>
        public static float StrengthShare(float combatStrength) =>
            float.IsNaN(combatStrength) ? 0.5f : Math.Clamp(combatStrength / 100f, 0.5f, 20f);

        /// <summary>
        /// The blend of the known hostiles' kinds: each part's mix normalised to sum 1, times its <see cref="StrengthShare"/>,
        /// summed per identifier and divided by the shares' sum. No part (or only empty mixes): an empty mix. The name lists
        /// each kind's share of the whole ("登艦者 70%、屍殼 30%").
        /// </summary>
        public static ThreatMix Blend(IReadOnlyList<(ThreatMix Mix, float Strength)> parts)
        {
            var order = new List<string>();
            var sum = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            var byKind = new List<(string Kind, float Share)>();
            float shares = 0f;
            for (int p = 0; p < (parts?.Count ?? 0); p++)
            {
                var (mix, strength) = parts[p];
                float total = mix.Total;
                if (total <= 0f) { continue; }
                float share = StrengthShare(strength);
                shares += share;
                int k = byKind.FindIndex(x => x.Kind == mix.Name);
                if (k < 0) { byKind.Add((mix.Name, share)); } else { byKind[k] = (mix.Name, byKind[k].Share + share); }
                for (int i = 0; i < mix.Count; i++)
                {
                    string id = mix.IdAt(i);
                    if (!sum.ContainsKey(id)) { order.Add(id); sum[id] = 0f; }
                    sum[id] += share * mix.WeightAt(i) / total;
                }
            }
            if (shares <= 0f) { return Empty("沒有已知的敵人"); }
            var weighed = new (string, float)[order.Count];
            for (int i = 0; i < order.Count; i++) { weighed[i] = (order[i], sum[order[i]] / shares); }
            var name = new StringBuilder();
            foreach (var (kind, share) in byKind)
            {
                if (name.Length > 0) { name.Append('、'); }
                name.Append(byKind.Count == 1 ? kind : $"{kind} {share / shares * 100f:0}%");
            }
            return new ThreatMix(name.ToString(), weighed);
        }
    }
}
