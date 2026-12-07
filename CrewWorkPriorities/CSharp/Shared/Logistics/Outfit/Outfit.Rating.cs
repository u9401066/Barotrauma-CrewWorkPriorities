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
        private static WearInfo Info(Item item)
        {
            if (!infos.TryGetValue(item.Prefab.Identifier, out var info))
            {
                info = Measure(item);
                infos[item.Prefab.Identifier] = info;
            }
            return info;
        }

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
                info.Capacity = BagCapacity(item);
                if (info.Capacity <= 0f) { return info; }
                info.Slot = InvSlotType.Bag;
                AddStats(info, wearable);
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
            AddStats(info, wearable);
            return info;
        }

        private static void AddStats(WearInfo info, Wearable wearable)
        {
            if (wearable.WearableStatValues != null)
            {
                foreach (var stat in wearable.WearableStatValues)
                {
                    string name = stat.Key.ToString();
                    if (SpeedStats.Contains(name)) { info.Stats += stat.Value * 40f; }
                    else if (name == "FlowResistance") { info.Stats += stat.Value * 5f; }
                }
            }
            if (wearable.SkillModifiers != null)
            {
                info.Skills = wearable.SkillModifiers.Select(p => (p.Key, p.Value)).ToArray();
            }
        }

        /// <summary>How well a head item protects (Outfit's score; 0 when not worn on the head or worn for what it does: a lamp, a HUD).</summary>
        internal static float HeadProtection(Item item) => item != null && Info(item) is WearInfo info && info.Slot == InvSlotType.Head ? info.Protection : 0f;

        /// <summary>A bag's slots: the ones taking ordinary small/medium items in full, the rest (ammo, medicine only) at a third.</summary>
        private static float BagCapacity(Item item)
        {
            float slots = 0f;
            foreach (var container in item.GetComponents<ItemContainer>())
            {
                if (container.Capacity <= 0) { continue; }
                bool general = container.ContainableItemIdentifiers.Contains(SmallItem) || container.ContainableItemIdentifiers.Contains(MediumItem);
                slots += container.Capacity * (general ? 1f : SpecialSlotShare);
            }
            return slots;
        }

        private static float Score(Character character, Item item, WearInfo info)
        {
            var primary = character.Info?.Job?.PrimarySkill?.Identifier ?? Identifier.Empty;
            float skills = info.Skills.Sum(s => s.value * (s.skill == primary ? 1f : 0.25f));
            // The medic's bag is for medicine: places that take only that count in full.
            float capacity = info.Slot == InvSlotType.Bag && primary == Medical && Medicine is ItemPrefab medicine ? Math.Max(info.Capacity, Room(item, medicine)) : info.Capacity;
            return info.Protection + info.Stats + skills + capacity * BagSlotValue + item.Quality * 0.5f;
        }
        private static ItemPrefab Medicine => ItemPrefab.Prefabs.TryGet("antibleeding1".ToIdentifier(), out ItemPrefab p) ? p : null;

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
