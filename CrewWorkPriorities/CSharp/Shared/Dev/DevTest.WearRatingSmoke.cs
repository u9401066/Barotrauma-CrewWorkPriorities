using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3 (C) S-WR "裝備評分": the armour ratings on what is really loaded (cwp_board check, cwp:selftest; read-only).
    /// Every item prefab with a Wearable (vanilla and every enabled mod) is rated the way Outfit rates it: on an item of it
    /// when one is loaded, else from its definition. S-WR1 each has a class and a reason; S-WR2 the everyday score and the
    /// combat protection per mix are finite and within [−300, 100]; S-WR3 (IC1) a cursed item, one worse against a mix's
    /// main threat or with negative protection is refused as a combat pick by Outfit.CombatRefusal itself; S-WR4 (IC3)
    /// condition: 1 unless the prefab depends on it, a broken one refused; S-WR5 (IC6) the everyday protection through the
    /// one table equals 2.21.2's loop and the item's table equals its definition's; S-WR6 Enhanced Armaments' vests and
    /// rigs (OuterClothes) are combat candidates or say why not. Information only: negative and condition-dependent items,
    /// hazard-capable items (D3, read-only), who gets armour and what is kept for them, the mix per fight. The whole table
    /// goes to wearcheck.txt beside medcheck.txt; one [CWP 裝備] summary line a run.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The mixes' names in <see cref="ThreatMix.Kinds"/> order, for the lists.</summary>
        private static string[] MixNames => ThreatMix.Kinds.Select(k => k.Name).ToArray();

        /// <summary>S-WR: the sweep, its checks and its lists.</summary>
        private static void WearRatingSmoke()
        {
            var firstItem = new Dictionary<Identifier, Item>();
            var wornItems = new List<Item>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.GetComponent<Wearable>() == null) { continue; }
                wornItems.Add(item);
                if (!firstItem.ContainsKey(item.Prefab.Identifier)) { firstItem[item.Prefab.Identifier] = item; }
            }
            var rows = new List<Outfit.WearRow>();
            var s1 = new List<string>();
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                if (Outfit.WearableElement(prefab) == null) { continue; }
                try
                {
                    var row = Outfit.Rate(prefab, firstItem.TryGetValue(prefab.Identifier, out var item) ? item : null);
                    if (row == null) { continue; }
                    rows.Add(row);
                    if (row.Class.Length == 0 || row.Why.Length == 0) { s1.Add($"{ItemLabel(prefab)}：沒有分類或理由（{row.Class}）"); }
                }
                catch (Exception e) { s1.Add($"{ItemLabel(prefab)}：評分時出錯 {e.GetType().Name}：{e.Message}"); }
            }
            Sweep("裝備評分 S-WR1 每件可穿的都有分類和理由", s1, rows.Count, "種");
            Sweep("裝備評分 S-WR2 分數都是有限值、戰鬥防護在 −300..100", RangeFailures(rows), rows.Count, "種");
            Sweep("裝備評分 S-WR3 禁用、加重主要威脅、防護為負的不會被挑（IC1）", PickFailures(rows, firstItem), firstItem.Count, "種有實例");
            Sweep("裝備評分 S-WR4 耐久：原版只當同分時的比較、太破的不挑（IC3）", ConditionFailures(firstItem, wornItems), wornItems.Count, "件");
            var ic6 = rows.Where(r => !float.IsNaN(r.Legacy)).ToList();
            var s5 = ic6.Where(r => Math.Abs(r.Everyday - r.Legacy) > 1e-4f).Select(r => $"{ItemLabel(r.Prefab)}：平時防護 {r.Everyday:0.####}，2.21.2 算法 {r.Legacy:0.####}").ToList();
            s5.AddRange(rows.Where(r => r.TableMismatch != null).Select(r => $"{ItemLabel(r.Prefab)}：實例和定義的修正表不同（{r.TableMismatch}）"));
            Sweep("裝備評分 S-WR5 平時評分和 2.21.2 一致、實例和定義一致（IC6）", s5, ic6.Count, "種");
            Log($"裝備評分 IC6：{ic6.Count} 種有實例的衣物逐一比對，完全相同 {ic6.Count(r => r.Everyday == r.Legacy)} 種；其餘 {rows.Count - ic6.Count} 種沒有實例或不是衣物（只從定義評）", Color.LightBlue);
            Sweep("裝備評分 S-WR6 Enhanced Armaments 的背心和戰術背心是戰備候選（或說明原因）", ArmamentsFailures(rows), rows.Count(IsArmamentsVest), "種");
            var report = WearLists(rows);
            try { File.WriteAllLines(Path.Combine(Config.ModDir ?? "", "wearcheck.txt"), report); }
            catch (Exception e) { Log($"wearcheck.txt 寫不了：{e.Message}", Color.Orange); }
            string classes = string.Join("、", rows.GroupBy(r => r.Class).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"));
            string fights = Outfit.FightMixes.Count == 0 ? "本回合還沒有戰鬥" : string.Join("；", Outfit.FightMixes.Select(f => $"{f.Key}：{(f.Value.Length == 0 ? "沒有已知的敵人" : f.Value)}"));
            DebugConsole.NewMessage($"[CWP 裝備] 評分掃描：{rows.Count} 種可穿（{classes}）；有實例 {rows.Count(r => r.FromItem)}；耐久相關 {rows.Count(r => r.ConditionDependent != null)}；" +
                $"防危害 {HazardRows(rows).Count}；手持也能穿 {rows.Count(r => r.Slot != r.OldSlot)}（wornslot {(Fixes.WornSlot.On ? "開" : "關")}）；各戰鬥的組合：{fights}（機制：{Outfit.RatingMechanism}）", Color.LightBlue);
        }

        /// <summary>S-WR2: a score that isn't finite, or a combat protection outside [−300, 100].</summary>
        private static List<string> RangeFailures(List<Outfit.WearRow> rows)
        {
            var failures = new List<string>();
            foreach (var r in rows)
            {
                bool bad = !float.IsFinite(r.Everyday) || !float.IsFinite(r.Score) || r.Combat.Any(p => !float.IsFinite(p) || p < -300f || p > 100.001f);
                if (bad) { failures.Add($"{ItemLabel(r.Prefab)}：平時 {r.Everyday}、分數 {r.Score}、戰鬥 {string.Join("/", r.Combat.Select(p => p.ToString("0.#")))}"); }
            }
            return failures;
        }

        /// <summary>
        /// S-WR3 (IC1): for every loaded wearable kind and every mix, an item that is cursed, worse against the mix's main
        /// threat or negative in protection is refused by Outfit.CombatRefusal (the rule the planner and firstpick use).
        /// </summary>
        private static List<string> PickFailures(List<Outfit.WearRow> rows, Dictionary<Identifier, Item> firstItem)
        {
            var failures = new List<string>();
            foreach (var r in rows.Where(r => firstItem.ContainsKey(r.Prefab.Identifier)))
            {
                var item = firstItem[r.Prefab.Identifier];
                var table = Outfit.ModifiersOf(r.Prefab);
                foreach (var kind in ThreatMix.Kinds)
                {
                    var mix = Outfit.Rated(kind);
                    float protection = Outfit.CombatProtection(item, mix);
                    bool worse = table != null && table.Of(mix.Main.ToIdentifier()) > 1.0001f;
                    bool mustRefuse = r.Class == "禁用" || protection < 0f || worse;
                    if (mustRefuse && Outfit.CombatRefusal(item, mix) == null) { failures.Add($"{ItemLabel(r.Prefab)}：對 {mix.Name} 應該不挑（防護 {protection:0.#}），CombatRefusal 卻放行"); }
                }
            }
            return failures;
        }

        /// <summary>
        /// S-WR4 (IC3): an item whose prefab doesn't depend on its condition counts its protection in full whatever its
        /// condition (vanilla: Condition 1); every loaded wearable at or below brokenat is refused as a combat pick.
        /// </summary>
        private static List<string> ConditionFailures(Dictionary<Identifier, Item> firstItem, List<Item> wornItems)
        {
            var failures = new List<string>();
            foreach (var item in firstItem.Values)
            {
                if (Outfit.ConditionDependent(item) == null && Outfit.Condition(item) != 1f) { failures.Add($"{ItemLabel(item.Prefab)}：耐久不影響防護，Condition 卻是 {Outfit.Condition(item):0.##}"); }
            }
            foreach (var item in wornItems.Where(i => Outfit.Broken(i)))
            {
                if (Outfit.CombatRefusal(item, ThreatMix.Boarders, Outfit.BrokenAtDefault) == null) { failures.Add($"{ItemLabel(item.Prefab)}：耐久 {item.ConditionPercentage:0}%，CombatRefusal 卻放行"); }
            }
            return failures;
        }

        /// <summary>An Enhanced Armaments wearable whose Wearable is worn on the outer slot only (its vests and rigs).</summary>
        private static bool IsArmamentsVest(Outfit.WearRow r) =>
            (r.Prefab.ContentPackage?.Name ?? "").IndexOf("Enhanced Armaments", StringComparison.OrdinalIgnoreCase) >= 0 &&
            (Outfit.WearableElement(r.Prefab)?.GetAttributeString("slots", "") ?? "").Split(',').Select(s => s.Trim()).Where(s => !s.Equals("Any", StringComparison.OrdinalIgnoreCase))
                .SequenceEqual(new[] { "OuterClothes" }, StringComparer.OrdinalIgnoreCase);

        /// <summary>S-WR6: each EA vest or rig is a combat candidate, or its row says why not; every one is listed.</summary>
        private static List<string> ArmamentsFailures(List<Outfit.WearRow> rows)
        {
            var failures = new List<string>();
            var vests = rows.Where(IsArmamentsVest).ToList();
            foreach (var r in vests.Where(r => r.Class != "戰備候選" && r.Why.Length == 0)) { failures.Add($"{ItemLabel(r.Prefab)}：{r.Class}，沒有說明原因"); }
            if (vests.Count > 0 && Listing)
            {
                Log("Enhanced Armaments 背心：" + string.Join("、", vests.Select(r => $"{r.Prefab.Name.Value}＝{r.Class}（{r.Why}；速度 {r.Walk * 100f:+0;-0}%）")), Color.LightBlue);
            }
            return failures;
        }

        /// <summary>The rows that cut radiation sickness to half or less, or give a status tag a hazard's harm is kept off by (§4.4, read-only).</summary>
        private static List<(Outfit.WearRow Row, string What)> HazardRows(List<Outfit.WearRow> rows)
        {
            var guards = HazardGuardTags();
            var list = new List<(Outfit.WearRow, string)>();
            foreach (var r in rows)
            {
                var parts = new List<string>();
                if (r.Radiation <= 0.5f) { parts.Add($"輻射 ×{r.Radiation:0.##}"); }
                parts.AddRange(r.Tags.Where(t => guards.Contains(t.Tag)).Select(t => $"{t.Tag}{(t.Conditional ? "（有條件）" : "")}").Distinct());
                if (parts.Count > 0) { list.Add((r, string.Join("、", parts))); }
            }
            return list;
        }

        /// <summary>
        /// The status tags that keep a hazard's harm off (an affliction's effect that gives something harmful only to whoever
        /// lacks the tag: "neq cbrnsuit"), read from every loaded affliction.
        /// </summary>
        private static HashSet<Identifier> HazardGuardTags()
        {
            var tags = new HashSet<Identifier>();
            foreach (var a in AfflictionPrefab.Prefabs)
            {
                var effects = a.Effects.SelectMany(e => e.StatusEffects).Concat(a.PeriodicEffects.SelectMany(p => p.StatusEffects));
                foreach (var se in effects.Where(se => se?.Afflictions != null && se.Afflictions.Any(x => x?.Prefab != null && x.Strength > 0f && !x.Prefab.IsBuff)))
                {
                    foreach (var pc in se.propertyConditionals ?? new List<PropertyConditional>())
                    {
                        if (pc.Type == PropertyConditional.ConditionType.HasStatusTag && pc.ComparisonOperator == PropertyConditional.ComparisonOperatorType.NotEquals) { tags.UnionWith(pc.AttributeValueAsTags); }
                    }
                }
            }
            return tags;
        }

        /// <summary>The information lists (printed when listing) and the full table for wearcheck.txt.</summary>
        private static List<string> WearLists(List<Outfit.WearRow> rows)
        {
            var negative = rows.Where(r => r.Combat.Any(p => p < 0f)).ToList();
            var dependent = rows.Where(r => r.ConditionDependent != null).ToList();
            var hazard = HazardRows(rows);
            var held = rows.Where(r => r.Slot != r.OldSlot).ToList();
            var lines = new List<string>
            {
                $"防護為負（不會被挑）：{(negative.Count == 0 ? "無" : string.Join("、", negative.Select(r => r.Prefab.Name.Value)))}",
                $"防護隨耐久變（照耐久打折）：{(dependent.Count == 0 ? "無" : string.Join("、", dependent.Select(r => $"{r.Prefab.Name.Value}（{r.ConditionDependent}）")))}",
                $"防危害（唯讀，2.21.3 不換）：{(hazard.Count == 0 ? "無" : string.Join("、", hazard.Select(h => $"{h.Row.Prefab.Name.Value}（{h.What}）")))}",
                $"手持也能穿（2.21.2 不算衣服）：{(held.Count == 0 ? "無" : string.Join("、", held.Select(r => $"{r.Prefab.Name.Value}→{r.Slot}")))}",
                CrewLine(),
            };
            if (Listing) { foreach (var line in lines) { Log("裝備評分：" + line, Color.LightBlue); } }
            var report = lines.Select(l => "# " + l).ToList();
            report.Add("prefab\tmod\tclass\twhy\tslot\toldslot\tfromitem\teveryday\tscore\twalk\t" + string.Join("\t", MixNames) + "\trefusal\tcondition\tradiation\ttags");
            foreach (var r in rows.OrderBy(r => r.Class).ThenByDescending(r => r.Combat.Length > 1 ? r.Combat[1] : 0f))
            {
                report.Add($"{r.Prefab.Identifier}\t{r.Prefab.ContentPackage?.Name}\t{r.Class}\t{r.Why}\t{r.Slot}\t{r.OldSlot}\t{r.FromItem}\t{r.Everyday:0.##}\t{r.Score:0.##}\t{r.Walk:0.##}\t" +
                    string.Join("\t", r.Combat.Select(p => p.ToString("0.##"))) + $"\t{string.Join("/", r.Refusal.Select(x => x ?? "-"))}\t{r.ConditionDependent}\t{r.Radiation:0.##}\t{string.Join(",", r.Tags.Select(t => t.Tag.Value))}");
            }
            return report;
        }

        /// <summary>Who gets armour on this crew and what is kept for them (firstpick), in words.</summary>
        private static string CrewLine()
        {
            var bots = Character.CharacterList.Where(Config.IsManagedBot).ToList();
            if (bots.Count == 0) { return "船員：沒有受管的 bot"; }
            string who = string.Join("、", bots.Select(b => $"{b.Name}{(Outfit.ArmourCandidate(b) ? "（穿護甲）" : "")}"));
            var kept = Outfit.Kept();
            string list = !Fixes.FirstPick.On ? "firstpick 關閉" : kept.Count == 0 ? "沒有留給誰的" : string.Join("、", kept.Select(k => $"{k.Key.Name}→{k.Value.Name}"));
            return $"船員：{who}；留給前線：{list}";
        }
    }
}
