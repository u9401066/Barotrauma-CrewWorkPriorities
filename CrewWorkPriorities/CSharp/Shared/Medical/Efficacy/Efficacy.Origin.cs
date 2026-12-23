using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Knowing in advance what is foreign: once a round (on first use, cached per item prefab), every item that declares
    /// a treatment is put in one of three kinds (<see cref="Classify"/>): medical.xml has a row for it; it is
    /// Neurotrauma's (the package of an affliction Neurotrauma runs, an add-on Neurotrauma registered, an item it runs
    /// code for, an item its own tables name); or it is another package's item claiming an affliction or type that a
    /// mod defines or overrides, whose claim nobody checked against that mod's model. The foreign ones are listed once
    /// in the console, rank below the proven ones (MedicalKnowledge.RankForeign), and cwp_medreport lists them with what
    /// was learnt about them this round; so are the items used by their derived effects (Derivation), a fourth kind. Also
    /// which afflictions the history samples for the judgement (<see cref="Trended"/>).
    /// </summary>
    internal static partial class Efficacy
    {
        /// <summary>Each item that declares a treatment: its kind, and the foreign claims ("bleeding、burn").</summary>
        private static Dictionary<Identifier, (Origin Origin, string Claims)> origins;
        /// <summary>The afflictions something is known to treat (sampled for their trend while learning).</summary>
        private static HashSet<Identifier> treatable;
        private static ref bool announced => ref Mine.announced;

        private static void ResetOrigins()
        {
            origins = null;
            treatable = null;
            announced = false;
        }

        /// <summary>Where the item's claim to treat comes from (<see cref="Origin.Other"/>: it declares nothing, or only for its own or vanilla's afflictions).</summary>
        internal static Origin OriginOf(Identifier item)
        {
            if (origins == null) { BuildOrigins(); }
            return origins.TryGetValue(item, out var o) ? o.Origin : Origin.Other;
        }

        /// <summary>Watch samples this affliction's trend for the judgement: learning is on and something is known to treat it.</summary>
        internal static bool Trended(Affliction a)
        {
            if (treatable == null)
            {
                treatable = new HashSet<Identifier>(MedicalKnowledge.Conditions.Values.Where(c => c.Remedies.Any(r => r.Effect > 0f)).Select(c => c.Prefab.Identifier));
            }
            return !a.Prefab.IsBuff && treatable.Contains(a.Identifier);
        }

        private static void BuildOrigins()
        {
            origins = new Dictionary<Identifier, (Origin, string)>();
            var (table, nt) = MedicalKnowledge.Vouched();
            var conditions = MedicalKnowledge.Conditions.Values.ToList();
            var vanilla = ContentPackageManager.VanillaCorePackage;
            // Neurotrauma's family, from its own registries (never a list of names): the packages of the afflictions it
            // runs, and the add-ons registered with it.
            var family = new HashSet<string>();
            // R37 nt-presence: its family is read from its own registries (afflictions it runs, add-ons registered with it)
            if (NtBridge.Present)
            {
                foreach (var c in conditions)
                {
                    if (c.Prefab.ContentPackage is ContentPackage p && p != vanilla && NtBridge.Affliction(c.Prefab.Identifier.Value) != null) { family.Add(p.Name); }
                }
                family.UnionWith(NtBridge.Addons());
            }
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                if (ItemCatalog.Of(prefab) is not ItemFacts facts || !facts.Treats.Values.Any(v => v > 0f)) { continue; }
                var id = prefab.Identifier;
                var package = prefab.ContentPackage;
                // R37 nt-presence: "native" means vouched by Neurotrauma's own item registry or its family
                bool native = NtBridge.Present && (nt.Contains(id) || NtBridge.ItemMod(id.Value) != null || (package != null && family.Contains(package.Name)));
                var claims = new List<string>();
                foreach (var (key, value) in facts.Treats)
                {
                    if (value <= 0f) { continue; }
                    // Defined or overridden by a mod other than the item's own: its claim was made against another model.
                    if (conditions.Any(c => (c.Prefab.Identifier == key || c.Prefab.AfflictionType == key) &&
                        c.Prefab.ContentPackage is ContentPackage p && p != vanilla && p != package))
                    {
                        claims.Add(key.Value);
                    }
                }
                origins[id] = (Classify(table.Contains(id), native, claims.Count > 0), string.Join("、", claims.Distinct()));
            }
            // Items that declare nothing, used by what their own effects do (MedicalKnowledge.Derived.cs): a fourth kind.
            foreach (var (id, claims) in MedicalKnowledge.DerivedClaims())
            {
                if (!origins.ContainsKey(id)) { origins[id] = (Origin.Derived, claims); }
            }
        }

        /// <summary>The items of one kind (the foreign ones, the derived ones), in package and name order.</summary>
        private static List<(ItemPrefab Prefab, string Claims)> ForeignItems(Origin kind = Origin.Foreign)
        {
            if (origins == null) { BuildOrigins(); }
            return origins.Where(p => p.Value.Origin == kind && ItemPrefab.Prefabs.ContainsKey(p.Key))
                .Select(p => (ItemPrefab.Prefabs[p.Key], p.Value.Claims))
                .OrderBy(p => p.Item1.ContentPackage?.Name).ThenBy(p => p.Item1.Name.Value).ToList();
        }

        /// <summary>Who would have checked them: Neurotrauma, or (without it) the mods that define those afflictions.</summary>
        // R37 nt-presence: the console line names the mod itself
        private static string Checker => NtBridge.Present ? NtContract.ModName : "定義那些病症的模組";

        /// <summary>From the first bot tick of a round: the console line listing the foreign items, once.</summary>
        private static void AnnounceForeign()
        {
            if (announced || !MedicalKnowledge.Settings.Use || !Config.Enabled || !Config.IsAuthority) { return; }
            announced = true;
            var foreign = ForeignItems();
            if (foreign.Count == 0) { return; }
            const int Shown = 40;
            var names = foreign.Take(Shown).Select(f => $"{f.Prefab.Name.Value}[{f.Prefab.Identifier}]（{f.Claims}）");
            Log.Line($"[CWP 相容] 其他模組的醫療物品 {foreign.Count} 種（沒有經過 {Checker} 核對，先照它們自己的宣告使用，沒效會自動停用）：" +
                $"{string.Join("、", names)}{(foreign.Count > Shown ? $"…（全部：cwp_medreport）" : "")}", Color.LightBlue);
        }

        private static string ForeignSummary()
        {
            int n = ForeignItems().Count, d = ForeignItems(Origin.Derived).Count;
            return (n == 0 ? "沒有其他模組的醫療物品" : $"其他模組的醫療物品 {n} 種（{(MedicalKnowledge.Settings.ForeignWeight >= 1f ? "照宣告" : $"排在已知的後面，最多 {MedicalKnowledge.Settings.ForeignWeight:0.##} 倍")}）") +
                (d == 0 ? "" : $"、自動判讀 {d} 種（排在最後，最多 {MedicalKnowledge.Settings.DerivedWeight:0.##} 倍）");
        }

        /// <summary>What was learnt about this item this round, per affliction ("出血：有效、燒傷：沒降 1 次"), or null.</summary>
        internal static string Learnt(Identifier item)
        {
            var learnt = pairs.Where(p => p.Key.Item == item)
                .Select(p => $"{AfflictionName(p.Key.Affliction)}：{(p.Value.Useless ? "沒效，這一局停用" : p.Value.Worked ? "有效" : p.Value.Failures > 0 ? $"沒降 {p.Value.Failures} 次" : "還不確定")}").ToList();
            return learnt.Count > 0 ? string.Join("、", learnt) : null;
        }

        /// <summary>
        /// For cwp_medreport: what was learnt this round, and every foreign item with its claims and its verdicts so far
        /// ("對 出血：有效", "沒降 1 次", "這一局停用").
        /// </summary>
        internal static string Report()
        {
            var lines = new List<string> { Summary() };
            foreach (var (prefab, claims) in ForeignItems())
            {
                lines.Add($"  {prefab.Name.Value}[{prefab.Identifier}]（{prefab.ContentPackage?.Name ?? "?"}；宣告治 {claims}）：{Learnt(prefab.Identifier) ?? "這一局還沒用過"}");
            }
            foreach (var (prefab, claims) in ForeignItems(Origin.Derived))
            {
                lines.Add($"  {prefab.Name.Value}[{prefab.Identifier}]（{prefab.ContentPackage?.Name ?? "?"}；自動判讀治 {claims}）：{Learnt(prefab.Identifier) ?? "這一局還沒用過"}");
            }
            foreach (var (item, affliction) in useless.Where(p => OriginOf(p.Item) is not (Origin.Foreign or Origin.Derived)))
            {
                lines.Add($"  {ItemName(item)}（{OriginName(OriginOf(item))}）治 {AfflictionName(affliction)}：沒效，這一局停用");
            }
            return string.Join("\n", lines);
        }

        private static string OriginName(Origin o) => o switch
        {
            Origin.Table => "medical.xml",
            Origin.Native => NtContract.ModName,
            Origin.Foreign => "其他模組",
            Origin.Derived => "自動判讀",
            _ => "物品宣告",
        };
    }
}
