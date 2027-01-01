using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.2 M4 (SPEC-2.22.2 §4 M4, ADDENDUM §13 C9 and §11.4): the one put observer. Before, Storage (both
    /// ItemInventory.TryPutItem overloads) and Tidy (CharacterInventory.TryPutItem) had postfixes of their own; every
    /// successful put of those overloads goes through Inventory.PutItem (Inventory.TryPutItem → PutItem, ds_all.cs 41312 and
    /// 41352; ItemInventory's overrides call the base, 48267 and 48287; CharacterInventory's call PutItem, 39677/39716/39809,
    /// whose override calls the base first, 39842 @ v1.15.40.0). Known gap kept on purpose: a stack combined into one
    /// already in the slot (Item.Combine, ds_all.cs 41342) puts nothing and is not seen. The prefixes (Ownership's PutPrefix,
    /// 2.22.1's PlayerRequests.PickPrefix) stay as they are.
    /// </summary>
    internal static partial class Ownership
    {
        /// <summary>Optional observer for a player's successful direct handoff, never a bag or a floor pickup.</summary>
        internal static Action<Character, Character, Item> DirectGift;

        /// <summary>
        /// 2.22.2 review (spec-11, SPEC §3.5 row 4, report only): the round's item moves seen by the put observer, the
        /// baseline of 2.22.5's no-op guards ("物品移動 N 次/分" in the round's report).
        /// </summary>
        internal static ref int Moves => ref Mine.Moves;

        /// <summary>
        /// Postfix of Inventory.PutItem: a player's put into a home container (Storage), a player's gift into a bot's
        /// inventory (Tidy), then ShipEvents.ItemPut. A Guard method (§11.4): when another mod's prefix skipped the original,
        /// Compat decides, and with &lt;SafetyFixes skippedoriginal&gt; nothing is seen unless the item really is in there now.
        /// </summary>
        public static void PutPostfix(Inventory __instance, Item item, Character user, bool __runOriginal)
        {
            if (!Compat.Seen("Inventory.PutItem", __runOriginal)) { return; }
            try
            {
                if (item == null || __instance == null) { return; }
                if (Fixes.SafetySkippedOriginal.On && item.ParentInventory != __instance) { return; }
                if (__instance is ItemInventory container) { Storage.PlayerPutPostfix(container, item, user, true); PreciousRounds.Put(container, item, user); }
                else if (__instance is CharacterInventory pockets) { Tidy.GivenPostfix(pockets, item, user, true); }
                if (Config.IsAuthority)
                {
                    Moves++;
                    ShipEvents.Publish(ShipEventKind.ItemPut, item.ID, item.CurrentHull?.ID ?? 0);
                    if (__runOriginal && user?.IsPlayer == true && item.ParentInventory == __instance &&
                        __instance is CharacterInventory hands && hands.Owner is Character bot && bot.TeamID == user.TeamID &&
                        Config.IsManagedBot(bot)) { DirectGift?.Invoke(user, bot, item); }
                }
            }
            catch (Exception e) { ModLog.Error("Ownership.PutObserver", e); }
        }
    }
}
