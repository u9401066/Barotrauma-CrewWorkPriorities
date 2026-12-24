using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Showing 自動判讀's work: once a round the console line naming the items used by their derived effects, and
    /// cwp_meditems, which lists every medical item of every package with its kind (banned, avoided, medical.xml,
    /// Neurotrauma, declared, derived, or not used and why), what it treats, what it harms, the skill it needs and what
    /// was learnt about it this round; with a word after the command only the items whose package, name or identifier
    /// contain it.
    /// </summary>
    internal static partial class Derivation
    {
        /// <summary>Names in the round's console line; the rest are counted.</summary>
        private const int Shown = 30;
        /// <summary>Lines cwp_meditems prints (the whole list goes to meditems.txt).</summary>
        private const int MaxLines = 80;
        private static bool announced;

        /// <summary>From the first bot tick of a round: the console line listing the derived items, once.</summary>
        private static void Announce()
        {
            if (announced || !MedicalKnowledge.Settings.Use || !Config.Enabled || !Config.IsAuthority) { return; }
            announced = true;
            var used = MedicalKnowledge.DerivedItems.Where(d => d.Used).OrderBy(d => d.Prefab.ContentPackage?.Name).ThenBy(d => d.Prefab.Name.Value).ToList();
            if (used.Count == 0) { return; }
            var names = used.Take(Shown).Select(d => $"{d.Prefab.Name.Value}[{d.Prefab.Identifier}]（{Treats(d.Treats, positive: true)}）");
            Log.News(LogArea.Safety, "derived", $"[CWP 相容] 自動判讀其他模組的醫療物品 {used.Count} 種（作者沒寫治療宣告，依物品自己的效果推得；沒效會自動停用）：" +
                $"{string.Join("、", names)}{(used.Count > Shown ? $"…另外 {used.Count - Shown} 種（全部：cwp_meditems）" : "")}", Color.LightBlue);
        }

        /// <summary>cwp_meditems [filter]: every medical item and what CWP makes of it.</summary>
        internal static string Command(string filter)
        {
            try
            {
                filter = (filter ?? "").Trim();
                var lines = new List<string>();
                var counts = new Dictionary<string, int>();
                var known = Known();
                foreach (var prefab in ItemPrefab.Prefabs.OrderBy(p => p.ContentPackage?.Name).ThenBy(p => p.Name.Value))
                {
                    var (kind, text) = Describe(prefab, known);
                    if (kind == null) { continue; }
                    counts[kind] = counts.GetValueOrDefault(kind) + 1;
                    string package = prefab.ContentPackage?.Name ?? "?";
                    if (filter.Length > 0 && !Matches(filter, package, prefab.Name.Value, prefab.Identifier.Value)) { continue; }
                    lines.Add($"{prefab.Name.Value}[{prefab.Identifier}]（{package}）{kind}：{text}");
                }
                string summary = $"醫療物品：{string.Join("、", counts.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"))}" +
                    $"（自動判讀 {(MedicalKnowledge.Settings.Derive ? "開" : "關")}，排名最多 {MedicalKnowledge.Settings.DerivedWeight:0.##} 倍）";
                // 2.22.10 (V9, CWP123): the host's reports folder, not the mod's.
                string path = HostFiles.Path("reports", "meditems.txt");
                if (filter.Length == 0) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, summary + "\n" + string.Join("\n", lines) + "\n", Encoding.UTF8); }
                var shown = filter.Length == 0 ? lines.Where(l => l.Contains("｜自動判讀：")).ToList() : lines;
                return $"{summary}\n{(filter.Length > 0 ? $"符合「{filter}」的 {lines.Count} 種：" : "自動判讀用上的：")}\n{string.Join("\n", shown.Take(MaxLines))}" +
                    $"{(shown.Count > MaxLines ? $"\n…另外 {shown.Count - MaxLines} 種" : "")}" +
                    $"\n{(filter.Length == 0 ? $"全部寫到 {path}；" : "")}可以加關鍵字過濾（套件、名稱或 ID），例如 cwp_meditems Enhanced";
            }
            catch (Exception e)
            {
                ModLog.Error("Derivation.Command", e);
                return $"[CWP] cwp_meditems 失敗：{e.Message}";
            }
        }

        private static bool Matches(string filter, params string[] fields) =>
            fields.Any(f => f != null && f.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>
        /// What medical.xml's rows and Neurotrauma's tables say each item treats (by affliction name; medical.xml first),
        /// and the items medical.xml only has a &lt;Produce&gt; row for (a step: it makes a state).
        /// </summary>
        private static Dictionary<Identifier, (string Kind, SortedSet<string> For)> Known()
        {
            var known = new Dictionary<Identifier, (string Kind, SortedSet<string> For)>();
            foreach (var c in MedicalKnowledge.Conditions.Values)
            {
                foreach (var r in c.Remedies)
                {
                    if (r.Effect <= 0f || r.Source is not (MedicalKnowledge.Source.Table or MedicalKnowledge.Source.Neurotrauma)) { continue; }
                    string kind = r.Source == MedicalKnowledge.Source.Table ? "｜medical.xml" : "｜Neurotrauma";
                    if (!known.TryGetValue(r.Item, out var k)) { known[r.Item] = k = (kind, new SortedSet<string>()); }
                    else if (kind != k.Kind && r.Source == MedicalKnowledge.Source.Table) { known[r.Item] = k = (kind, k.For); }
                    k.For.Add(c.Prefab.Name.Value);
                }
            }
            foreach (var id in MedicalKnowledge.Vouched().Table.Where(i => !known.ContainsKey(i))) { known[id] = ("｜medical.xml", new SortedSet<string>()); }
            return known;
        }

        /// <summary>The item's kind and what CWP makes of it (kind null: not a medical item at all).</summary>
        private static (string Kind, string Text) Describe(ItemPrefab prefab, Dictionary<Identifier, (string Kind, SortedSet<string> For)> known)
        {
            var id = prefab.Identifier;
            if (ItemBans.Banned(id)) { return ("｜禁用", $"medical.xml 的 <Ban>：{(ItemBans.Why(id) is string why && why.Length > 0 ? why : "（沒寫原因）")}"); }
            if (!MedicalKnowledge.Allowed(id)) { return ("｜不用來治療", $"medical.xml 的 <Avoid>：{MedicalKnowledge.Avoided(id, null)}"); }
            string learnt = Efficacy.Learnt(id) is string l ? $"；這一局：{l}" : "";
            var origin = Efficacy.OriginOf(id);
            if (origin is Efficacy.Origin.Table or Efficacy.Origin.Native or Efficacy.Origin.Foreign ||
                (ItemCatalog.Of(prefab)?.Treats.Count ?? 0) > 0)
            {
                string kind = origin switch
                {
                    Efficacy.Origin.Table => "｜medical.xml",
                    Efficacy.Origin.Native => "｜Neurotrauma",
                    Efficacy.Origin.Foreign => "｜其他模組的宣告",
                    _ => "｜物品宣告",
                };
                var declared = ItemCatalog.Of(prefab)?.Treats ?? new Dictionary<Identifier, float>();
                return (kind, $"{(declared.Count > 0 ? $"宣告 {Treats(declared, positive: true)}" : "照 medical.xml 或 Neurotrauma 的程式")}" +
                    $"{(declared.Any(p => p.Value < 0f) ? $"；宣告會變糟 {Treats(declared, positive: false)}" : "")}{learnt}");
            }
            // Known only from medical.xml or Neurotrauma's tables (no declaration of its own: a cast, saline, drainage).
            if (known.TryGetValue(id, out var row))
            {
                string treats = row.For.Count == 0 ? "做出 medical.xml 列的狀態（前置步驟）" : $"治 {string.Join("、", row.For.Take(8))}{(row.For.Count > 8 ? $" 等 {row.For.Count} 種" : "")}";
                return (row.Kind, $"{treats}{learnt}");
            }
            var d = MedicalKnowledge.DerivedOf(id);
            if (d == null) { return (null, null); }
            var r = d.Result;
            string skill = r.Skill.Length > 0 ? $"；技能 {r.Skill}（不夠的不用）" : "";
            string harms = r.Harms.Count > 0 ? $"；副作用 {string.Join("、", r.Harms.Select(p => $"{Name(p.Key)} {p.Value:0.#}"))}" : "";
            string failure = r.FailureBenefit > 0f || r.FailureHarm > 0f ? $"；失敗時治 {r.FailureBenefit:0.#}、傷 {r.FailureHarm:0.#}" : "";
            if (d.Used) { return ("｜自動判讀", $"治 {Treats(d.Treats, positive: true)}{harms}{skill}{failure}{learnt}"); }
            string seen = r.Benefit > 0f ? $"（推得治 {r.Benefit:0.#}、傷 {r.Harm:0.#}、增益 {r.Buffs:0.#}）" : "";
            return ("｜不使用", $"{d.Why}{seen}{harms}{skill}");
        }

        /// <summary>"出血 30、燒傷 15" (positive) or what it makes worse (negative).</summary>
        private static string Treats(IReadOnlyDictionary<Identifier, float> treats, bool positive) =>
            string.Join("、", treats.Where(p => positive ? p.Value > 0f : p.Value < 0f).OrderByDescending(p => Math.Abs(p.Value))
                .Select(p => $"{Name(p.Key)} {Math.Abs(p.Value):0.#}"));

        /// <summary>An affliction's name, or the type's identifier when it is a type.</summary>
        private static string Name(Identifier key) => AfflictionPrefab.Prefabs.TryGet(key, out var p) ? p.Name.Value : key.Value;
    }
}
