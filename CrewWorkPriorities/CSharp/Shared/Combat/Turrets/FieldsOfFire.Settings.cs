using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The fields-of-fire settings.</summary>
    internal static partial class FieldsOfFire
    {
        /// <summary>&lt;FieldsOfFire&gt; and the &lt;Gun&gt; overrides inside it.</summary>
        internal static class Settings
        {
            /// <summary>Off: nothing counts as covered (a hostile outside keeps the miners in as before).</summary>
            public static bool Enabled = true;
            /// <summary>On top of every gun's own reach (vanilla's AI range × its kind).</summary>
            public static float Reach = 1f;
            /// <summary>A turret nobody mans yet counts this long after cover was first asked for that hostile (seconds).</summary>
            public static float Grace = 45f;
            /// <summary>Battle stations are held this long after the last request (seconds).</summary>
            public static float Hold = 40f;
            /// <summary>From this combat strength (vitality when it has none) a hostile is large (railguns, depth charges).</summary>
            public static float Large = 300f;
            /// <summary>Rock in the line between turret and hostile: not covered.</summary>
            public static bool Sight = true;
            public static Dictionary<GunKind, GunProfile> Kinds = DefaultKinds();
            public static List<GunRule> Rules = new List<GunRule>();

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Reach = r.Float("reach", 1f, 0.25f, 3f);
                Grace = r.Float("grace", 45f, 0f, 300f);
                Hold = r.Float("hold", 40f, 5f, 110f);
                Large = r.Float("large", 300f, 0f, 100000f);
                Sight = r.Bool("sight", true);
                var kinds = DefaultKinds();
                var rules = new List<GunRule>();
                foreach (var e in r.Children("gun"))
                {
                    var rule = Parse(e, r);
                    if (rule == null) { continue; }
                    if (rule.Items.Length > 0) { rules.Add(rule); }
                    else if (rule.Kind is GunKind kind) { rule.Apply(kinds[kind]); }
                }
                Kinds = kinds;
                Rules = rules;
                profiles.Clear();
            }

            private static GunRule Parse(System.Xml.Linq.XElement e, SectionReader r)
            {
                var rule = new GunRule { Items = Config.SplitIds(e.Attribute("item")?.Value ?? e.Attribute("items")?.Value).ToArray() };
                string kindText = e.Attribute("kind")?.Value;
                if (kindText != null)
                {
                    if (TryKind(kindText, out GunKind kind)) { rule.Kind = kind; }
                    else
                    {
                        r.Warn($"FieldsOfFire：<Gun kind=\"{kindText}\"> 不認得（可用 {string.Join(", ", Enum.GetNames(typeof(GunKind)).Select(n => n.ToLowerInvariant()))}）");
                        return null;
                    }
                }
                if (rule.Items.Length == 0 && rule.Kind == null)
                {
                    r.Warn("FieldsOfFire：<Gun> 要有 item 或 kind");
                    return null;
                }
                if (rule.Items.Length > 0) { r.WarnUnknownItems(rule.Items, "Gun"); }
                float reach = Config.GetFloat(e, "reach", float.NaN);
                if (!float.IsNaN(reach)) { rule.Reach = MathHelper.Clamp(reach, 0.1f, 5f); }
                float min = Config.GetFloat(e, "minrange", float.NaN);
                if (!float.IsNaN(min)) { rule.MinRange = MathHelper.Clamp(min, 0f, 50f) * 100f; }
                float cone = Config.GetFloat(e, "cone", float.NaN);
                if (!float.IsNaN(cone)) { rule.Cone = MathHelper.ToRadians(MathHelper.Clamp(cone, 1f, 90f)); }
                rule.DownOnly = Config.GetNullableBool(e, "down");
                string against = e.Attribute("against")?.Value?.Trim().ToLowerInvariant();
                if (against != null)
                {
                    if (against == "all" || against == "small" || against == "large") { rule.Against = against; }
                    else { r.Warn($"FieldsOfFire：<Gun against=\"{against}\"> 無效（可用 all, small, large）"); }
                }
                return rule;
            }
        }
    }
}
