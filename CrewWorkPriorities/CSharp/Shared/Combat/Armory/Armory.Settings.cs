using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The armory settings.</summary>
    internal static partial class Armory
    {
        /// <summary>&lt;Armory&gt; (and the &lt;Weapon&gt; rules inside it or at the top level).</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float ReturnAfter = 60f;
            public static float ReturnPriority = 20f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Weapons.MinCombat = Math.Max(0f, r.Float("mincombat", 30f));
                ReturnAfter = r.Float("returnafter", 60f);
                ReturnPriority = r.Priority("returnpriority", 20f);
                var rules = new List<WeaponRule>();
                foreach (var w in r.Children("weapon").Concat(Config.Children(r.Root, "weapon")))
                {
                    var rule = ParseRule(w, r.Warnings);
                    if (rule != null) { rules.Add(rule); }
                }
                // The integrations' own rules first: a later rule wins, so the host's do.
                Weapons.Rules = IntegrationData.WeaponRules().Select(w => ParseRule(w, null)).Where(x => x != null).Concat(rules).ToList();
                Weapons.Reset();
            }

            private static WeaponRule ParseRule(XElement w, List<string> warnings)
            {
                var items = Config.SplitIds(w.Attribute("items")?.Value).ToArray();
                if (items.Length == 0)
                {
                    warnings?.Add("<Weapon> 缺少 items");
                    return null;
                }
                // No warnings for a shipped rule: its mod may not be loaded.
                if (warnings != null) { Config.WarnUnknownItems(items, "Armory", "Weapon", warnings); }
                var rule = new WeaponRule { Items = items };
                if (Config.GetNullableBool(w, "exclude") == true) { rule.Include = false; }
                else if (Config.GetNullableBool(w, "weapon") is bool include) { rule.Include = include; }
                float score = Config.GetFloat(w, "score", float.NaN);
                if (!float.IsNaN(score)) { rule.Score = Math.Max(0f, score); }
                var ammo = Config.SplitIds(w.Attribute("ammo")?.Value).ToArray();
                if (ammo.Length > 0)
                {
                    if (warnings != null) { Config.WarnUnknownItems(ammo, "Armory", "Weapon ammo", warnings); }
                    rule.Ammo = ammo;
                }
                if (w.Attribute("tier")?.Value is string tier)
                {
                    rule.Tier = Weapons.ParseTier(tier);
                    if (rule.Tier == null) { warnings?.Add($"<Weapon items=\"{w.Attribute("items")?.Value}\">：tier=\"{tier}\" 無效（可用 sidearm, heavy, special, melee）"); }
                }
                return rule;
            }
        }
    }
}
