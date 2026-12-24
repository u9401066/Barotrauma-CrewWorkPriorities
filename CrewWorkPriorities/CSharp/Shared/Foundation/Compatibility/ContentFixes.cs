using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 相容修正 (2.20.5): other mods' definitions that are broken in a way the engine accepts silently, repaired in memory
    /// where the intent can't be mistaken, so that what their authors wrote works. Nothing on disk changes.
    /// (1) A damage modifier with an affliction identifier in afflictiontypes (or a type in afflictionidentifiers) never
    /// matches, because vanilla compares identifiers with identifiers and types with types: the entry moves to the other
    /// list (<see cref="SortKeys"/>). (2) A wearable's skill bonus for a skill no job has ("medic") is re-keyed through the
    /// alias list in priorities.xml when the alias is a real skill (<see cref="AliasTarget"/>). (3) An extinguisher whose
    /// definition (an override) lost vanilla's "put out a person who is sprayed" gets that effect back
    /// (<see cref="LacksEffect"/>). Each repair is said once per session ("[CWP 相容] …") and listed by cwp_compat.
    /// The definition repairs run wherever CWP runs (server, single player, a client with the mod), not only where
    /// health is decided, so a client's tooltips agree with the server; the extinguisher's effect on health only runs
    /// where health is decided (<see cref="Config.IsAuthority"/>).
    /// </summary>
    internal static partial class ContentFixes
    {
        internal static Module Register() => new Module("相容修正")
        {
            // 2.22.3 review (settings-6): the repairs stay through the master gate (enabled="false"), as the vanilla preset
            // says: they repair other mods' definitions, which isn't CWP's crew behaviour, and items, crew and monsters made
            // after a gated round starts would otherwise keep the broken modifiers on the server only (clients aren't gated by the
            // setting). In a mode CWP leaves alone (2.25.1) every computer knows the mode, and nothing is repaired: each asks it.
            KeepWhenDisabled = true,
            Reset = Reset,
            Sections = new[] { new SettingsSection("ContentFixes", Settings.Load) },
            Patches = p =>
            {
                p.Patch(typeof(DamageModifier), ".ctor", typeof(ContentFixes), postfix: nameof(ModifierPostfix),
                    args: new[] { typeof(ContentXElement), typeof(string), typeof(bool) });
                p.Patch(typeof(Wearable), ".ctor", typeof(ContentFixes), postfix: nameof(WearablePostfix),
                    args: new[] { typeof(Item), typeof(ContentXElement) });
                p.Patch(typeof(RepairTool), "Repair", typeof(ContentFixes), postfix: nameof(RepairPostfix),
                    args: new[] { typeof(Vector2), typeof(Vector2), typeof(float), typeof(Character), typeof(float), typeof(List<Body>), typeof(float) });
            }
        };

        /// <summary>What vanilla appends to an item's name when it builds a wearable's modifiers (Wearable, ItemPrefab).</summary>
        private const string WearableSuffix = ", Wearable";

        /// <summary>&lt;ContentFixes&gt;: which repairs run, and the skill aliases.</summary>
        internal static class Settings
        {
            /// <summary>The aliases shipped: the usual misspellings of vanilla's five skills.</summary>
            public const string DefaultAliases = "medic=medical,weapon=weapons,mechanic=mechanical,electric=electrical,electrician=electrical,engineering=electrical,helmsman=helm";
            /// <summary>Repair damage modifiers and skill bonuses (wearables and limbs).</summary>
            public static bool Wearables = true;
            /// <summary>Give an extinguisher that lost it vanilla's effect on a burning person.</summary>
            public static bool Extinguisher = true;
            /// <summary>Unknown skill → the skill meant; used only when the original is no skill and the target is one.</summary>
            public static Dictionary<Identifier, Identifier> Aliases = ParseAliases(DefaultAliases, null);

            public static void Load(SectionReader r)
            {
                Wearables = r.Bool("wearables", true);
                Extinguisher = r.Bool("extinguisher", true);
                var bad = new List<string>();
                Aliases = ParseAliases(r.Text("skillaliases") ?? DefaultAliases, bad);
                foreach (var entry in bad) { r.Warn($"ContentFixes：skillaliases 裡的「{entry}」看不懂（要寫成 錯的=對的，用逗號分開），略過"); }
                Reset();
                // What was built before the patches were in (or before this setting was on): worn items, limbs, tooltips.
                try { Sweep(); }
                catch (Exception e) { ModLog.Error("相容修正（掃描）", e); }
            }
        }

        private static readonly object gate = new object();
        /// <summary>Repairs said this session (package, item, repair): each once.</summary>
        private static readonly HashSet<string> said = new HashSet<string>();
        private static readonly List<string> repaired = new List<string>();
        /// <summary>Suspicious entries left alone on purpose (no alias, target taken): cwp_compat only, never the console.</summary>
        private static readonly List<string> leftAlone = new List<string>();

        /// <summary>A new round or new settings: the prefab collections may have changed, so the lookup sets are built again on use.</summary>
        public static void Reset()
        {
            afflictionKeys = null;
            skills = null;
            lock (gate) { lacking.Clear(); }
        }

        /// <summary>How many repairs were made this session (the load line).</summary>
        internal static int Repairs { get { lock (gate) { return repaired.Count; } } }

        /// <summary>One line in the log file per distinct repair this session; the same line goes into cwp_compat's list.</summary>
        private static void Say(string key, string line)
        {
            lock (gate)
            {
                if (!said.Add(key)) { return; }
                repaired.Add(line);
            }
            Log.Detail(LogArea.Safety, "[CWP 相容] " + line, Color.LightBlue);
        }

        /// <summary>A suspicious entry deliberately not repaired: listed by cwp_compat once, not said.</summary>
        private static void LeaveAlone(string key, string line)
        {
            lock (gate)
            {
                if (said.Add(key)) { leftAlone.Add(line); }
            }
        }

        private static string PackageName(ContentPackage package) => package?.Name ?? "（不明模組）";

        /// <summary>The item's name from the debug name vanilla passes ("Combat Engineer, Wearable"); a limb gets its character's.</summary>
        private static string OwnerName(string debugName, out bool wearable)
        {
            wearable = debugName != null && debugName.EndsWith(WearableSuffix, StringComparison.Ordinal);
            if (string.IsNullOrEmpty(debugName)) { return "?"; }
            return wearable ? debugName.Substring(0, debugName.Length - WearableSuffix.Length) : debugName;
        }

        /// <summary>
        /// Repairs what was built before the patches were in or before the repair was switched on: every worn item's
        /// modifiers and skill bonuses, every character's limbs, and on a client the prefabs' tooltips (vanilla keeps a
        /// copy per prefab there, built while the content loaded). A character whose worn skill bonus changed has its
        /// worn bonuses gathered again. Everything already right costs a few lookups.
        /// </summary>
        internal static void Sweep()
        {
            if (PlayMode.LeftAlone) { return; }
            if (Settings.Wearables)
            {
                var touched = new HashSet<Wearable>();
                foreach (var item in Item.ItemList)
                {
                    var wearable = item.GetComponent<Wearable>();
                    if (wearable == null) { continue; }
                    foreach (var modifier in wearable.damageModifiers) { Repair(modifier, item.Prefab?.ContentPackage, item.Name + WearableSuffix); }
                    if (RepairSkills(wearable.SkillModifiers, item.Prefab?.ContentPackage, item.Name)) { touched.Add(wearable); }
                }
                foreach (var character in Character.CharacterList)
                {
                    foreach (var limb in character.AnimController?.Limbs ?? Array.Empty<Limb>())
                    {
                        if (limb?.DamageModifiers == null) { continue; }
                        foreach (var modifier in limb.DamageModifiers) { Repair(modifier, character.Prefab?.ContentPackage, character.Name); }
                    }
                    if (touched.Count > 0 && character.Inventory != null && character.Inventory.AllItems.Any(i => i.GetComponent<Wearable>() is Wearable w && touched.Contains(w)))
                    {
                        character.OnWearablesChanged();
                    }
                }
                SweepTooltips();
            }
            if (Settings.Extinguisher)
            {
                foreach (var prefab in ItemPrefab.Prefabs) { Lacks(prefab); }
            }
        }

        /// <summary>For cwp_compat: every repair this session, and what was left alone on purpose.</summary>
        internal static string Summary()
        {
            lock (gate)
            {
                var sb = new StringBuilder($"[CWP 相容] 其他模組的定義錯誤：這次修正了 {repaired.Count} 項（只改記憶體裡的，不改檔案）");
                if (!Settings.Wearables) { sb.Append("｜<ContentFixes wearables=\"false\">：防護和技能加成不修"); }
                if (!Settings.Extinguisher) { sb.Append("｜<ContentFixes extinguisher=\"false\">：滅火器不補"); }
                foreach (var line in repaired) { sb.Append("\n  ").Append(line); }
                if (leftAlone.Count > 0)
                {
                    sb.Append($"\n  看起來不對、但看不出原意所以沒改的 {leftAlone.Count} 項：");
                    foreach (var line in leftAlone) { sb.Append("\n  ").Append(line); }
                }
                return sb.ToString();
            }
        }
    }
}
