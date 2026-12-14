using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What a piece of clothing or a bag is worth to a bot.</summary>
    internal static partial class Outfit
    {
        /// <summary>How much of the body each limb stands for (sums to 1).</summary>
        private static float LimbWeight(LimbType limb) => limb switch
        {
            LimbType.Head => 0.25f,
            LimbType.Torso => 0.37f,
            LimbType.Waist => 0.05f,
            LimbType.LeftHand or LimbType.RightHand => 0.02f,
            LimbType.LeftForearm or LimbType.RightForearm => 0.025f,
            LimbType.LeftArm or LimbType.RightArm => 0.03f,
            LimbType.LeftThigh or LimbType.RightThigh => 0.04f,
            LimbType.LeftLeg or LimbType.RightLeg => 0.03f,
            LimbType.LeftFoot or LimbType.RightFoot => 0.02f,
            _ => 0f
        };

        /// <summary>Common threats aboard and how much each matters (2.21.3: read from <see cref="ThreatMix.Everyday"/>, the same values in the same order).</summary>
        private static readonly (string id, float weight)[] ThreatWeights =
            Enumerable.Range(0, ThreatMix.Everyday.Count).Select(i => (ThreatMix.Everyday.Id(i), ThreatMix.Everyday.Weight(i))).ToArray();
        private static readonly float ThreatTotal = ThreatWeights.Sum(t => t.weight);

        /// <summary>What the prefab is worth when worn (measured once per round).</summary>
        private static WearInfo Info(Item item)
        {
            if (!infos.TryGetValue(item.Prefab.Identifier, out var info))
            {
                info = Measure(item);
                infos[item.Prefab.Identifier] = info;
            }
            return info;
        }

        /// <summary>Measures one item: its slot, protection, pockets, stats and what it does while worn.</summary>
        private static WearInfo Measure(Item item) => Measure(item, item.AllowedSlots);

        /// <summary>
        /// Measures one item with the slots it may go in (<see cref="Measure(Item)"/>: every pickable's, as vanilla's
        /// AllowedSlots; 2.21.3's combat measure: the wearable's own, see <c>CombatInfo</c>).
        /// </summary>
        private static WearInfo Measure(Item item, IEnumerable<InvSlotType> allowed)
        {
            var info = new WearInfo();
            var wearable = item.GetComponent<Wearable>();
            if (wearable == null || DivingGear.IsDivingGear(item)) { return info; }
            // Lamps, HUDs and the like are worn for what they do, not for protection.
            if (item.Components.Any(c => c is Powered || c.GetType().Name == "StatusHUD")) { return info; }
            // A bag (worn on the bag slot, carried in both hands otherwise): scored by its slots. Not a gun slung on the back.
            if (wearable.AllowedSlots.Contains(InvSlotType.Bag))
            {
                if (Weapons.Get(item.Prefab)?.WeaponLike == true || item.HasTag(DespawnContainer)) { return info; }
                MeasureSlots(info, item);
                if (info.General + info.MedicalSlots + info.AmmoSlots + info.OtherSlots <= 0f) { return info; }
                info.Slot = InvSlotType.Bag;
                AddStats(info, wearable);
                ReadEffects(info, item, wearable);
                return info;
            }
            // One plain slot only: suits covering several slots stay with whoever handles them.
            var slots = allowed.Where(s => s != InvSlotType.Any).Distinct().ToList();
            if (slots.Count != 1 || Array.IndexOf(Slots, slots[0]) < 0 || slots[0] == InvSlotType.Bag) { return info; }
            info.Slot = slots[0];

            threats ??= ThreatWeights.Select(t =>
            {
                var id = t.id.ToIdentifier();
                var type = AfflictionPrefab.Prefabs.ContainsKey(id) ? AfflictionPrefab.Prefabs[id].AfflictionType : id;
                return (id, type, t.weight);
            }).ToArray();
            // 2.21.3 (C, critique 16): one table per prefab (ModifiersOf) for the everyday and the combat scores; same arithmetic.
            var table = ModifiersOf(item.Prefab, wearable);
            float shield = 0f;
            foreach (var (id, _, weight) in threats)
            {
                shield += weight * (1f - table.Multiplier(id));
            }
            info.Protection = 100f * table.Coverage * shield / ThreatTotal;
            // 2.21.1: pockets of clothes count like a bag's slots.
            MeasureSlots(info, item);
            AddStats(info, wearable);
            ReadEffects(info, item, wearable);
            return info;
        }

        /// <summary>
        /// 2.21.3 (C 4.2): a prefab's armour, measured once: how much of the body its sprites cover (<see cref="LimbWeight"/>,
        /// each limb once) and, per affliction, the product of its matching damage modifiers, each weighted by its sector
        /// (<c>1 − (1 − m) × sector</c>, <c>m = DamageMultiplier × ProbabilityMultiplier</c> within 0..3). Outfit's everyday
        /// protection and every combat protection read this one table.
        /// </summary>
        internal sealed class ArmourTable
        {
            /// <summary>Share of the body covered (sums of <see cref="LimbWeight"/>, 0..1).</summary>
            public float Coverage;
            /// <summary>Where it was read: "定義" (the prefab's &lt;Wearable&gt;), "實例" (a live item's component), "" (nothing: no protection).</summary>
            public string Source = "";
            /// <summary>The damage modifiers, in the content's order.</summary>
            public readonly List<DamageModifier> Modifiers = new List<DamageModifier>();
            /// <summary>Multipliers worked out so far, per affliction identifier.</summary>
            private readonly Dictionary<Identifier, float> multipliers = new Dictionary<Identifier, float>();

            /// <summary>The coverage-free multiplier on this affliction (1: no protection, below 1: less damage, above 1: more).</summary>
            public float Multiplier(Identifier id)
            {
                if (!multipliers.TryGetValue(id, out float m)) { multipliers[id] = m = MultiplierOf(Modifiers, id); }
                return m;
            }
        }

        /// <summary>The tables measured this round, per prefab.</summary>
        private static readonly Dictionary<Identifier, ArmourTable> tables = new Dictionary<Identifier, ArmourTable>();
        /// <summary>The round the rating caches belong to (<see cref="WorldState.RoundStart"/>).</summary>
        private static double ratingRound = double.NaN;

        /// <summary>
        /// 2.21.3: the rating caches (tables, combat measures, prefab effects, the fighters' picks, logged notes) start over
        /// each round without a Reset hook of their own: the content may have changed (a mod update without a restart).
        /// </summary>
        private static void RatingRound()
        {
            if (ratingRound == WorldState.RoundStart) { return; }
            ratingRound = WorldState.RoundStart;
            tables.Clear();
            types.Clear();
            ResetThreats();
            ResetDurability();
        }

        /// <summary>The armour table of a prefab (cached per round): every affliction of <see cref="ThreatMix.AllIds"/> and any asked later.</summary>
        internal static ArmourTable ModifiersOf(ItemPrefab prefab) => ModifiersOf(prefab, null);

        /// <summary>
        /// The table from the prefab's &lt;Wearable&gt; definition (its sprites' limbs and its damage modifiers, read as vanilla's
        /// Wearable does); a definition the reader can't find (a mod's own component class) falls back to the live
        /// <paramref name="instance"/>'s component. IC6 (S-WR) checks every live wearable: the table gives the 2.21.2 number.
        /// </summary>
        private static ArmourTable ModifiersOf(ItemPrefab prefab, Wearable instance)
        {
            RatingRound();
            if (prefab == null) { return new ArmourTable(); }
            if (tables.TryGetValue(prefab.Identifier, out var table)) { return table; }
            table = new ArmourTable();
            var element = WearableElement(prefab);
            var limbs = new List<LimbType>();
            string unreadable = null;
            if (element != null)
            {
                // Review (R3): a definition the reader can't take must not throw on every outfit scan (Measure runs it for
                // live items): the live component, 2.21.2's own source, stands in; with none, an uncached empty table.
                try { ReadDefinition(table, element, prefab, limbs); }
                catch (Exception e) { unreadable = e.GetType().Name; table = new ArmourTable(); limbs.Clear(); }
            }
            if (element == null || unreadable != null)
            {
                if (instance == null) { return table; }
                table.Source = unreadable == null ? "實例" : $"實例（定義讀不出：{unreadable}）";
                limbs.AddRange(instance.limbType ?? Array.Empty<LimbType>());
                table.Modifiers.AddRange(instance.DamageModifiers ?? Enumerable.Empty<DamageModifier>());
            }
            table.Coverage = limbs.Distinct().Sum(LimbWeight);
            foreach (var id in ThreatMix.AllIds) { table.Multiplier(id.ToIdentifier()); }
            return tables[prefab.Identifier] = table;
        }

        /// <summary>The table of a live item (its definition, else its own component: warms the cache for the S-WR sweep).</summary>
        internal static ArmourTable ModifiersOf(Item item) => ModifiersOf(item?.Prefab, item?.GetComponent<Wearable>());

        /// <summary>Reads a &lt;Wearable&gt; definition as vanilla's Wearable does: each sprite's limb (default Head) and each damage modifier.</summary>
        private static void ReadDefinition(ArmourTable table, ContentXElement element, ItemPrefab prefab, List<LimbType> limbs)
        {
            table.Source = "定義";
            foreach (var sub in element.Elements())
            {
                string name = sub.Name.LocalName.ToLowerInvariant();
                // Vanilla's ctor stops at a sprite with no texture (it reads nothing after it): so does the table (IC6).
                if (name == "sprite" && sub.GetAttribute("texture") == null) { return; }
                if (name == "sprite" && Enum.TryParse(sub.GetAttributeString("limb", "Head"), true, out LimbType limb)) { limbs.Add(limb); }
                else if (name == "damagemodifier") { table.Modifiers.Add(new DamageModifier(sub, $"{prefab.Name.Value}, Wearable", false)); }
            }
        }

        /// <summary>The prefab's &lt;Wearable&gt; element (vanilla matches a component's element by its type name, case ignored), or null.</summary>
        internal static ContentXElement WearableElement(ItemPrefab prefab) =>
            prefab?.ConfigElement?.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("Wearable", StringComparison.OrdinalIgnoreCase));

        /// <summary>Affliction types by identifier, as the everyday threats look them up (the affliction's type, else the identifier).</summary>
        private static readonly Dictionary<Identifier, Identifier> types = new Dictionary<Identifier, Identifier>();

        /// <summary>
        /// The product of the matching modifiers on one affliction, each weighted by its sector (2.21.1's arithmetic). Known
        /// limit (docs/MOD-ITEMS.md): vanilla lerps a deflectprojectiles modifier towards 1 by the round's penetration; this
        /// reads every modifier as against penetration 0.
        /// </summary>
        private static float MultiplierOf(List<DamageModifier> modifiers, Identifier id)
        {
            if (!types.TryGetValue(id, out var type))
            {
                types[id] = type = AfflictionPrefab.Prefabs.ContainsKey(id) ? AfflictionPrefab.Prefabs[id].AfflictionType : id;
            }
            float multiplier = 1f;
            foreach (var modifier in modifiers)
            {
                if (!modifier.MatchesAffliction(id, type)) { continue; }
                float sector = MathHelper.Clamp((modifier.ArmorSector.Y - modifier.ArmorSector.X) / 360f, 0f, 1f);
                float m = MathHelper.Clamp(modifier.DamageMultiplier * modifier.ProbabilityMultiplier, 0f, 3f);
                multiplier *= 1f - (1f - m) * sector;
            }
            return multiplier;
        }

        /// <summary>
        /// Protection 0-100 against a mix from a table: <c>100 × coverage × Σ w (1 − m) / Σ w</c>, in the mix's order (the
        /// everyday mix gives Outfit's number). Negative when the item makes the mix's threats worse; 0 for an empty mix.
        /// </summary>
        internal static float ProtectionOf(ArmourTable table, ThreatMix mix)
        {
            float total = mix.Total;
            if (table == null || !(total > 0f)) { return 0f; }
            float shield = 0f;
            for (int i = 0; i < mix.Count; i++) { shield += mix.Weight(i) * (1f - table.Multiplier(mix.Id(i).ToIdentifier())); }
            return 100f * table.Coverage * shield / total;
        }

        /// <summary>How much of the body a limb stands for (for the S-WR identity check's 2.21.2 formula).</summary>
        internal static float LimbShare(LimbType limb) => LimbWeight(limb);

        /// <summary>Outfit's everyday protection of an item (0-100; 0 for what Outfit doesn't handle).</summary>
        internal static float Protection(Item item) => item == null ? 0f : Info(item).Protection;

        /// <summary>The slot Outfit swaps the item in during peace (None: not Outfit's).</summary>
        internal static InvSlotType EverydaySlot(Item item) => item == null ? InvSlotType.None : Info(item).Slot;

        /// <summary>What the item is worth to this bot in peace (Outfit's score; the S-WR sweep's reference role).</summary>
        internal static float EverydayScore(Character character, Item item) => character == null || item == null ? 0f : Score(character, item, Info(item));

        /// <summary>The wearable's stat values, sorted by what they are good for; skill bonuses as skills.</summary>
        private static void AddStats(WearInfo info, Wearable wearable)
        {
            var skills = new List<(Identifier, float)>();
            if (wearable.SkillModifiers != null) { skills.AddRange(wearable.SkillModifiers.Select(p => (p.Key, p.Value))); }
            if (wearable.WearableStatValues != null)
            {
                foreach (var stat in wearable.WearableStatValues)
                {
                    float v = stat.Value;
                    switch (stat.Key)
                    {
                        case StatTypes.WalkingSpeed or StatTypes.MovementSpeed: info.Walk += v; break;
                        case StatTypes.SwimmingSpeed or StatTypes.PropulsionSpeed: info.Swim += v; break;
                        case StatTypes.FlowResistance: info.Extra += v * 5f; break;
                        case StatTypes.MaximumHealthMultiplier: info.Extra += v * 40f; break;
                        case StatTypes.RangedAttackSpeed or StatTypes.TurretAttackSpeed or StatTypes.TurretChargeSpeed or StatTypes.RangedSpreadReduction or StatTypes.RangedAttackMultiplier:
                            info.Ranged += v; break;
                        case StatTypes.MeleeAttackSpeed or StatTypes.MeleeAttackMultiplier or StatTypes.AttackMultiplier: info.Melee += v; break;
                        case StatTypes.RepairSpeed or StatTypes.MechanicalRepairSpeed or StatTypes.ElectricalRepairSpeed or StatTypes.RepairToolStructureRepairMultiplier:
                            info.Repair += v; break;
                        case StatTypes.MedicalItemEffectivenessMultiplier or StatTypes.MedicalItemApplyingMultiplier or StatTypes.CPRBoost: info.Care += v; break;
                        case StatTypes.MedicalSkillBonus: skills.Add(("medical".ToIdentifier(), v)); break;
                        case StatTypes.WeaponsSkillBonus: skills.Add(("weapons".ToIdentifier(), v)); break;
                        case StatTypes.MechanicalSkillBonus: skills.Add(("mechanical".ToIdentifier(), v)); break;
                        case StatTypes.ElectricalSkillBonus: skills.Add(("electrical".ToIdentifier(), v)); break;
                        case StatTypes.HelmSkillBonus: skills.Add(("helm".ToIdentifier(), v)); break;
                    }
                }
            }
            info.Skills = skills.ToArray();
        }

        /// <summary>How well a head item protects (Outfit's score; 0 when not worn on the head or worn for what it does: a lamp, a HUD).</summary>
        internal static float HeadProtection(Item item) => item != null && Info(item) is WearInfo info && info.Slot == InvSlotType.Head ? info.Protection : 0f;

        /// <summary>
        /// What the item is worth to this bot: protection (the guard's counts half again), slots (medicine-only ones in full
        /// for the medic, ammo-only ones two thirds for the guard, a third otherwise), speed (the medic minds it more, the
        /// guard less; swimming counts little, a suit is worn outside anyway), skills (the main one in full, other gains at a
        /// quarter, losses at half), what it does for the job, and quality.
        /// </summary>
        private static float Score(Character character, Item item, WearInfo info)
        {
            var role = RoleOf(character);
            float protection = info.Protection * (role.Guard ? 1.5f : 1f);
            float slots = info.General + info.MedicalSlots * (role.Medic ? 1f : SpecialShare) + info.AmmoSlots * (role.Guard ? 2f / 3f : SpecialShare);
            float speed = (info.Walk * 40f + info.Swim * 10f) * (role.Medic ? 1.5f : role.Guard ? 0.75f : 1f);
            float skills = 0f;
            foreach (var (skill, value) in info.Skills)
            {
                skills += value * (skill == role.Primary ? 1f : value > 0f ? 0.25f : 0.5f);
            }
            float work = info.Ranged * (role.Guard ? 20f : 5f) + info.Melee * (role.Guard ? 10f : 5f) + info.Repair * (role.Fixer ? 20f : 5f) +
                info.Care * (role.Medic ? 20f : 5f) + info.Extra;
            return protection + slots * Settings.SlotValue + speed + skills + work + item.Quality * 0.5f;
        }

        /// <summary>A slot only for some things (ammo, medicine) counts this share for whoever doesn't live on them.</summary>
        private const float SpecialShare = 1f / 3f;

        /// <summary>Any ore, to see how much of it a bag takes.</summary>
        internal static ItemPrefab Ore => ItemPrefab.Prefabs.TryGet("titanite".ToIdentifier(), out ItemPrefab p) ? p : ItemPrefab.Prefabs.FirstOrDefault(o => o.Tags.Contains(OreTag));

        /// <summary>How many of a bag's places take this kind of item (a mining bag's take ore, a bandolier's don't).</summary>
        internal static int Room(Item bag, ItemPrefab load)
        {
            int room = 0;
            foreach (var container in bag.GetComponents<ItemContainer>())
            {
                for (int i = 0; i < container.Inventory.Capacity; i++)
                {
                    if (container.CanBeContained(load, i)) { room++; }
                }
            }
            return room;
        }
    }
}
