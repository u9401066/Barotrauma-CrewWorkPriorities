// 2.22.10.2 K2 (SPEC-2.22.10.2 §2 K2.3, <CareFixes makeroom>; WHY item 2 as corrected by CHALLENGE-2): room in the pockets before
// a surgeon takes a needed tool. Vanilla's TakeItem without equip puts the item into a free backpack slot (Any); with none the
// take fails and AIObjectiveGetItem retries with equip, and TakeItem then moves what is in the hands to a free Any slot or, with
// none, drops it (Ref R160): the 12-21 surgeon dropped one planned tool for the next, back and forth ("[CWP 攜帶] … 換上 … 失敗").
// The order here: (i) the surgical kit (ToFetch: its tools need no slot of their own), (ii) one unowned, unplanned item from a
// backpack slot into the surgeon's own bag or a cabinet within reach in the room, (iii) last resort, one unowned non-essential
// item dropped (never a weapon, diving gear, medicine, a bag or container, an ID card, a player's gift, a player-first item, a
// planned tool). The carry ledger's own room-making on an equip (CarryLedger.FreeSlot) calls RoomFor for a planned tool.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>makeroom: a free backpack slot for the surgeon's next tool (2.22.10.2 K2).</summary>
    internal static partial class Surgery
    {
        /// <summary>
        /// Before the surgeon takes <paramref name="wanted"/>: with makeroom on and no free backpack slot that takes it, one unowned
        /// unplanned item is stowed (a bag, a cabinet within reach) or, last, dropped. What was done in words; null: nothing
        /// needed, the switch off, or nothing may go (the take then runs as vanilla's).
        /// </summary>
        internal static string MakeRoom(Op op, Character m, Item wanted)
        {
            if (!Fixes.CareMakeRoom.On || op == null || wanted == null || m?.Inventory is not CharacterInventory inv) { return null; }
            if (!wanted.AllowedSlots.Contains(InvSlotType.Any) || inv.IsAnySlotAvailable(wanted)) { return null; }
            var orphans = CarryLedger.Orphans(m, Tidy.KeptWhy(m), Timing.TotalTime, slotsOnly: true);
            foreach (var o in orphans)
            {
                if (!InAnySlot(inv, o) || Planned(op, o) || o == wanted) { continue; }
                if (Pockets.TryPack(m, o)) { return Said(m, $"把 {o.Name} 收進 {o.Container?.Name}"); }
            }
            foreach (var o in orphans)
            {
                if (!InAnySlot(inv, o) || Planned(op, o) || o == wanted || m.CurrentHull == null) { continue; }
                var shelf = TablePrep.ShelfFor(o, m.CurrentHull, m, Timing.TotalTime);
                if (shelf != null && m.CanInteractWith(shelf.Item) && shelf.Inventory.TryPutItem(o, m)) { return Said(m, $"把 {o.Name} 放進 {shelf.Item.Name}"); }
            }
            foreach (var o in orphans)
            {
                if (!InAnySlot(inv, o) || o == wanted || !Droppable(op, m, o)) { continue; }
                o.Drop(m);
                return Said(m, $"放下 {o.Name}（袋子和附近櫃子都放不下）");
            }
            return null;
        }

        /// <summary>
        /// 2.22.10.2 K2 (makeroom), for CarryLedger.FreeSlot: an equip by <paramref name="bot"/>, the hands of a live operation, is
        /// blocked by <paramref name="blocker"/> with no free slot; when either is a tool that operation plans, room is made so
        /// vanilla moves the blocker into the freed slot instead of dropping it. What was done; null: not an operation's.
        /// </summary>
        internal static string RoomFor(Character bot, Item wanted, Item blocker)
        {
            if (!Fixes.CareMakeRoom.On || bot == null || blocker == null || ops.Count == 0) { return null; }
            foreach (var op in ops.Values)
            {
                if (op.Hands != bot || op.Finished) { continue; }
                if (!Planned(op, blocker) && !Planned(op, wanted)) { return null; }
                return MakeRoom(op, bot, blocker);
            }
            return null;
        }

        /// <summary>The item is in one of the bot's backpack slots (a slot freed for another item).</summary>
        private static bool InAnySlot(CharacterInventory inv, Item item) => item != null && item.ParentInventory == inv && inv.IsInLimbSlot(item, InvSlotType.Any);

        /// <summary>The operation plans this item (or it is a Neurotrauma surgery tool, or the very item being fetched).</summary>
        private static bool Planned(Op op, Item item)
        {
            if (item == null) { return false; }
            RefreshTools();
            var id = item.Prefab.Identifier;
            return item == op.Picked || op.Needs.Contains(id) || surgeryTools.Contains(id);
        }

        /// <summary>
        /// The last resort may drop it: unowned (it is an orphan), not planned, not essential (a weapon, diving gear, medicine, a
        /// bag or a container, an ID card), not a player's gift and not held for a player first.
        /// </summary>
        private static bool Droppable(Op op, Character m, Item o)
        {
            if (Planned(op, o) || Weapons.IsWeapon(o) || DivingGear.IsDivingGear(o) || ItemCatalog.Of(o)?.IsMedicine == true) { return false; }
            if (o.OwnInventory != null || o.AllowedSlots.Contains(InvSlotType.Bag) || o.GetComponent<IdCard>() != null) { return false; }
            return !Tidy.IsGiven(o, m) && TakeGate.Judge(o) == PlayerFirstVerdict.Free;
        }

        /// <summary>The room line (Detail) and its words back.</summary>
        private static string Said(Character m, string what)
        {
            Log.Detail(LogArea.Medical, $"[CWP 手術] {m.Name} 拿器械前先騰位置：{what}（<CareFixes makeroom>）", Microsoft.Xna.Framework.Color.LightBlue);
            return what;
        }
    }
}
