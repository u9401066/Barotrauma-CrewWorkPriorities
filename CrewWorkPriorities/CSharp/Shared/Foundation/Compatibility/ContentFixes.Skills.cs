using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A wearable's &lt;SkillModifier skillidentifier&gt; for a skill no job has ("medic" for "medical"). Vanilla stores the
    /// key as written and looks skills up by exact key, so the bonus never counts and nothing warns. Re-keyed only
    /// through the explicit alias list, never by guessing.
    /// </summary>
    internal static partial class ContentFixes
    {
        /// <summary>Every skill some job has; built on first use, dropped by <see cref="Reset"/>.</summary>
        private static HashSet<Identifier> skills;
        /// <summary>The job collection's size when <see cref="skills"/> was built.</summary>
        private static int skillsCount;

        /// <summary>The known skills; with <paramref name="check"/>, built again if the job collection changed size. Null while no job is loaded.</summary>
        private static HashSet<Identifier> Skills(bool check)
        {
            var known = skills;
            if (known != null && !check) { return known; }
            int count = JobPrefab.Prefabs.prefabs.Count;
            if (known != null && skillsCount == count) { return known; }
            if (count == 0) { return null; }
            known = new HashSet<Identifier>(JobPrefab.Prefabs.SelectMany(j => j.Skills).Select(s => s.Identifier).Where(i => !i.IsEmpty));
            skillsCount = count;
            skills = known;
            return known;
        }

        /// <summary>
        /// Reads "wrong=right, wrong=right" (pure). Entries without both sides go to <paramref name="bad"/>; a later entry
        /// for the same wrong key wins. Checked by cwp:selftest.
        /// </summary>
        internal static Dictionary<Identifier, Identifier> ParseAliases(string text, List<string> bad)
        {
            var aliases = new Dictionary<Identifier, Identifier>();
            foreach (var raw in (text ?? "").Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string entry = raw.Trim();
                if (entry.Length == 0) { continue; }
                int at = entry.IndexOf('=');
                string from = at > 0 ? entry.Substring(0, at).Trim() : "";
                string to = at > 0 ? entry.Substring(at + 1).Trim() : "";
                if (from.Length == 0 || to.Length == 0 || to.Contains('=')) { bad?.Add(entry); continue; }
                aliases[from.ToIdentifier()] = to.ToIdentifier();
            }
            return aliases;
        }

        /// <summary>
        /// The alias rule (pure): the skill <paramref name="key"/> is meant as, or empty to leave it. Only when the key is
        /// no known skill, the alias list names a target, the target is a known skill, and the item has no bonus for the
        /// target already (never overwritten or added to). Checked by cwp:selftest.
        /// </summary>
        internal static Identifier AliasTarget(Identifier key, IReadOnlyDictionary<Identifier, Identifier> aliases, ICollection<Identifier> known, ICollection<Identifier> present)
        {
            if (key.IsEmpty || known.Contains(key)) { return Identifier.Empty; }
            if (!aliases.TryGetValue(key, out var target) || !known.Contains(target) || present.Contains(target)) { return Identifier.Empty; }
            return target;
        }

        /// <summary>Re-keys the bonuses for unknown skills in place; true when one changed. Cheap when every key is a skill.</summary>
        internal static bool RepairSkills(Dictionary<Identifier, float> modifiers, ContentPackage package, string itemName)
        {
            if (modifiers == null || modifiers.Count == 0) { return false; }
            var known = Skills(false);
            if (known == null) { return false; }
            List<Identifier> unknown = null;
            foreach (var key in modifiers.Keys) { if (!known.Contains(key)) { (unknown ??= new List<Identifier>()).Add(key); } }
            if (unknown == null) { return false; }
            known = Skills(true);
            if (known == null) { return false; }
            bool changed = false;
            string pack = PackageName(package);
            string name = itemName ?? "?";
            foreach (var key in unknown)
            {
                if (known.Contains(key)) { continue; }
                var target = AliasTarget(key, Settings.Aliases, known, modifiers.Keys);
                string id = $"{pack}|{name}|skill|{key.Value.ToLowerInvariant()}";
                if (target.IsEmpty)
                {
                    bool taken = Settings.Aliases.TryGetValue(key, out var meant) && modifiers.ContainsKey(meant);
                    LeaveAlone(id, taken
                        ? $"{pack} 的「{name}」：技能加成寫成 {key.Value}（沒有這個技能），對照到的 {meant.Value} 已經有加成，沒改"
                        : $"{pack} 的「{name}」：技能加成寫成 {key.Value}，遊戲裡沒有這個技能，也沒有對照（<ContentFixes skillaliases>），沒改");
                    continue;
                }
                float value = modifiers[key];
                modifiers.Remove(key);
                modifiers[target] = value;
                changed = true;
                Say(id, $"{pack} 的「{name}」：技能加成寫成 {key.Value}，遊戲裡沒有這個技能 → 已改成 {target.Value}（{value:+0.#;-0.#}，原本這項加成沒有作用）");
            }
            return changed;
        }

        /// <summary>Postfix on Wearable's constructor: the item's skill bonuses as they were just read.</summary>
        private static void WearablePostfix(Wearable __instance, Item item)
        {
            if (!Settings.Wearables || __instance.SkillModifiers == null || __instance.SkillModifiers.Count == 0 || PlayMode.LeftAlone) { return; }
            try { RepairSkills(__instance.SkillModifiers, item?.Prefab?.ContentPackage, item?.Name); }
            catch (Exception e) { ModLog.Error("相容修正（技能）", e); }
        }

        /// <summary>A client's per-prefab tooltip copy of the modifiers (absent on a dedicated server, which shows no tooltips).</summary>
        private static readonly FieldInfo tooltipModifiers = typeof(ItemPrefab).GetField("wearableDamageModifiers", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        /// <summary>A client's per-prefab tooltip copy of the skill bonuses.</summary>
        private static readonly FieldInfo tooltipSkills = typeof(ItemPrefab).GetField("wearableSkillModifiers", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        /// <summary>The store's and fabricator's tooltips on a client: built with the content, before CWP's patches were in.</summary>
        private static void SweepTooltips()
        {
            if (tooltipModifiers == null && tooltipSkills == null) { return; }
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                string name = prefab.Name?.Value ?? prefab.Identifier.Value;
                if (tooltipModifiers?.GetValue(prefab) is IEnumerable<DamageModifier> list)
                {
                    foreach (var modifier in list) { Repair(modifier, prefab.ContentPackage, name + WearableSuffix); }
                }
                if (tooltipSkills?.GetValue(prefab) is IReadOnlyDictionary<Identifier, float> bonuses && bonuses.Count > 0)
                {
                    var copy = bonuses.ToDictionary(p => p.Key, p => p.Value);
                    if (RepairSkills(copy, prefab.ContentPackage, name)) { tooltipSkills.SetValue(prefab, copy); }
                }
            }
        }
    }
}
