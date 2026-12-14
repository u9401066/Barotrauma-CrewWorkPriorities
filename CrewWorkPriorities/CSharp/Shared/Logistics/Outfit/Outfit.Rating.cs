using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a piece of clothing or a bag is worth to a bot. 2.21.3 (C): one measurement of the damage modifiers
    /// (<see cref="ModifiersOf"/>: per affliction of every threat mix, the multiplier on the covered body share) read by the
    /// everyday score and the combat scores (Outfit.Threats.cs) alike, value-identical to 2.21.2 (IC6); an item worn in one
    /// slot and also carried in both hands (EA's vests and rigs) is clothing of that slot (&lt;GearFixes wornslot&gt;).
    /// </summary>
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

        /// <summary>The everyday weights' sum, summed as 2.21.2 summed its array (LINQ's float Sum, in order).</summary>
        private static readonly float ThreatTotal = Enumerable.Range(0, ThreatMix.Everyday.Count).Sum(i => ThreatMix.Everyday.WeightAt(i));

        /// <summary>One prefab's damage modifiers, measured once: the body share its sprites cover and, per affliction id, the multiplier on that share.</summary>
        internal sealed class WearTable
        {
            /// <summary>The share of the body the worn sprites cover (0-1, <see cref="LimbWeight"/>).</summary>
            public float Coverage;
            /// <summary>Per affliction id of every threat mix: the damage multiplier on the covered share (1: no protection; above 1: worse).</summary>
            public readonly Dictionary<Identifier, float> Multiplier = new Dictionary<Identifier, float>();
            /// <summary>Where it was read: <see cref="FromItem"/> (an item's Wearable) or <see cref="FromDefinition"/> (the prefab's XML through vanilla's DamageModifier).</summary>
            public string Source = "";

            /// <summary>The multiplier for one id (1 if not measured).</summary>
            public float Of(Identifier id) => Multiplier.TryGetValue(id, out float m) ? m : 1f;
        }

        /// <summary>A table read from an item's Wearable.</summary>
        internal const string FromItem = "實例";
        /// <summary>A table read from the prefab's definition.</summary>
        internal const string FromDefinition = "定義";

        /// <summary>Every affliction id a mix weighs, with its type (resolved once a round, like <see cref="threats"/>).</summary>
        private static (Identifier id, Identifier type)[] ratedIds;
        /// <summary>Tables per prefab this round (from an item, else from the prefab's definition).</summary>
        private static readonly Dictionary<Identifier, WearTable> tables = new Dictionary<Identifier, WearTable>();
        /// <summary>2.21.2's measurement of prefabs whose slot only the wornslot rule decides (used while &lt;GearFixes wornslot&gt; is off).</summary>
        private static readonly Dictionary<Identifier, WearInfo> oldInfos = new Dictionary<Identifier, WearInfo>();

        /// <summary>
        /// The round's lists. Outfit's Reset clears <see cref="threats"/>, so a null there is a new round for the rating's
        /// caches too (tables, 2.21.2 infos, the threat and durability caches): no line in Outfit.cs is needed for them.
        /// </summary>
        private static void EnsureRound()
        {
            if (threats != null && ratedIds != null) { return; }
            var everyday = ThreatMix.Everyday;
            threats = Enumerable.Range(0, everyday.Count).Select(i =>
            {
                var id = everyday.IdAt(i).ToIdentifier();
                return (id, TypeOf(id), everyday.WeightAt(i));
            }).ToArray();
            ratedIds = ThreatMix.Kinds.SelectMany(m => Enumerable.Range(0, m.Count).Select(m.IdAt)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(s => s.ToIdentifier()).Select(id => (id, TypeOf(id))).ToArray();
            tables.Clear();
            oldInfos.Clear();
            ResetThreats();
            ResetDurability();
        }

        /// <summary>The affliction's type (its id when no such affliction is loaded).</summary>
        private static Identifier TypeOf(Identifier id) => AfflictionPrefab.Prefabs.ContainsKey(id) ? AfflictionPrefab.Prefabs[id].AfflictionType : id;

        /// <summary>
        /// The prefab's damage modifiers per affliction of every threat mix, measured exactly as the everyday score measures
        /// them (limb weights, sector share, DamageMultiplier × ProbabilityMultiplier within 0..3): from an item of it if one
        /// was measured this round, else from its definition. Null: no Wearable.
        /// </summary>
        internal static WearTable ModifiersOf(ItemPrefab prefab)
        {
            if (prefab == null) { return null; }
            EnsureRound();
            if (tables.TryGetValue(prefab.Identifier, out var known)) { return known; }
            var table = TableFromDefinition(prefab);
            if (table != null) { tables[prefab.Identifier] = table; }
            return table;
        }

        /// <summary>The item's table: read from this item's Wearable the first time its prefab is measured from an item this round.</summary>
        private static WearTable TableOf(Item item, Wearable wearable)
        {
            EnsureRound();
            if (tables.TryGetValue(item.Prefab.Identifier, out var known) && known.Source == FromItem) { return known; }
            return tables[item.Prefab.Identifier] = TableFromItem(wearable);
        }

        /// <summary>A table from a live Wearable (its damage modifiers and its sprites' limbs), uncached.</summary>
        internal static WearTable TableFromItem(Wearable wearable)
        {
            EnsureRound();
            return Table(wearable.DamageModifiers ?? Enumerable.Empty<DamageModifier>(), wearable.limbType ?? Array.Empty<LimbType>(), FromItem);
        }

        /// <summary>
        /// A table from the prefab's definition, uncached, read the way Wearable's constructor reads it: its children in
        /// order, "sprite" (the limb, default Head; one without a texture ends the reading, as vanilla's constructor
        /// returns there) and "damagemodifier" (vanilla's DamageModifier constructor). Null: no Wearable, or a definition
        /// vanilla couldn't build either.
        /// </summary>
        internal static WearTable TableFromDefinition(ItemPrefab prefab)
        {
            var element = WearableElement(prefab);
            if (element == null) { return null; }
            EnsureRound();
            var modifiers = new List<DamageModifier>();
            var limbs = new List<LimbType>();
            try
            {
                foreach (var sub in element.Elements())
                {
                    string name = sub.Name.ToString().ToLowerInvariant();
                    if (name == "sprite")
                    {
                        if (sub.GetAttribute("texture") == null) { break; }
                        limbs.Add((LimbType)Enum.Parse(typeof(LimbType), sub.GetAttributeString("limb", "Head"), true));
                    }
                    else if (name == "damagemodifier") { modifiers.Add(new DamageModifier(sub, $"{prefab.Name}, Wearable", false)); }
                }
            }
            catch (Exception) { return null; }
            return Table(modifiers, limbs, FromDefinition);
        }

        /// <summary>The prefab's first Wearable element (components are matched by name, case aside), or null.</summary>
        internal static ContentXElement WearableElement(ItemPrefab prefab) =>
            prefab?.ConfigElement?.Elements().FirstOrDefault(e => e.Name.ToString().Equals(nameof(Wearable), StringComparison.OrdinalIgnoreCase));

        /// <summary>The coverage and multipliers: the loop 2.21.2's Measure ran per threat, for every rated id.</summary>
        private static WearTable Table(IEnumerable<DamageModifier> modifierSource, IEnumerable<LimbType> limbs, string source)
        {
            var table = new WearTable { Coverage = limbs.Distinct().Sum(LimbWeight), Source = source };
            var modifiers = modifierSource.ToList();
            foreach (var (id, type) in ratedIds)
            {
                float multiplier = 1f;
                foreach (var modifier in modifiers)
                {
                    if (!modifier.MatchesAffliction(id, type)) { continue; }
                    float sector = MathHelper.Clamp((modifier.ArmorSector.Y - modifier.ArmorSector.X) / 360f, 0f, 1f);
                    float m = MathHelper.Clamp(modifier.DamageMultiplier * modifier.ProbabilityMultiplier, 0f, 3f);
                    multiplier *= 1f - (1f - m) * sector;
                }
                table.Multiplier[id] = multiplier;
            }
            return table;
        }

        /// <summary>The everyday protection of a table: 100 × coverage × Σ w (1 − m) / Σ w over the everyday weights in their order (2.21.2's formula).</summary>
        private static float EverydayProtection(WearTable table)
        {
            float shield = 0f;
            foreach (var (id, _, weight) in threats) { shield += weight * (1f - table.Of(id)); }
            return 100f * table.Coverage * shield / ThreatTotal;
        }

        /// <summary>What the prefab is worth when worn (measured once per round; 2.21.2's slot rule while &lt;GearFixes wornslot&gt; is off).</summary>
        private static WearInfo Info(Item item)
        {
            EnsureRound();
            if (!infos.TryGetValue(item.Prefab.Identifier, out var info))
            {
                info = Measure(item, out var old);
                infos[item.Prefab.Identifier] = info;
                if (old != null) { oldInfos[item.Prefab.Identifier] = old; }
            }
            return !Fixes.WornSlot.On && oldInfos.TryGetValue(item.Prefab.Identifier, out var before) ? before : info;
        }

        /// <summary>
        /// Measures one item: its slot, protection, pockets, stats and what it does while worn. <paramref name="old"/>: the
        /// 2.21.2 measurement when its slot rule (every Pickable's slots: a vest also carried in both hands was "several
        /// slots") gives another slot than the wornslot rule (the Wearable's own slots); null when they agree.
        /// </summary>
        private static WearInfo Measure(Item item, out WearInfo old)
        {
            old = null;
            var wearable = item.GetComponent<Wearable>();
            var info = Measure(item, wearable, wearable?.AllowedSlots);
            if (wearable != null && !wearable.AllowedSlots.Contains(InvSlotType.Bag) && SlotRule(item.AllowedSlots) != SlotRule(wearable.AllowedSlots))
            {
                old = Measure(item, wearable, item.AllowedSlots);
            }
            return info;
        }

        /// <summary>The one plain slot these allowed slots give (None: several, or none Outfit swaps; the bag is decided apart).</summary>
        internal static InvSlotType SlotRule(IEnumerable<InvSlotType> allowed)
        {
            var slots = (allowed ?? Enumerable.Empty<InvSlotType>()).Where(s => s != InvSlotType.Any).Distinct().ToList();
            return slots.Count != 1 || Array.IndexOf(Slots, slots[0]) < 0 || slots[0] == InvSlotType.Bag ? InvSlotType.None : slots[0];
        }

        /// <summary>Measures one item with the slots of one rule (the bag test reads the Wearable's own slots, as 2.21.2 did).</summary>
        private static WearInfo Measure(Item item, Wearable wearable, IEnumerable<InvSlotType> allowed)
        {
            var info = new WearInfo();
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
                AddStats(info, wearable.SkillModifiers, wearable.WearableStatValues);
                ReadEffects(info, item, wearable);
                return info;
            }
            // One plain slot only: suits covering several slots stay with whoever handles them.
            info.Slot = SlotRule(allowed);
            if (info.Slot == InvSlotType.None) { return info; }
            info.Protection = EverydayProtection(TableOf(item, wearable));
            // 2.21.1: pockets of clothes count like a bag's slots.
            MeasureSlots(info, item);
            AddStats(info, wearable.SkillModifiers, wearable.WearableStatValues);
            ReadEffects(info, item, wearable);
            return info;
        }

        /// <summary>The wearable's stat values, sorted by what they are good for; skill bonuses as skills.</summary>
        private static void AddStats(WearInfo info, IEnumerable<KeyValuePair<Identifier, float>> skillModifiers, IEnumerable<KeyValuePair<StatTypes, float>> statValues)
        {
            var skills = new List<(Identifier, float)>();
            if (skillModifiers != null) { skills.AddRange(skillModifiers.Select(p => (p.Key, p.Value))); }
            if (statValues != null)
            {
                foreach (var stat in statValues)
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

        /// <summary>What the item is worth to this bot (<see cref="Score(Role, float, WearInfo)"/> for its role and the item's quality).</summary>
        private static float Score(Character character, Item item, WearInfo info) => Score(RoleOf(character), item.Quality, info);

        /// <summary>
        /// What the item is worth to this role: protection (the guard's counts half again), slots (medicine-only ones in full
        /// for the medic, ammo-only ones two thirds for the guard, a third otherwise), speed (the medic minds it more, the
        /// guard less; swimming counts little, a suit is worn outside anyway), skills (the main one in full, other gains at a
        /// quarter, losses at half), what it does for the job, and quality.
        /// </summary>
        private static float Score(Role role, float quality, WearInfo info)
        {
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
            return protection + slots * Settings.SlotValue + speed + skills + work + quality * 0.5f;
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
