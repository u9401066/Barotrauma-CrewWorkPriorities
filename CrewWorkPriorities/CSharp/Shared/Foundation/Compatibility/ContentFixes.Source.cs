using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Repairs in the definitions themselves (2.27.0), before the round's items are made from them: the game warns while it builds an
    /// item, for every item, so a repair of the built one (<see cref="ModifierPostfix"/>) comes after the warning. Only attributes in
    /// memory change, never an element: component numbers go over the network, and a player without CWP must match. Armour helps
    /// everybody (&lt;ContentFixes wearables&gt;); the other two only take a warning away (&lt;RuntimeFixes quietf3&gt;) and change nothing the
    /// game does. Ref R15: StatusEffect.cs (constructor: "tags", "statuseffecttags", "settags"; a sound's "type"), DamageModifier.
    /// </summary>
    internal static partial class ContentFixes
    {
        /// <summary>The definitions are repaired (once per load; put back for a mode CWP leaves alone and when it is unloaded).</summary>
        private static bool atSource;
        /// <summary>Every changed element with the attributes it had, in their order.</summary>
        private static readonly List<(XElement Element, XAttribute[] Had)> had = new List<(XElement, XAttribute[])>();

        /// <summary>From <see cref="RoundGate.Check"/>, where the mode is known and no item of the round exists yet: repairs the definitions, or puts them back.</summary>
        internal static void AtSource(bool on)
        {
            if (on == atSource) { return; }
            atSource = on;
            try
            {
                if (!on)
                {
                    foreach (var (element, attributes) in had) { element.ReplaceAttributes(attributes); }
                    had.Clear();
                    return;
                }
                bool quiet = Fixes.QuietF3.On;
                if (!Settings.Wearables && !quiet) { return; }
                long started = Stopwatch.GetTimestamp();
                armour = tags = sounds = 0;
                var keys = Settings.Wearables ? Keys(true) : null;
                foreach (var prefab in ItemPrefab.Prefabs)
                {
                    if (prefab.ConfigElement?.Element is XElement root) { InItem(root, keys, quiet, prefab.ContentPackage, prefab.Name.Value); }
                }
#if CLIENT
                if (quiet)
                {
                    foreach (var prefab in AfflictionPrefab.Prefabs)
                    {
                        foreach (var x in prefab.configElement.Element.Descendants().Where(e => Is(e.Name, "statuseffect"))) { Sounds(x); }
                    }
                }
#endif
                double ms = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
                Log.Detail(LogArea.Safety, $"[CWP 相容] 其他模組的定義：防護 {armour} 處、狀態效果的標籤 {tags} 處、音效 {sounds} 處，花 {ms:0.0} 毫秒", Color.LightBlue);
            }
            catch (Exception e) { ModLog.Error("相容修正（定義）", e); }
        }

        /// <summary>What was changed, for the line.</summary>
        private static int armour, tags, sounds;

        /// <summary>One item's definition (<paramref name="keys"/> null: not its armour; <paramref name="quiet"/>: what only warns).</summary>
        internal static void InItem(XElement root, AfflictionKeys keys, bool quiet, ContentPackage package, string name)
        {
            foreach (var x in root.Descendants())
            {
                if (Is(x.Name, "damagemodifier"))
                {
                    if (keys != null) { Armour(x, keys, package, name); }
                }
                else if (quiet && Is(x.Name, "statuseffect"))
                {
                    Tags(x);
                    Sounds(x);
                }
            }
        }

        /// <summary>A damage modifier's lists by the rule of <see cref="SortKeys"/>, said with the same key as the repair of a built one.</summary>
        private static void Armour(XElement x, AfflictionKeys keys, ContentPackage package, string name)
        {
            var types = Written(x, "afflictiontypes");
            var ids = Written(x, "afflictionidentifiers");
            var sort = SortKeys(types?.Value.ToIdentifiers(), ids?.Value.ToIdentifiers(), keys.Types, keys.Ids);
            if (sort == null || sort.Types.Count + sort.Ids.Count == 0) { return; }
            Remember(x);
            x.SetAttributeValue(types?.Name ?? "afflictiontypes", string.Join(",", sort.Types.Select(t => t.Value)));
            x.SetAttributeValue(ids?.Name ?? "afflictionidentifiers", string.Join(",", sort.Ids.Select(i => i.Value)));
            SaySorted(sort, package, name + WearableSuffix);
            armour++;
        }

        /// <summary>
        /// tags on an effect with a use target means both to the game: the effect's own tags, and the target's are set to them. It warns that
        /// somebody may have meant only the first. Written as the two attributes that say so, it does the same without the warning.
        /// </summary>
        private static void Tags(XElement x)
        {
            var written = Written(x, "tags");
            if (written == null || Written(x, "statuseffecttags") != null || Written(x, "settags") != null) { return; }
            string targets = (Written(x, "target") ?? Written(x, "targettype"))?.Value ?? "";
            if (!targets.Split(',').Any(t => t.Trim().Equals("usetarget", StringComparison.OrdinalIgnoreCase))) { return; }
            bool lasts = float.TryParse(Written(x, "duration")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float duration) && duration > 0f;
            if (lasts && !"true".Equals(Written(x, "setvalue")?.Value.Trim(), StringComparison.OrdinalIgnoreCase)) { return; }
            Remember(x);
            string value = written.Value;
            written.Remove();
            x.SetAttributeValue("statuseffecttags", value);
            x.SetAttributeValue("settags", value);
            tags++;
        }

        /// <summary>The type of a sound in an effect, which the game says it ignores (on a client: a server has no sounds).</summary>
        private static void Sounds(XElement effect)
        {
#if CLIENT
            foreach (var sound in effect.Elements().Where(e => Is(e.Name, "sound")))
            {
                if (Written(sound, "type") is not XAttribute type) { continue; }
                Remember(sound);
                type.Remove();
                sounds++;
            }
#endif
        }

        private static void Remember(XElement x) => had.Add((x, x.Attributes().Select(a => new XAttribute(a)).ToArray()));

        private static bool Is(XName name, string word) => name.LocalName.Equals(word, StringComparison.OrdinalIgnoreCase);

        /// <summary>An attribute by its name, capitals or not, as the game reads it.</summary>
        private static XAttribute Written(XElement x, string name) => x.Attributes().FirstOrDefault(a => Is(a.Name, name));
    }
}
