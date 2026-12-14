using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3 (C): an armour's condition. In vanilla a worn item's damage modifiers ignore its condition (Limb.AddDamage
    /// reads the worn items' modifiers as they are) and hits don't wear armour down, so condition only breaks a tie
    /// (<see cref="Condition"/> is 1). A prefab whose protection does depend on its condition (an OnWearing or OnDamaged
    /// effect on the wearer under a Condition conditional: a mod's) is flagged and, with &lt;GearFixes rating&gt;, counted by
    /// its condition. Below brokenat it is never picked (<see cref="Broken"/>); below 25 % a restore reports it once
    /// (<see cref="ReportWornOut"/>). No repair errand (SPEC D4): vanilla's repair AI doesn't look at loose wearables.
    /// Also the S-WR sweep's row of a wearable prefab (<see cref="Rate"/>): measured on an item of it, else from its
    /// definition, with IC6's two identity checks (the item's table against the definition's, 2.21.2's loop against Info).
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>Below this condition (%) an armour taken off after a fight is reported once ("耐久 n%，下次挑別件").</summary>
        internal const float WornOutPercent = 25f;
        /// <summary>The planner's default brokenat (%) until &lt;GearFixes brokenat&gt; is read (R2's Fixes.Gear.cs).</summary>
        internal const float BrokenAtDefault = 5f;
        /// <summary>The mechanism every line and count of the ratings names (= Audit.Mechanism.CombatGear).</summary>
        internal const string RatingMechanism = "戰備換裝";
        private static readonly Identifier ConditionProperty = "condition".ToIdentifier();
        private static readonly Identifier ConditionPercentProperty = "conditionpercentage".ToIdentifier();

        /// <summary>Per prefab this round: why its protection depends on its condition ("" : it doesn't).</summary>
        private static readonly Dictionary<Identifier, string> conditionDependent = new Dictionary<Identifier, string>();
        /// <summary>Per prefab this round: its definition's status effects (loaded by vanilla's loader, for prefabs with nothing aboard).</summary>
        private static readonly Dictionary<Identifier, List<StatusEffect>> definitionEffects = new Dictionary<Identifier, List<StatusEffect>>();
        /// <summary>Armour already reported worn out this round.</summary>
        private static readonly HashSet<Item> wornOutSaid = new HashSet<Item>();

        /// <summary>A new round (from <see cref="EnsureRound"/>): flags, definitions and reports start over.</summary>
        private static void ResetDurability()
        {
            conditionDependent.Clear();
            definitionEffects.Clear();
            wornOutSaid.Clear();
        }

        /// <summary>
        /// How much of its protection the item gives now: 1 (vanilla: condition doesn't change it), or its condition
        /// fraction for a prefab whose protection depends on condition while &lt;GearFixes rating&gt; is on.
        /// </summary>
        internal static float Condition(Item item)
        {
            if (item == null || !Fixes.Rating.On || ConditionDependent(item) == null) { return 1f; }
            return ConditionShare(item);
        }

        /// <summary>The item's condition as a fraction of its maximum (0-1; 1 with no maximum).</summary>
        internal static float ConditionShare(Item item) =>
            item == null || item.MaxCondition <= 0f ? 1f : MathHelper.Clamp(item.Condition / item.MaxCondition, 0f, 1f);

        /// <summary>The item is too worn to pick: its condition is at or below <paramref name="brokenAtPercent"/> % (or 0).</summary>
        internal static bool Broken(Item item, float brokenAtPercent = BrokenAtDefault) =>
            item != null && (item.Condition <= 0f || ConditionShare(item) * 100f <= brokenAtPercent);

        /// <summary>Why the item's protection depends on its condition (null: it doesn't), read from this item's effects once per prefab and round.</summary>
        internal static string ConditionDependent(Item item)
        {
            if (item == null) { return null; }
            EnsureRound();
            if (!conditionDependent.TryGetValue(item.Prefab.Identifier, out var why))
            {
                var effects = EffectsOf(item.GetComponent<Wearable>()?.statusEffectLists).Concat(EffectsOf(item.statusEffectLists));
                conditionDependent[item.Prefab.Identifier] = why = DependsOnCondition(effects) ?? "";
            }
            return why.Length == 0 ? null : why;
        }

        /// <summary>Why the prefab's protection depends on its condition, read from its definition (null: it doesn't).</summary>
        internal static string ConditionDependent(ItemPrefab prefab) => prefab == null ? null : DependsOnCondition(DefinitionEffects(prefab));

        /// <summary>The OnWearing and OnDamaged effects of a component's or an item's effect lists.</summary>
        private static IEnumerable<StatusEffect> EffectsOf(Dictionary<ActionType, List<StatusEffect>> lists)
        {
            if (lists == null) { yield break; }
            foreach (var type in new[] { ActionType.OnWearing, ActionType.OnDamaged })
            {
                if (!lists.TryGetValue(type, out var effects) || effects == null) { continue; }
                foreach (var effect in effects) { if (effect != null) { yield return effect; } }
            }
        }

        /// <summary>
        /// The first effect on the wearer that gives or lowers an affliction or sets a property under a Condition
        /// conditional ("OnWearing：condition gt 50 → 屬性"), or null.
        /// </summary>
        private static string DependsOnCondition(IEnumerable<StatusEffect> effects)
        {
            foreach (var effect in effects)
            {
                if ((effect.TargetTypes & OnWearer) == 0 || effect.propertyConditionals == null) { continue; }
                var on = effect.propertyConditionals.FirstOrDefault(pc => pc.AttributeName == ConditionProperty || pc.AttributeName == ConditionPercentProperty);
                if (on == null) { continue; }
                string what = (effect.Afflictions?.Count ?? 0) > 0 ? "病症" : (effect.ReduceAffliction?.Count ?? 0) > 0 ? "治療" : !effect.PropertyEffects.IsDefaultOrEmpty ? "屬性" : null;
                if (what != null) { return $"{effect.Type}：{on.AttributeName} {on.ComparisonOperator} {on.AttributeValue} → {what}"; }
            }
            return null;
        }

        /// <summary>
        /// The prefab's OnWearing and OnDamaged effects as vanilla's loader builds them from its definition (the Wearable's
        /// StatusEffect children and the item's own), once per prefab and round; one it can't load does nothing in play either.
        /// </summary>
        internal static List<StatusEffect> DefinitionEffects(ItemPrefab prefab)
        {
            EnsureRound();
            if (definitionEffects.TryGetValue(prefab.Identifier, out var known)) { return known; }
            var list = new List<StatusEffect>();
            var elements = (WearableElement(prefab)?.Elements() ?? Enumerable.Empty<ContentXElement>())
                .Concat(prefab.ConfigElement?.Elements() ?? Enumerable.Empty<ContentXElement>())
                .Where(e => e.Name.ToString().Equals(nameof(StatusEffect), StringComparison.OrdinalIgnoreCase));
            foreach (var element in elements)
            {
                string type = element.GetAttributeString("type", "");
                if (!type.Equals(nameof(ActionType.OnWearing), StringComparison.OrdinalIgnoreCase) && !type.Equals(nameof(ActionType.OnDamaged), StringComparison.OrdinalIgnoreCase)) { continue; }
                try { list.Add(StatusEffect.Load(element, $"CWP wear {prefab.Identifier}")); }
                catch (Exception) { /* nothing in play either */ }
            }
            return definitionEffects[prefab.Identifier] = list;
        }

        /// <summary>One wearable prefab as the S-WR sweep sees it (Dev/DevTest.WearRatingSmoke.cs).</summary>
        internal sealed class WearRow
        {
            /// <summary>The prefab.</summary>
            public ItemPrefab Prefab;
            /// <summary>Measured on an item of it (else from its definition: pockets not counted).</summary>
            public bool FromItem;
            /// <summary>戰備候選 / 平時衣物 / 包包 / 潛水裝 / 不歸換裝管 / 禁用.</summary>
            public string Class = "";
            /// <summary>Why it is in its class.</summary>
            public string Why = "";
            /// <summary>The slot by the wornslot rule, and by 2.21.2's rule (they differ for a vest also carried in hand).</summary>
            public InvSlotType Slot, OldSlot;
            /// <summary>Everyday protection and the everyday score for a crewmate without a main skill (quality 0 without an item).</summary>
            public float Everyday, Score;
            /// <summary>Indoor speed change (a fraction).</summary>
            public float Walk;
            /// <summary>Combat protection per mix of <see cref="ThreatMix.Kinds"/> (Everyday, Boarders, Husks, Monsters), whatever the switches.</summary>
            public float[] Combat = Array.Empty<float>();
            /// <summary>Why it is never a combat pick per mix (null: it may be).</summary>
            public string[] Refusal = Array.Empty<string>();
            /// <summary>Why its protection depends on its condition (null: it doesn't).</summary>
            public string ConditionDependent;
            /// <summary>Its radiation sickness multiplier on the covered share (1: none).</summary>
            public float Radiation = 1f;
            /// <summary>Status tags its OnWearing effects give the wearer ("cbrnsuit（有條件）").</summary>
            public List<(Identifier Tag, bool Conditional)> Tags = new List<(Identifier, bool)>();
            /// <summary>IC6: 2.21.2's protection loop on the item (NaN without an item or outside a clothing slot).</summary>
            public float Legacy = float.NaN;
            /// <summary>IC6: where the item's table and the definition's differ (null: identical).</summary>
            public string TableMismatch;
        }

        /// <summary>
        /// The S-WR row of a prefab with a Wearable (null: none): measured on <paramref name="item"/> (one of it, if any is
        /// loaded) exactly as Outfit does, else from its definition (slots, modifiers, stats, effects; no pockets).
        /// </summary>
        internal static WearRow Rate(ItemPrefab prefab, Item item)
        {
            var element = WearableElement(prefab);
            if (element == null) { return null; }
            EnsureRound();
            var row = new WearRow { Prefab = prefab, FromItem = item?.GetComponent<Wearable>() != null };
            WearInfo info;
            WearTable table;
            var wearable = item?.GetComponent<Wearable>();
            if (wearable != null)
            {
                info = Info(item);
                row.Slot = SlotRule(wearable.AllowedSlots);
                row.OldSlot = SlotRule(item.AllowedSlots);
                table = TableFromItem(wearable);
                row.TableMismatch = Differ(table, TableFromDefinition(prefab));
                if (Array.IndexOf(CombatSlots, info.Slot) >= 0) { row.Legacy = LegacyProtection(wearable); }
                row.ConditionDependent = ConditionDependent(item);
                row.Why = item.Components.Any(c => c is Powered || c.GetType().Name == "StatusHUD") ? "裝置（燈、HUD）"
                    : $"不能單獨穿在一個位置（{string.Join("／", (Fixes.WornSlot.On ? wearable.AllowedSlots : item.AllowedSlots).Where(x => x != InvSlotType.Any))}）";
            }
            else
            {
                info = DefinitionInfo(prefab, element, out row.Slot, out row.OldSlot, out row.Why);
                table = TableFromDefinition(prefab);
                row.ConditionDependent = ConditionDependent(prefab);
            }
            row.Everyday = info.Protection;
            row.Walk = info.Walk;
            row.Score = Score(new Role(Identifier.Empty, false), item?.Quality ?? 0, info);
            row.Radiation = table?.Of("radiationsickness".ToIdentifier()) ?? 1f;
            var kinds = ThreatMix.Kinds;
            row.Combat = kinds.Select(k => Array.IndexOf(CombatSlots, info.Slot) < 0 ? 0f : Protection(table, k)).ToArray();
            row.Refusal = kinds.Select((k, i) => info.Blocked != null ? $"禁用：{info.Blocked}" : Array.IndexOf(CombatSlots, info.Slot) < 0 ? "不是單件護甲"
                : table != null && table.Of(k.Main.ToIdentifier()) > 1.0001f ? $"對主要威脅 {k.Main} 反而加重" : row.Combat[i] < 0f ? "防護為負" : null).ToArray();
            var effects = wearable != null ? EffectsOf(wearable.statusEffectLists).Concat(EffectsOf(item.statusEffectLists)) : DefinitionEffects(prefab);
            foreach (var e in effects.Where(e => e.Type == ActionType.OnWearing && e.statusEffectTags != null))
            {
                row.Tags.AddRange(e.statusEffectTags.Select(t => (t, e.HasConditions)));
            }
            bool diving = item != null ? DivingGear.IsDivingGear(item) : prefab.Tags.Any(t => DivingTagNames.Contains(t.Value.ToLowerInvariant()));
            var (cls, why) = info.Blocked != null ? ("禁用", info.Blocked)
                : diving ? ("潛水裝", "潛水裝備歸潛水裝管")
                : info.Slot == InvSlotType.Bag ? ("包包", "背包位")
                : Array.IndexOf(CombatSlots, info.Slot) < 0 ? ("不歸換裝管", row.Why.Length > 0 ? row.Why : "多部位、裝置或不能單獨穿")
                : row.Combat.Skip(1).Any(p => p > 0f) ? ("戰備候選", $"{SlotName(info.Slot)}，登艦者防護 {row.Combat[1]:0.#}")
                : ("平時衣物", $"{SlotName(info.Slot)}，沒有戰鬥防護");
            row.Class = cls;
            row.Why = why;
            return row;
        }

        /// <summary>Diving gear by tag (DivingGear's tags), for a prefab with nothing of it loaded.</summary>
        private static readonly string[] DivingTagNames = { "diving", "deepdiving", "lightdiving" };

        /// <summary>
        /// A prefab's measurement from its definition (no item loaded): the Wearable's own slots (and every Pickable's, for
        /// 2.21.2's rule), what isn't Outfit's (diving gear, a powered or HUD component), protection, stats and OnWearing
        /// effects; pockets aren't counted. <paramref name="why"/>: why it isn't Outfit's ("" when it is).
        /// </summary>
        private static WearInfo DefinitionInfo(ItemPrefab prefab, ContentXElement element, out InvSlotType slot, out InvSlotType oldSlot, out string why)
        {
            var info = new WearInfo();
            var own = ParseSlots(element);
            var all = new List<InvSlotType>();
            bool device = false;
            foreach (var component in prefab.ConfigElement.Elements())
            {
                var type = typeof(ItemComponent).Assembly.GetType("Barotrauma.Items.Components." + component.Name, false, true);
                if (type != null && typeof(Pickable).IsAssignableFrom(type)) { all.AddRange(ParseSlots(component)); }
                device |= (type != null && typeof(Powered).IsAssignableFrom(type)) || component.Name.ToString().Equals("StatusHUD", StringComparison.OrdinalIgnoreCase);
            }
            slot = own.Contains(InvSlotType.Bag) ? InvSlotType.Bag : SlotRule(own);
            oldSlot = own.Contains(InvSlotType.Bag) ? InvSlotType.Bag : SlotRule(all);
            if (!Fixes.WornSlot.On) { slot = oldSlot; }
            why = device ? "裝置（燈、HUD）" : slot == InvSlotType.None ? $"不能單獨穿在一個位置（{string.Join("／", (Fixes.WornSlot.On ? own : all).Where(s => s != InvSlotType.Any))}）" : "";
            if (device || slot == InvSlotType.None) { return info; }
            info.Slot = slot;
            if (slot != InvSlotType.Bag && TableFromDefinition(prefab) is WearTable table) { info.Protection = EverydayProtection(table); }
            var skills = new Dictionary<Identifier, float>();
            var stats = new Dictionary<StatTypes, float>();
            foreach (var sub in element.Elements())
            {
                string name = sub.Name.ToString().ToLowerInvariant();
                if (name == "skillmodifier") { Sum(skills, sub.GetAttributeIdentifier("skillidentifier", Identifier.Empty), sub.GetAttributeFloat("skillvalue", 0f)); }
                else if (name == "statvalue" && Enum.TryParse(sub.GetAttributeString("stattype", ""), true, out StatTypes stat)) { Sum(stats, stat, sub.GetAttributeFloat("value", 0f)); }
            }
            AddStats(info, skills, stats);
            bool blind = false;
            foreach (var e in DefinitionEffects(prefab).Where(e => e.Type == ActionType.OnWearing && (e.TargetTypes & OnWearer) != 0)) { blind |= ReadEffect(info, e); }
            if (blind) { info.Extra -= 3f; }
            return info;
        }

        /// <summary>Adds to a key's value (as Wearable's constructor sums repeated skill and stat entries).</summary>
        private static void Sum<T>(Dictionary<T, float> values, T key, float value) => values[key] = values.TryGetValue(key, out float v) ? v + value : value;

        /// <summary>A Pickable element's "slots" as Pickable reads them: comma-separated choices, each a '+' combination ("bothhands" = both hands).</summary>
        private static List<InvSlotType> ParseSlots(ContentXElement element)
        {
            var list = new List<InvSlotType>();
            foreach (var choice in element.GetAttributeString("slots", "Any").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var flags = InvSlotType.None;
                foreach (var part in choice.Split('+'))
                {
                    string p = part.Trim();
                    if (p.Equals("bothhands", StringComparison.OrdinalIgnoreCase)) { flags |= InvSlotType.LeftHand | InvSlotType.RightHand; }
                    else if (Enum.TryParse(p, true, out InvSlotType s)) { flags |= s; }
                }
                list.Add(flags);
            }
            return list;
        }

        /// <summary>Where two tables differ (coverage or an id's multiplier), or null when they are identical or one is missing.</summary>
        private static string Differ(WearTable a, WearTable b)
        {
            if (a == null || b == null) { return null; }
            if (a.Coverage != b.Coverage) { return $"覆蓋 {a.Coverage:0.###}≠{b.Coverage:0.###}"; }
            var id = a.Multiplier.Keys.FirstOrDefault(k => a.Of(k) != b.Of(k));
            return id.IsEmpty ? null : $"{id} {a.Of(id):0.###}≠{b.Of(id):0.###}";
        }

        /// <summary>2.21.2's threat weights, as its Measure had them (IC6's reference only).</summary>
        private static readonly (string id, float weight)[] LegacyThreatWeights =
        {
            ("gunshotwound", 1f), ("bitewounds", 1f), ("lacerations", 1f), ("blunttrauma", 0.8f), ("explosiondamage", 0.6f),
            ("burn", 0.5f), ("bleeding", 0.5f), ("concussion", 0.3f), ("stun", 0.3f), ("huskinfection", 0.3f),
            ("radiationsickness", 0.2f), ("acidburn", 0.2f)
        };

        /// <summary>IC6's reference: 2.21.2's protection loop, verbatim, on a live Wearable.</summary>
        private static float LegacyProtection(Wearable wearable)
        {
            var legacy = LegacyThreatWeights.Select(t =>
            {
                var id = t.id.ToIdentifier();
                var type = AfflictionPrefab.Prefabs.ContainsKey(id) ? AfflictionPrefab.Prefabs[id].AfflictionType : id;
                return (id, type, t.weight);
            }).ToArray();
            float coverage = (wearable.limbType ?? Array.Empty<LimbType>()).Distinct().Sum(LimbWeight);
            var modifiers = wearable.DamageModifiers?.ToList() ?? new List<DamageModifier>();
            float shield = 0f;
            foreach (var (id, type, weight) in legacy)
            {
                float multiplier = 1f;
                foreach (var modifier in modifiers)
                {
                    if (!modifier.MatchesAffliction(id, type)) { continue; }
                    float sector = MathHelper.Clamp((modifier.ArmorSector.Y - modifier.ArmorSector.X) / 360f, 0f, 1f);
                    float m = MathHelper.Clamp(modifier.DamageMultiplier * modifier.ProbabilityMultiplier, 0f, 3f);
                    multiplier *= 1f - (1f - m) * sector;
                }
                shield += weight * (1f - multiplier);
            }
            return 100f * coverage * shield / LegacyThreatWeights.Sum(t => t.weight);
        }

        /// <summary>"Ballistic Vest 耐久 18%，下次挑別件" for an armour below <see cref="WornOutPercent"/>, else null.</summary>
        internal static string WornOut(Item armour) =>
            armour == null || armour.Removed || ConditionShare(armour) * 100f >= WornOutPercent ? null : $"{armour.Name} 耐久 {ConditionShare(armour) * 100f:0}%，下次挑別件";

        /// <summary>
        /// At a restore (R2's RESTORING): an armour below 25 % is reported once a round, [CWP 裝備], and counted
        /// ("耐久低落"); nothing is fetched or repaired (D4).
        /// </summary>
        internal static void ReportWornOut(Character bot, Item armour)
        {
            if (WornOut(armour) is not string line || !wornOutSaid.Add(armour)) { return; }
            Audit.Count(RatingMechanism, "耐久低落");
            if (Config.IsAuthority) { DebugConsole.NewMessage($"[CWP 裝備] {bot?.Name}：{line}（機制：{RatingMechanism}）", Color.Orange); }
        }
    }
}
