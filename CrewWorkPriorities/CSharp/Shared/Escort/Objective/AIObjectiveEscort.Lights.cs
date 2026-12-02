using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Getting ready: a light on the gun or on the head.</summary>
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
                Source = i => Lights.Works(i, 20f) && Loadout.IsRestockSource(i, character) && !Precious.IsPrecious(i) && (i.Container == null || !Weapons.IsWeapon(i.Container)),
                Borrow = i => Lights.Works(i, 20f) && (i.Container == null || !Weapons.IsWeapon(i.Container))
            });
        }
    }
}
