using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Readiness of the weapons a guard can take into the field.</summary>
    internal static partial class Armory
    {
        /// <summary>Unknown feeds include modded self-powered weapons. They may go along but cannot certify covering fire.</summary>
        internal static bool FieldFeed(bool known, bool loaded, bool spare, bool allowUnknown) =>
            known ? loaded || spare : allowUnknown && loaded;

        /// <summary>The guard's own kit only. Prefer a confirmed gun to an opaque one even when both may be dispatched.</summary>
        internal static Item FieldGun(Character bot, bool allowUnknown = false)
        {
            if (bot?.Inventory == null) { return null; }
            Item fallback = null;
            var confirmed = bot.Inventory.FindItem(item =>
            {
                if (!Weapons.Works(item) || Weapons.Get(item) is not { IsWeapon: true, Ranged: true } info) { return false; }
                bool known = info.Ammo.Length > 0;
                if (!known && (!allowUnknown || fallback != null)) { return false; }
                bool loaded = IsLoaded(item, bot, info);
                if (!FieldFeed(known, loaded, known && !loaded && SpareAmmo(bot, info) > 0f, allowUnknown)) { return false; }
                if (known) { return true; }
                fallback = item;
                return false;
            }, recursive: true);
            return confirmed ?? fallback;
        }
    }
}
