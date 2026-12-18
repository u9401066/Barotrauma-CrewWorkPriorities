// 2.21.3 C (SPEC v2 8, S-WR "裝備評分"; package R3): the rating sweep over every loaded wearable. Smoke and edge checks on
// the real content of this round, not the rules again: each value is compared with a second, independent way to get it
// (the 2.21.2 formula on a live item's own component, the definition through vanilla's loaders) or with what the crew is.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// S-WR: every item prefab with a &lt;Wearable&gt; is classified (everyday slot / combat candidate / diving gear / not
    /// Outfit's / blocked, with the reason); its protection per threat mix is finite and within [−300, 100] (negative ones
    /// listed); a live one's everyday score for a reference bot is finite; IC6: Outfit's everyday protection through the
    /// shared table equals the 2.21.2 formula on the live item's own component; cursed or worn-out armour is never a combat
    /// pick; condition-dependent prefabs and hazard-capable items (radiation ≤ 0.5, or a status tag an affliction's guard
    /// tests) are listed (read-only, D3); Enhanced Armaments' outer-only armour is a combat candidate, blocked, or a pressure
    /// suit by its own definition (DivingGear's; vanilla drops deep-diving gear indoors in a fight); the
    /// fighters (armour candidates) with reasons; a legacy round rates as 2.21.2. One [CWP 裝備] summary line per round.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The round whose [CWP 裝備] summary line was printed.</summary>
        private static double wearSweepRound = double.NaN;
        private static readonly Identifier RadiationId = "radiationsickness".ToIdentifier();
        private static readonly string[] DivingTagNames = { "diving", "deepdiving", "lightdiving" };

        /// <summary>The live check's group "裝備評分" (S-WR).</summary>
        private static void WearRatingSmoke()
        {
            if (Submarine.MainSub == null || !Config.IsAuthority) { if (!liveRun) { Log("裝備評分：沒有回合，略過", Color.Orange); } return; }
            var live = new Dictionary<Identifier, Item>();
            foreach (var item in Item.ItemList)
            {
                if (!item.Removed && item.GetComponent<Wearable>() != null && !live.ContainsKey(item.Prefab.Identifier)) { live[item.Prefab.Identifier] = item; }
            }
            var prefabs = ItemPrefab.Prefabs.Where(p => Outfit.WearableElement(p) != null || live.ContainsKey(p.Identifier)).ToList();
            var reference = Character.CharacterList.FirstOrDefault(Config.IsManagedBot);
            var guardTags = GuardTagsOfAfflictions();
            var classes = new Dictionary<string, int>();
            var broke = new List<string>();
            var range = new List<string>();
            var negative = new List<string>();
            var identity = new List<string>();
            var cursed = new List<string>();
            var dependent = new List<string>();
            var hazard = new List<string>();
            var ea = new List<string>();
            var eaWrong = new List<string>();
            int compared = 0, candidates = 0;
            float worst = 0f;
            foreach (var p in prefabs)
            {
                live.TryGetValue(p.Identifier, out var item);
                try
                {
                    // Review (R3): a live item's table first, so a prefab whose wearable the definition reader can't find
                    // is rated by its component here as in play (the prefab-only calls below read the cached table).
                    if (item != null) { Outfit.ModifiersOf(item); }
                    string kind = WearClass(p, item, out string why);
                    classes[kind] = classes.TryGetValue(kind, out int n) ? n + 1 : 1;
                    if (kind == "戰甲候選") { candidates++; }
                    foreach (var mix in ThreatMix.Fixed)
                    {
                        float v = Outfit.CombatProtection(p, mix);
                        if (float.IsNaN(v) || float.IsInfinity(v) || v < -300f || v > 100f) { range.Add($"{ItemLabel(p)} 對{mix.Name} {v}"); }
                        else if (v < 0f && kind == "戰甲候選") { negative.Add($"{p.Name.Value}[{p.Identifier}] 對{mix.Name} {v:0.#}"); }
                    }
                    if (item != null && Outfit.EverydaySlot(item) != InvSlotType.None && reference != null && !float.IsFinite(Outfit.EverydayScore(reference, item)))
                    {
                        range.Add($"{ItemLabel(p)} 平時評分不是數字");
                    }
                    if (item != null && Outfit.EverydaySlot(item) is InvSlotType.Head or InvSlotType.OuterClothes or InvSlotType.InnerClothes)
                    {
                        compared++;
                        float before = LegacyProtection(item), after = Outfit.Protection(item), table = Outfit.ProtectionOf(Outfit.ModifiersOf(item), ThreatMix.Everyday);
                        worst = Math.Max(worst, Math.Max(Math.Abs(before - after), Math.Abs(table - after)));
                        if (Math.Abs(before - after) > 1e-4f || Math.Abs(table - after) > 1e-4f) { identity.Add($"{ItemLabel(p)} 2.21.2 {before:0.####} → 現在 {after:0.####}（表 {table:0.####}，{Outfit.ModifiersOf(item).Source}）"); }
                    }
                    // Review (R3): the cursed reason from a second source too (the definition's effects through vanilla's
                    // loader), so a live measure that misses it is caught rather than compared with itself.
                    if (item != null && (Outfit.CombatWear(item).Blocked ?? Outfit.PrefabWear(p).Blocked) is string blocked &&
                        Outfit.CombatRefusal(item, ThreatMix.Boarders, Outfit.BrokenAtDefault) == null)
                    {
                        cursed.Add($"{ItemLabel(p)}（{blocked}）卻可以當戰甲");
                    }
                    if (Outfit.ConditionDependent(p, item, out string how)) { dependent.Add($"{p.Name.Value}[{p.Identifier}]：{how}"); }
                    if (HazardCapable(p, item, guardTags) is string guards) { hazard.Add($"{p.Name.Value}[{p.Identifier}]：{guards}"); }
                    if (EaOuterArmour(p))
                    {
                        ea.Add($"{p.Identifier}＝{kind}{(kind == "戰甲候選" ? "" : $"（{why}）")}");
                        // A pressure suit is DivingGear's, but only when its own definition says so (not by the tags the class read).
                        bool suit = kind == "潛水裝" && PressureSuit(p);
                        if (kind != "戰甲候選" && !kind.StartsWith("封鎖") && !suit && Outfit.CombatProtection(p, ThreatMix.Boarders) > 0f)
                        {
                            eaWrong.Add($"{p.Identifier}：{kind}（{why}{(kind == "潛水裝" ? "，定義裡卻沒有抗壓" : "")}）");
                        }
                    }
                }
                catch (Exception e) { broke.Add($"{ItemLabel(p)}：{e.GetType().Name} {e.Message}"); }
            }
            Sweep("裝備評分 S-WR 1 每件穿戴物都分得出類別（沒有例外）", broke, prefabs.Count, "種");
            Sweep("裝備評分 S-WR 2 每種威脅組合的防護都是有限值、在 −300..100", range, prefabs.Count * ThreatMix.Fixed.Count, "組");
            Sweep($"裝備評分 S-WR 3 IC6 平時防護與 2.21.2 算法一致（最大差 {worst:0.######}）", identity, compared, "件在船上的");
            Sweep("裝備評分 S-WR 4 被封鎖（受詛咒）的不會當戰甲", cursed, live.Count, "件在船上的");
            Sweep("裝備評分 S-WR 5 Enhanced Armaments 的外衣護甲是戰甲候選（或被封鎖、或定義裡有抗壓的潛水裝）", eaWrong, ea.Count, "件");
            WornOutEdge();
            FightersEdge();
            LegacyRatingEdge(live.Values);
            KnownMixEdge();
            if (wearSweepRound != WorldState.RoundStart || Listing)
            {
                wearSweepRound = WorldState.RoundStart;
                CrewWorkPriorities.Log.Line($"[CWP 裝備] 評分掃描：穿戴物 {prefabs.Count} 種（{string.Join("、", classes.OrderByDescending(c => c.Value).Select(c => $"{c.Key} {c.Value}"))}）、" +
                    $"負防護 {negative.Count}、耐久相關 {dependent.Count}、防危害 {hazard.Count}、EA 外衣護甲 {ea.Count}；rating {(Fixes.Rating.On ? "開" : "關")}、firstpick {(Fixes.FirstPick.On ? "開" : "關")}（機制：戰備換裝）", Color.LightBlue);
            }
            if (!Listing) { return; }
            Log($"  裝備評分：負防護（{negative.Count}）{Few(negative)}");
            Log($"  裝備評分：防護隨耐久變的（{dependent.Count}，照耐久打折）{Few(dependent)}");
            Log($"  裝備評分：防危害（輻射 ≤ 0.5 或給防護標籤 {string.Join("、", guardTags.Keys.Select(t => t.Value))}；只列出，2.21.3 不換）（{hazard.Count}）{Few(hazard)}");
            Log($"  裝備評分：Enhanced Armaments 外衣護甲（{ea.Count}）{Few(ea)}");
        }

        /// <summary>
        /// The prefab's class with its reason: "潛水裝", "包包", "封鎖：…", "不是自動換裝的", "戰甲候選" (single-slot armour
        /// with protection; "平時也換" or why peace leaves it alone), "平時衣物". A live item is measured as Outfit does; a
        /// prefab with none from its definition.
        /// </summary>
        private static string WearClass(ItemPrefab p, Item item, out string why)
        {
            why = "";
            if (DivingTagNames.Any(t => p.Tags.Contains(t.ToIdentifier())) || (item != null && DivingGear.IsDivingGear(item))) { why = "潛水裝備歸 DivingGear"; return "潛水裝"; }
            InvSlotType slot;
            string blocked;
            if (item != null)
            {
                if (Outfit.EverydaySlot(item) == InvSlotType.Bag) { why = "平時換的包包"; return "包包"; }
                var wear = Outfit.CombatWear(item);
                slot = wear.Slot;
                blocked = wear.Blocked;
            }
            else
            {
                slot = DefinedSlot(p, out why);
                blocked = slot == InvSlotType.None ? null : Outfit.PrefabWear(p).Blocked;
            }
            if (slot == InvSlotType.Bag) { why = "包包"; return "包包"; }
            if (slot == InvSlotType.None) { if (why.Length == 0) { why = "多部位的套裝、燈具或功能性裝備"; } return "不是自動換裝的"; }
            if (blocked != null) { why = blocked; return $"封鎖：{blocked}"; }
            float best = ThreatMix.Fixed.Skip(1).Max(m => Outfit.CombatProtection(p, m));
            if (best <= 0f) { why = "沒有防護"; return "平時衣物"; }
            why = item == null ? "依定義" : Outfit.EverydaySlot(item) != InvSlotType.None ? "平時也換" : "平時不換（手也能拿：只在戰備時算）";
            return "戰甲候選";
        }

        /// <summary>The single slot of a prefab's &lt;Wearable slots&gt; (Any left out) as CombatInfo would take it; None with the reason.</summary>
        private static InvSlotType DefinedSlot(ItemPrefab p, out string why)
        {
            why = "";
            var wearable = Outfit.WearableElement(p);
            if (wearable == null) { why = "沒有 Wearable 定義"; return InvSlotType.None; }
            foreach (var c in p.ConfigElement.Elements())
            {
                var type = typeof(ItemComponent).Assembly.GetType($"Barotrauma.Items.Components.{c.Name.LocalName}", false, true);
                if ((type != null && typeof(Powered).IsAssignableFrom(type)) || c.Name.LocalName.Equals("StatusHUD", StringComparison.OrdinalIgnoreCase)) { why = $"功能性（{c.Name.LocalName}）"; return InvSlotType.None; }
            }
            if (wearable.Elements().SelectMany(e => e.Elements()).Any(e => e.Name.LocalName.Equals("LightComponent", StringComparison.OrdinalIgnoreCase))) { why = "功能性（穿戴燈）"; return InvSlotType.None; }
            var slots = new HashSet<InvSlotType>();
            foreach (string combo in wearable.GetAttributeString("slots", "Any").Split(','))
            {
                var s = InvSlotType.None;
                foreach (string part in combo.Split('+'))
                {
                    if (Enum.TryParse(part.Trim(), true, out InvSlotType one)) { s |= one; }
                }
                if (s != InvSlotType.Any && s != InvSlotType.None) { slots.Add(s); }
            }
            if (slots.Count != 1) { why = $"部位 {wearable.GetAttributeString("slots", "Any")}"; return InvSlotType.None; }
            var only = slots.First();
            if (only == InvSlotType.Bag) { return InvSlotType.Bag; }
            if (Array.IndexOf(Outfit.CombatSlots, only) < 0) { why = $"部位 {only}"; return InvSlotType.None; }
            return only;
        }

        /// <summary>
        /// IC6's second way: Outfit's 2.21.2 protection formula on the live item's own Wearable component (its limbs and
        /// modifiers as vanilla built them), with the everyday weights summed as 2.21.2 did.
        /// </summary>
        private static float LegacyProtection(Item item)
        {
            var wearable = item.GetComponent<Wearable>();
            float coverage = (wearable.limbType ?? Array.Empty<LimbType>()).Distinct().Sum(Outfit.LimbShare);
            var modifiers = wearable.DamageModifiers?.ToList() ?? new List<DamageModifier>();
            var mix = ThreatMix.Everyday;
            float shield = 0f;
            for (int i = 0; i < mix.Count; i++)
            {
                var id = mix.Id(i).ToIdentifier();
                var type = AfflictionPrefab.Prefabs.ContainsKey(id) ? AfflictionPrefab.Prefabs[id].AfflictionType : id;
                float multiplier = 1f;
                foreach (var modifier in modifiers)
                {
                    if (!modifier.MatchesAffliction(id, type)) { continue; }
                    float sector = MathHelper.Clamp((modifier.ArmorSector.Y - modifier.ArmorSector.X) / 360f, 0f, 1f);
                    float m = MathHelper.Clamp(modifier.DamageMultiplier * modifier.ProbabilityMultiplier, 0f, 3f);
                    multiplier *= 1f - (1f - m) * sector;
                }
                shield += mix.Weight(i) * (1f - multiplier);
            }
            float total = Enumerable.Range(0, mix.Count).Select(mix.Weight).Sum();
            return 100f * coverage * shield / total;
        }

        /// <summary>Status tags an affliction's effects test with "not equal" (vanilla's HasStatusTag guard, e.g. Ignis Latex's cbrnsuit), with the afflictions.</summary>
        private static Dictionary<Identifier, List<Identifier>> GuardTagsOfAfflictions()
        {
            var tags = new Dictionary<Identifier, List<Identifier>>();
            foreach (var a in AfflictionPrefab.Prefabs)
            {
                var effects = a.Effects.SelectMany(x => x.StatusEffects).Concat(a.PeriodicEffects.SelectMany(x => x.StatusEffects));
                foreach (var pc in effects.Where(se => se?.propertyConditionals != null).SelectMany(se => se.propertyConditionals))
                {
                    if (pc.Type != PropertyConditional.ConditionType.HasStatusTag || pc.ComparisonOperator != PropertyConditional.ComparisonOperatorType.NotEquals) { continue; }
                    foreach (var tag in pc.AttributeValueAsTags)
                    {
                        if (!tags.TryGetValue(tag, out var list)) { tags[tag] = list = new List<Identifier>(); }
                        if (!list.Contains(a.Identifier)) { list.Add(a.Identifier); }
                    }
                }
            }
            return tags;
        }

        /// <summary>Why the prefab could keep a hazard off (null: it can't): radiation sickness cut to ≤ 0.5, or a guard's status tag while worn (marked when conditional).</summary>
        private static string HazardCapable(ItemPrefab p, Item item, Dictionary<Identifier, List<Identifier>> guardTags)
        {
            var parts = new List<string>();
            var table = Outfit.ModifiersOf(p);
            float rad = table.Multiplier(RadiationId);
            if (table.Coverage > 0f && rad <= 0.5f) { parts.Add($"輻射 ×{rad:0.##}（覆蓋 {table.Coverage:0.##}）"); }
            foreach (var se in Outfit.EffectsOf(p, item).Where(se => se != null && se.Type == ActionType.OnWearing))
            {
                foreach (var tag in guardTags.Keys.Where(se.HasTag))
                {
                    parts.Add($"標籤 {tag}（擋 {string.Join("、", guardTags[tag].Select(x => x.Value))}{(se.HasConditions ? "，有條件" : "")}）");
                }
            }
            return parts.Count == 0 ? null : string.Join("；", parts.Distinct());
        }

        /// <summary>IC3 on the live items: single-slot armour at or below brokenat % is never a combat pick; below 25 % has the report text.</summary>
        private static void WornOutEdge()
        {
            var armour = Item.ItemList.Where(i => !i.Removed && Outfit.CombatSlot(i) != InvSlotType.None && Outfit.Broken(i, Outfit.BrokenAtDefault)).ToList();
            if (armour.Count == 0) { return; }
            var wrong = armour.Where(i => Outfit.CombatRefusal(i, ThreatMix.Boarders, Outfit.BrokenAtDefault) == null || Outfit.WornOutText(i) == null)
                .Select(i => $"{i.Name}（{i.ConditionPercentage:0}%）").ToList();
            Sweep($"裝備評分 IC3 耐久 ≤ {Outfit.BrokenAtDefault:0}% 的護甲不會當戰甲、換下時會回報", wrong, armour.Count, "件");
        }

        /// <summary>
        /// The real crew's armour candidates with their reasons (firstpick's fighters; = S-CC 3's list once CombatRoles is merged):
        /// no caregiver or fixer is one (IB8); the items kept for them now are listed.
        /// </summary>
        private static void FightersEdge()
        {
            var bots = Character.CharacterList.Where(Config.IsManagedBot).ToList();
            if (bots.Count == 0) { return; }
            var words = new List<string>();
            var wrong = new List<string>();
            foreach (var c in bots)
            {
                bool yes = Outfit.Fighter(c, out string why);
                words.Add($"{c.Name}：{(yes ? "是" : "否")}（{why}）");
                bool light = WorldState.IsCaregiver(c) || c.Info?.Job?.PrimarySkill?.Identifier.Value is "mechanical" or "electrical";
                if (yes && light) { wrong.Add($"{c.Name}（{why}）"); }
            }
            Sweep("裝備評分 firstpick：醫官／技師不是戰甲候選", wrong, bots.Count, "個 bot");
            if (!Listing) { return; }
            Log($"  裝備評分：戰甲候選 {string.Join("；", words)}");
            var kept = Outfit.KeptNow.Select(k => $"{k.Key.Name} → {k.Value.Name}").ToList();
            Log($"  裝備評分：留給前線（{(Fixes.FirstPick.On ? "firstpick 開" : "firstpick 關")}，{kept.Count}）{Few(kept)}");
        }

        /// <summary>Row 19: with rating off (legacy or the switch) every combat protection is the everyday one and condition counts 1.</summary>
        private static void LegacyRatingEdge(IEnumerable<Item> live)
        {
            if (Fixes.Rating.On) { return; }
            var armour = live.Where(i => Outfit.CombatSlot(i) != InvSlotType.None).ToList();
            var wrong = armour.Where(i => Outfit.CombatProtection(i, ThreatMix.Boarders) != Outfit.CombatProtection(i, ThreatMix.Everyday) ||
                Outfit.CombatProtection(i, ThreatMix.Monsters) != Outfit.CombatProtection(i, ThreatMix.Everyday) || Outfit.Condition(i) != 1f).Select(i => i.Name).ToList();
            // Review (R3): and against the 2.21.2 formula on the live component (a second way), for what Outfit wears in peace.
            wrong.AddRange(armour.Where(i => Outfit.EverydaySlot(i) != InvSlotType.None && Math.Abs(Outfit.CombatProtection(i, ThreatMix.Boarders) - LegacyProtection(i)) > 1e-4f)
                .Select(i => $"{i.Name} 對登艦者 {Outfit.CombatProtection(i, ThreatMix.Boarders):0.####} ≠ 2.21.2 {LegacyProtection(i):0.####}"));
            if (Fixes.LegacyRound && Fixes.FirstPick.On) { wrong.Add("legacy 回合 firstpick 還開著"); }
            Sweep("裝備評分 rating 關：戰備評分照 2.21.2（日常加權、耐久不打折）", wrong, armour.Count, "件");
        }

        /// <summary>IC2 on the round's known intruders, if any: their blended mix is non-empty with finite weights and each one has a kind.</summary>
        private static void KnownMixEdge()
        {
            var known = WorldState.Intruders.Where(c => c != null && !c.Removed && !c.IsDead).ToList();
            if (known.Count == 0) { return; }
            var mix = Outfit.FightMix(known, null);
            bool ok = !mix.IsEmpty && mix.Total > 0f && float.IsFinite(mix.Total);
            Check("裝備評分 IC2：已知入侵者的威脅組合", ok, $"{mix.Name}（{string.Join("、", known.Select(c => $"{c.DisplayName}={Outfit.MixOf(c).Name}"))}）");
        }

        /// <summary>Enhanced Armaments' armour worn only on the outer slot (M1: its vests and rigs, its bodyarmor overrides).</summary>
        private static bool EaOuterArmour(ItemPrefab p) =>
            (p.ContentPackage?.Name ?? "").IndexOf(EnhancedArmaments.PackageName, StringComparison.OrdinalIgnoreCase) >= 0 &&
            Outfit.WearableElement(p) is ContentXElement w && w.GetAttributeString("slots", "Any").Trim().Equals("OuterClothes", StringComparison.OrdinalIgnoreCase) &&
            w.Elements().Any(e => e.Name.LocalName.Equals("damagemodifier", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// The wearable's definition gives pressure protection (a StatusEffect with PressureProtection &gt; 0): a real diving
        /// suit, read from the XML, not from the tags. Enhanced Armaments' suits (scp_interceptorsuit, scp_combathardsuit,
        /// scp_renegadedivingsuit, its combatdivingsuit override) give 5750-6500 and no hull air without a tank; vanilla drops
        /// "deepdiving" gear indoors at priority 50 and up (HumanAIController.UnequipUnnecessaryItems), so they aren't armour.
        /// </summary>
        private static bool PressureSuit(ItemPrefab p) =>
            Outfit.WearableElement(p)?.Element?.Descendants().Any(e => e.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase) &&
                e.Attributes().Any(a => a.Name.LocalName.Equals("PressureProtection", StringComparison.OrdinalIgnoreCase) &&
                    float.TryParse(a.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) && v > 0f)) == true;
    }
}
