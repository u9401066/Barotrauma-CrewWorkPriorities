// target: CrewWorkPriorities/CSharp/Shared/Board/Minds/Minds.Settings.cs
// 2.21.0 minds (WP7): <Minds strength refuse orders lines> with <Trait …/> and <Character …/> children. Safe defaults in code:
// a missing element or attribute keeps them (IMPL 7).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The minds' settings.</summary>
    internal static partial class Minds
    {
        /// <summary>&lt;Minds&gt;: personality strength, refusals, order acknowledgements, trait overrides.</summary>
        internal static class Settings
        {
            /// <summary>0..1; 0 = no personality (the neutral optimiser, exactly); multiplied by Few(n) on a small crew.</summary>
            public static float Strength = 0.5f;
            /// <summary>Minds may decline (closed reasons, only with an alternative, never on a clock); false: they only change order and lines.</summary>
            public static bool Refuse = true;
            /// <summary>"line": a player order is acknowledged in character; "vanilla": vanilla's own acknowledgement.</summary>
            public static string Orders = "line";
            /// <summary>Lines in character are said (false: only logged).</summary>
            public static bool Lines = true;
            /// <summary>Trait vectors that replace the shipped ones (&lt;Trait id risk=… /&gt;), by lower-case id.</summary>
            public static readonly Dictionary<string, TraitVector> Traits = new Dictionary<string, TraitVector>(StringComparer.OrdinalIgnoreCase);
            /// <summary>Per-character trait overrides by name (&lt;Character name trait /&gt;); never written to the character or the save.</summary>
            public static readonly Dictionary<string, string> Characters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            /// <summary>The ten attributes of a &lt;Trait&gt;, in TraitVector's order.</summary>
            private static readonly string[] Dimensions = { "risk", "calm", "duty", "diligence", "social", "initiative", "stubborn", "vigilance", "stamina", "whim" };

            /// <summary>Reads &lt;Minds&gt;: the four attributes (bounded) and the &lt;Trait&gt; and &lt;Character&gt; children.</summary>
            public static void Load(SectionReader r)
            {
                Strength = r.Float("strength", 0.5f, 0f, 1f);
                Refuse = r.Bool("refuse", true);
                Orders = r.Choice("orders", "line", "line", "vanilla");
                Lines = r.Bool("lines", true);
                Traits.Clear();
                foreach (var e in r.Children("Trait"))
                {
                    string id = e.Attribute("id")?.Value?.Trim().ToLowerInvariant();
                    if (string.IsNullOrEmpty(id)) { r.Warn("Minds：<Trait> 少了 id，略過"); continue; }
                    var basis = TraitTable.Defaults.TryGetValue(id, out var shipped) ? shipped : TraitVector.Neutral;
                    float[] v = { basis.Risk, basis.Calm, basis.Duty, basis.Diligence, basis.Social, basis.Initiative, basis.Stubborn, basis.Vigilance, basis.Stamina, basis.Whim };
                    for (int i = 0; i < Dimensions.Length; i++)
                    {
                        float read = Config.GetFloat(e, Dimensions[i], v[i]);
                        float lo = i == 9 ? 0f : 0.5f, hi = i == 9 ? 0.2f : 2f;
                        if (read < lo || read > hi || float.IsNaN(read)) { r.Warn($"Minds：<Trait id=\"{id}\"> 的 {Dimensions[i]}=\"{read}\" 超出 {lo}-{hi}，改用邊界值"); }
                        v[i] = read;
                    }
                    // The constructor keeps each multiplier within 0.5..2.0 and the whim within 0..0.2.
                    Traits[id] = new TraitVector(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9]);
                }
                Characters.Clear();
                foreach (var e in r.Children("Character"))
                {
                    string name = e.Attribute("name")?.Value?.Trim();
                    string trait = e.Attribute("trait")?.Value?.Trim().ToLowerInvariant();
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(trait)) { r.Warn("Minds：<Character> 要有 name 和 trait，略過"); continue; }
                    Characters[name] = trait;
                }
                // Traits and strength apply from the next call (each mind re-reads its trait, the strength is recomputed).
                traitVersion++;
                strengthAt = double.NegativeInfinity;
                strengthLine = null;
            }
        }
    }
}
