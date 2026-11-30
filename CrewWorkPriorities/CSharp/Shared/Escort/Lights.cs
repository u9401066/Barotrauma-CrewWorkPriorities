using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 燈具 (lights out there). Bots see in the dark, the player doesn't: guards opened up at 12 m on things nobody else
    /// could see. Escorts now take a working flashlight, mounted on the gun if it has a place for one, else worn on the
    /// head. Out in the water a guard only starts a fight with what is close, lit by someone on the team, or attacking.
    /// </summary>
    internal static class Lights
    {
        /// <summary>&lt;Lights&gt;: flashlights for escorts, no shooting into the dark.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool HoldDark = true;
            /// <summary>Close enough to be made out without any light.</summary>
            public static float Sight = 500f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                HoldDark = r.Bool("holddark", true);
                Sight = r.Float("sight", 5f, 1f, 30f) * 100f;
            }
        }

        internal static readonly Identifier Flashlight = "flashlight".ToIdentifier();
        private static readonly Identifier Battery = "mobilebattery".ToIdentifier();
        /// <summary>A beam still shows something a bit past its range.</summary>
        private const float Faint = 1.25f;
        /// <summary>A player's beam points where they look (bots always look at what they're after).</summary>
        private const float BeamHalf = 0.5f;
        private const float MinCharge = 20f;

        internal static bool IsFlashlight(Item item) =>
            item != null && !item.Removed && item.Condition > 0f && (item.Prefab.Identifier == Flashlight || item.HasTag(Flashlight)) && item.GetComponent<LightComponent>() != null;

        private static float ChargeOf(Item item) =>
            item.OwnInventory?.AllItems.Where(b => b.HasTag(Battery)).Select(b => b.ConditionPercentage).DefaultIfEmpty(0f).Max() ?? 100f;

        internal static bool Works(Item item, float min = 1f) => IsFlashlight(item) && ChargeOf(item) >= min;

        /// <summary>Where a gun takes a flashlight; null if it doesn't. <paramref name="fitted"/>: what is there already.</summary>
        internal static ItemContainer Mount(Item gun, out int slot, out Item fitted)
        {
            slot = -1;
            fitted = null;
            if (gun == null || gun.Removed) { return null; }
            foreach (var container in gun.GetComponents<ItemContainer>())
            {
                if (container.FindSuitableSubContainerIndex(Flashlight) is not int index || index >= container.Inventory.Capacity) { continue; }
                slot = index;
                fitted = container.Inventory.GetItemsAt(index).FirstOrDefault();
                return container;
            }
            return null;
        }

        /// <summary>Its light: on the gun in its hands, on its head or in its hand.</summary>
        internal static bool Has(Character bot) =>
            bot?.Inventory?.FindItem(i => Works(i) && (bot.HasEquippedItem(i) || (i.Container != null && Weapons.IsWeapon(i.Container))), recursive: true) != null;

        /// <summary>The nearest working one aboard, in a cabinet or on the floor, not on somebody's gun.</summary>
        internal static Item Find(Character bot) =>
            Item.ItemList.Where(i => Works(i, MinCharge) && i.GetRootInventoryOwner() is not Character && TaskSpawner.IsRestockSource(i, bot) && !Precious.IsPrecious(i) &&
                    !Outfit.IsReserved(i, bot) && (i.Container == null || !Weapons.IsWeapon(i.Container)) && !Armory.IsLocked(i, bot))
                .OrderBy(i => Vector2.DistanceSquared(i.WorldPosition, bot.WorldPosition)).FirstOrDefault();

        /// <summary>Someone on the team can make it out: close by, or in their light.</summary>
        internal static bool Seen(Character target, IEnumerable<Character> team)
        {
            foreach (var c in team)
            {
                if (c == null || c.Removed || c.IsDead) { continue; }
                Vector2 to = target.WorldPosition - c.WorldPosition;
                float distance = to.Length();
                if (distance < Settings.Sight) { return true; }
                if (distance < Reach(c, to / distance) && c.CanSeeTarget(target)) { return true; }
            }
            return false;
        }

        /// <summary>How far its lights reach in that direction.</summary>
        private static float Reach(Character c, Vector2 direction)
        {
            float reach = 0f;
            if (c.Inventory == null) { return reach; }
            foreach (var item in c.Inventory.FindAllItems(i => i.GetComponent<LightComponent>() != null, recursive: true))
            {
                bool mounted = item.Container != null && c.HeldItems.Contains(item.Container);
                if (!mounted && !c.HasEquippedItem(item)) { continue; }
                bool beam = IsFlashlight(item);
                if (beam && (!Works(item) || (!c.IsBot && !LooksAt(c, direction)))) { continue; }
                foreach (var light in item.GetComponents<LightComponent>())
                {
                    if (light.IsOn) { reach = Math.Max(reach, light.Range * (beam ? Faint : 1f)); }
                }
            }
            return reach;
        }

        private static bool LooksAt(Character c, Vector2 direction)
        {
            Vector2 look = c.CursorWorldPosition - c.WorldPosition;
            return look.LengthSquared() > 1f && Math.Acos(MathHelper.Clamp(Vector2.Dot(Vector2.Normalize(look), direction), -1f, 1f)) < BeamHalf;
        }
    }

    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>A working light: on the gun, else on the head (nothing there is taken off for it).</summary>
        private void AddLightNeed(List<KitNeed> list, Item gun)
        {
            if (!Lights.Settings.Enabled) { return; }
            var mount = Lights.Mount(gun, out int slot, out var fitted);
            list.Add(new KitNeed { Key = "lightheld", Label = "燈", Have = () => 1f, Has = i => Lights.IsFlashlight(i) && (character.HasEquippedItem(i) || i.Container == gun) });
            if (Lights.Has(character)) { return; }
            // A flat one on the gun: its battery is the charging round's to swap, on the head is free for another.
            bool onGun = mount != null && fitted == null;
            if (!onGun && character.Inventory.GetItemInLimbSlot(InvSlotType.Head) != null) { return; }
            var own = character.Inventory.FindItem(i => Lights.Works(i, 5f) && (i.Container == null || !Weapons.IsWeapon(i.Container)), recursive: true);
            if (own != null)
            {
                string how = null;
                if (onGun && mount.Inventory.TryPutItem(own, slot, allowSwapping: false, allowCombine: false, user: character)) { how = $"裝到 {gun.Name} 上"; }
                else if (own.AllowedSlots.Contains(InvSlotType.Head) && character.Inventory.TryPutItem(own, character, new[] { InvSlotType.Head })) { how = "戴在頭上"; }
                if (how != null) { Escort.Log(character, $"把 {own.Name} {how}（照明）"); }
                return;
            }
            list.Add(new KitNeed
            {
                Key = "light",
                Label = "手電筒",
                Have = () => character.Inventory.FindItem(i => Lights.Works(i, 5f), recursive: true) != null ? 1f : 0f,
                Has = Lights.IsFlashlight,
                Ids = new[] { Lights.Flashlight },
                Source = i => Lights.Works(i, 20f) && TaskSpawner.IsRestockSource(i, character) && !Precious.IsPrecious(i) && (i.Container == null || !Weapons.IsWeapon(i.Container)),
                Borrow = i => Lights.Works(i, 20f) && (i.Container == null || !Weapons.IsWeapon(i.Container))
            });
        }
    }
}
