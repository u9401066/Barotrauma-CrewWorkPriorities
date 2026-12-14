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

        /// <summary>Common threats aboard and how much each matters.</summary>
        private static readonly (string id, float weight)[] ThreatWeights =
        {
            ("gunshotwound", 1f), ("bitewounds", 1f), ("lacerations", 1f), ("blunttrauma", 0.8f), ("explosiondamage", 0.6f),
            ("burn", 0.5f), ("bleeding", 0.5f), ("concussion", 0.3f), ("stun", 0.3f), ("huskinfection", 0.3f),
            ("radiationsickness", 0.2f), ("acidburn", 0.2f)
        };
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
        private static WearInfo Measure(Item item)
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
            var slots = item.AllowedSlots.Where(s => s != InvSlotType.Any).Distinct().ToList();
            if (slots.Count != 1 || Array.IndexOf(Slots, slots[0]) < 0 || slots[0] == InvSlotType.Bag) { return info; }
            info.Slot = slots[0];

            threats ??= ThreatWeights.Select(t =>
            {
                var id = t.id.ToIdentifier();
                var type = AfflictionPrefab.Prefabs.ContainsKey(id) ? AfflictionPrefab.Prefabs[id].AfflictionType : id;
                return (id, type, t.weight);
            }).ToArray();
            float coverage = (wearable.limbType ?? Array.Empty<LimbType>()).Distinct().Sum(LimbWeight);
            var modifiers = wearable.DamageModifiers?.ToList() ?? new List<DamageModifier>();
            float shield = 0f;
            foreach (var (id, type, weight) in threats)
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
            info.Protection = 100f * coverage * shield / ThreatTotal;
            // 2.21.1: pockets of clothes count like a bag's slots.
            MeasureSlots(info, item);
            AddStats(info, wearable);
            ReadEffects(info, item, wearable);
            return info;
        }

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
