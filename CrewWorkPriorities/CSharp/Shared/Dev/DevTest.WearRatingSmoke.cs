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
    /// combat protection per mix are finite and within [−300, 100]; S-WR3 (IC1) the sweep's refusals agree with
    /// Outfit.CombatRefusal and nothing on firstpick's kept list is cursed, worse or unprotective; S-WR4 (IC3) two items of
    /// one prefab at different conditions score apart by the tie-break only (unless the prefab depends on condition) and
    /// nothing kept is broken; S-WR5 (IC6) the everyday protection through the one table equals 2.21.2's loop and the
    /// item's table equals its definition's; S-WR6 with wornslot on no Enhanced Armaments vest or rig worn on the outer
    /// slot is left out of Outfit for its slots. Information only: negative and condition-dependent items,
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
            var s3 = PickFailures(rows, firstItem, out int picks);
            Sweep("裝備評分 S-WR3 禁用、加重主要威脅、防護為負的不會被挑（IC1）", s3, picks, "項（種×組合、留給前線的）");
            var s4 = ConditionFailures(wornItems, out int pairs);
            Sweep("裝備評分 S-WR4 耐久：原版只當同分時的比較、太破的不挑（IC3）", s4, pairs, "項（同種不同耐久、留給前線的）");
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

        /// <summary>The kinds' index a combat score rates by now (<see cref="Outfit.Rated"/>: every kind is the everyday mix with &lt;GearFixes rating&gt; off).</summary>
        private static int RatedIndex(int kind) => Fixes.Rating.On ? kind : 0;

        /// <summary>
        /// S-WR3 (IC1). (a) The sweep's refusal (<see cref="Outfit.Rate"/>, from the item's own fresh table) and the rule the
        /// pickers use (Outfit.CombatRefusal, from the round's cached table) agree for every loaded kind and mix, so what
        /// wearcheck.txt lists as refused is what the pickers refuse. (b) The real picker's outcome: nothing on firstpick's
        /// kept list (<see cref="Outfit.Kept"/>) is cursed, worse against the boarders' main threat or without protection.
        /// </summary>
        private static List<string> PickFailures(List<Outfit.WearRow> rows, Dictionary<Identifier, Item> firstItem, out int checkedCount)
        {
            var failures = new List<string>();
            checkedCount = 0;
            var kinds = ThreatMix.Kinds;
            foreach (var r in rows.Where(r => firstItem.ContainsKey(r.Prefab.Identifier)))
            {
                var item = firstItem[r.Prefab.Identifier];
                for (int i = 0; i < kinds.Count; i++)
                {
                    checkedCount++;
                    string sweep = r.Refusal.Length > RatedIndex(i) ? r.Refusal[RatedIndex(i)] : null;
                    string rule = Outfit.CombatRefusal(item, kinds[i]);
                    if ((sweep == null) != (rule == null)) { failures.Add($"{ItemLabel(r.Prefab)}：對 {kinds[i].Name} 掃描說「{sweep ?? "可挑"}」，CombatRefusal 說「{rule ?? "可挑"}」"); }
                }
            }
            var byId = rows.GroupBy(r => r.Prefab.Identifier).ToDictionary(g => g.Key, g => g.First());
            foreach (var (item, fighter) in Outfit.Kept())
            {
                checkedCount++;
                if (!byId.TryGetValue(item.Prefab.Identifier, out var r)) { failures.Add($"{ItemLabel(item.Prefab)}：留給 {fighter.Name}，掃描裡卻沒有這種"); continue; }
                int b = RatedIndex(1);
                if (r.Class == "禁用" || (r.Refusal.Length > b && r.Refusal[b] != null) || r.Combat.Length <= b || r.Combat[b] <= 0f)
                {
                    failures.Add($"{ItemLabel(item.Prefab)}：留給前線的 {fighter.Name}，卻是不該挑的（{r.Class}；{(r.Refusal.Length > b ? r.Refusal[b] : null) ?? "防護不是正的"}）");
                }
            }
            return failures;
        }

        /// <summary>
        /// S-WR4 (IC3), outcomes on real items. (a) Two loaded items of one prefab and one quality at different conditions:
        /// where the prefab's protection doesn't depend on condition their combat scores differ by the tie-break only (at
        /// most 2 points) and the better-kept one is never lower; where it does, the better-kept one is never lower.
        /// (b) Nothing on firstpick's kept list is at or below brokenat.
        /// </summary>
        private static List<string> ConditionFailures(List<Item> wornItems, out int checkedCount)
        {
            var failures = new List<string>();
            checkedCount = 0;
            var mix = Outfit.Rated(ThreatMix.Boarders);
            foreach (var group in wornItems.Where(i => Outfit.CombatRefusal(i, mix) == null).GroupBy(i => (i.Prefab.Identifier, i.Quality)))
            {
                var items = group.OrderBy(Outfit.ConditionShare).ToList();
                var (low, high) = (items.First(), items.Last());
                if (Outfit.ConditionShare(high) - Outfit.ConditionShare(low) < 0.01f) { continue; }
                checkedCount++;
                float lowScore = Outfit.CombatScore(null, low, mix), highScore = Outfit.CombatScore(null, high, mix);
                bool dependent = Outfit.ConditionDependent(high) != null;
                if (highScore < lowScore - 0.001f || (!dependent && highScore - lowScore > 2.001f))
                {
                    failures.Add($"{ItemLabel(high.Prefab)}：耐久 {high.ConditionPercentage:0}% 得 {highScore:0.##}，{low.ConditionPercentage:0}% 得 {lowScore:0.##}（{(dependent ? "防護隨耐久變" : "原版：只差同分比較")}）");
                }
            }
            foreach (var (item, fighter) in Outfit.Kept())
            {
                checkedCount++;
                if (Outfit.Broken(item, Outfit.BrokenAtDefault)) { failures.Add($"{ItemLabel(item.Prefab)}：耐久 {item.ConditionPercentage:0}%，卻留給前線的 {fighter.Name}"); }
            }
            return failures;
        }

        /// <summary>An Enhanced Armaments wearable whose Wearable is worn on the outer slot only (its vests and rigs).</summary>
        private static bool IsArmamentsVest(Outfit.WearRow r) =>
            (r.Prefab.ContentPackage?.Name ?? "").IndexOf("Enhanced Armaments", StringComparison.OrdinalIgnoreCase) >= 0 &&
            (Outfit.WearableElement(r.Prefab)?.GetAttributeString("slots", "") ?? "").Split(',').Select(s => s.Trim()).Where(s => !s.Equals("Any", StringComparison.OrdinalIgnoreCase))
                .SequenceEqual(new[] { "OuterClothes" }, StringComparer.OrdinalIgnoreCase);

        /// <summary>S-WR6: with wornslot on, no EA vest or rig worn on the outer slot is "not Outfit's" except as a device; every one is listed with its class.</summary>
        private static List<string> ArmamentsFailures(List<Outfit.WearRow> rows)
        {
            var failures = new List<string>();
            var vests = rows.Where(IsArmamentsVest).ToList();
            // With wornslot on a vest worn on the outer slot is clothing of that slot: "not Outfit's" may only mean a device.
            foreach (var r in vests.Where(r => Fixes.WornSlot.On && r.Class == "不歸換裝管" && !r.Why.StartsWith("裝置", StringComparison.Ordinal)))
            {
                failures.Add($"{ItemLabel(r.Prefab)}：穿在外衣位置卻不算衣服（{r.Why}）");
            }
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
