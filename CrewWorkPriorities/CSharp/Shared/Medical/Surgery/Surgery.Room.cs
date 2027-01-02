// 2.22.10.2 K2 (SPEC-2.22.10.2 §2 K2.3, <CareFixes makeroom>); rewritten in 2.23.1 (play 12-22 22:15:24-22:16:27: the medic
// swapped the suture and the surgical kit 1918 times). Vanilla's TakeItem without equip puts the item into a free backpack slot
// (Any); with none the take fails, AIObjectiveGetItem retries with equip, and TakeItem then moves what is in the hands to a free
// Any slot or, with none, drops it (Ref R160). Why the room-making found nothing then: it only looked at the carry ledger's
// orphans, and on a medic there are none (every medicine is "the medic's medicine": "身上 21 件：有主 21、無主 0｜背包空位 0、
// 袋子空位 0"), it moved one item where a slot holds a stack, and it tried one cabinet of the room, in reach or not.
// The order now, whole slots at a time, the least needed first (Worth): into the medic's own bags, into any cabinet in reach,
// last onto the floor where it stands (never a weapon, diving gear, a bag, an ID card, a player's gift or claim, a painkiller,
// a planned tool). A bag or a cabinet is used when the fetch starts; the floor only at the moment of the take (BeforeTake).
// The rule that ends the loop is BeforeTake's: a take that would push a planned tool out of the hands is refused, so no fetch
// ever lowers what is on hand (Surgery.Laid.cs has the way on when no slot can be freed at all).
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>makeroom: a free backpack slot for the surgeon's next tool, or no take (2.22.10.2 K2, 2.23.1).</summary>
    internal static partial class Surgery
    {
        /// <summary>How much the surgeon needs what a backpack slot holds, the least needed first; <see cref="Never"/>: stays.</summary>
        private enum Worth
        {
            /// <summary>Nobody keeps it (the carry ledger's orphan).</summary>
            Loose,
            /// <summary>Medicine this patient has no use for, with more of its kind on the medic.</summary>
            Spare,
            /// <summary>Medicine this patient has no use for.</summary>
            Medicine,
            /// <summary>Its own tools and reusable devices.</summary>
            Tool,
            /// <summary>Medicine that suits something the patient has.</summary>
            Remedy,
            /// <summary>Never put away.</summary>
            Never,
        }

        private static readonly Identifier CarriedBox = "mobilecontainer".ToIdentifier();
        /// <summary>The backpack slots that may be cleared, by need (reused).</summary>
        private static List<(int Slot, Worth Worth)> clearable => Mine.clearable;

        /// <summary>
        /// Room for <paramref name="wanted"/> in the backpack slots (true: there is, or it doesn't go into one), made slot by slot
        /// if needed; <paramref name="floor"/>: the last resort, dropping, may be used now. <paramref name="did"/>: what was done, in words.
        /// </summary>
        internal static bool MakeRoom(Op op, Character m, Item wanted, bool floor, out string did)
        {
            did = null;
            if (op == null || wanted == null || m?.Inventory is not CharacterInventory inv) { return true; }
            if (!wanted.AllowedSlots.Contains(InvSlotType.Any) || inv.IsAnySlotAvailable(wanted)) { return true; }
            if (!Fixes.CareMakeRoom.On) { return false; }
            Clearable(op, m, inv, wanted);
            foreach (var (slot, _) in clearable)
            {
                if (Empty(inv, slot, i => Pockets.TryPack(m, i), out string name) && inv.IsAnySlotAvailable(wanted)) { did = Said(op, m, $"把 {name} 收進袋子"); return true; }
            }
            foreach (var (slot, _) in clearable)
            {
                if (Empty(inv, slot, i => Shelve(m, i), out string name) && inv.IsAnySlotAvailable(wanted)) { did = Said(op, m, $"把 {name} 放進旁邊的櫃子"); return true; }
            }
            if (!floor) { return false; }
            foreach (var (slot, _) in clearable)
            {
                if (Empty(inv, slot, i => { i.Drop(m); return true; }, out string name) && inv.IsAnySlotAvailable(wanted)) { did = Said(op, m, $"放下 {name}（袋子和附近櫃子都放不下）"); return true; }
            }
            return false;
        }

        /// <summary>
        /// Before a fetch starts: room for <paramref name="wanted"/> is there, or can be made at the take. False: every slot holds
        /// something that stays (the tools are laid out by the patient then, Surgery.Laid.cs).
        /// </summary>
        internal static bool RoomAhead(Op op, Character m, Item wanted, out string did)
        {
            if (MakeRoom(op, m, wanted, floor: false, out did) || !Fixes.CareMakeRoom.On) { return true; }
            Clearable(op, m, (CharacterInventory)m.Inventory, wanted);
            return clearable.Count > 0;
        }

        /// <summary>
        /// From the prefix of vanilla's AIController.TakeItem: may this bot take <paramref name="item"/> now? Only a live operation's
        /// hands taking one of its tools are asked: with no room and none to be made the take is refused, because vanilla would
        /// drop what is in the hands for it (the 12-22 swap loop). Everything else (a weapon, a mask) is vanilla's.
        /// </summary>
        internal static bool BeforeTake(Character bot, Item item, CharacterInventory inv)
        {
            if (!Fixes.CareMakeRoom.On || ops.Count == 0 || bot == null || item == null || inv?.Owner != bot || item.GetRootInventoryOwner() == bot) { return true; }
            if (OpBy(bot) is not Op op || !Planned(op, item)) { return true; }
            if (MakeRoom(op, bot, item, floor: true, out _) && item.AllowedSlots.Contains(InvSlotType.Any)) { return true; }
            // No slot: it would go into the hands. Fine while they hold none of the operation's tools.
            foreach (var held in bot.HeldItems)
            {
                if (held == item || !Planned(op, held) || inv.IsAnySlotAvailable(held)) { continue; }
                if (ClosesWith(op, item.Prefab.Identifier) && held.Prefab != item.Prefab && !Layable(op, bot)) { continue; }
                op.LayNow |= Layable(op, bot);
                Once(op, $"[CWP 手術] {bot.Name} 不拿 {item.Name}：會把手上要用的 {held.Name} 擠掉（{(op.LayNow ? "先把帶著的器械放到病人旁邊" : "身上沒有可以放下的東西")}；<CareFixes makeroom>）", Microsoft.Xna.Framework.Color.Orange);
                return false;
            }
            return true;
        }

        /// <summary>
        /// 2.22.10.2 K2 (makeroom), for CarryLedger.FreeSlot: an equip by <paramref name="bot"/>, the hands of a live operation, is
        /// blocked by <paramref name="blocker"/> with no free slot; when either is a tool that operation plans, room is made so
        /// vanilla moves the blocker into the freed slot instead of dropping it. What was done; null: not an operation's.
        /// </summary>
        internal static string RoomFor(Character bot, Item wanted, Item blocker)
        {
            if (!Fixes.CareMakeRoom.On || OpBy(bot) is not Op op || (!Planned(op, blocker) && !Planned(op, wanted))) { return null; }
            return MakeRoom(op, bot, blocker, floor: true, out string did) ? did : null;
        }

        /// <summary>The live operation whose hands this bot is (null: none).</summary>
        private static Op OpBy(Character bot)
        {
            if (bot == null || ops.Count == 0) { return null; }
            foreach (var op in ops.Values) { if (op.Hands == bot && !op.Finished) { return op; } }
            return null;
        }

        /// <summary>The backpack slots whose whole content may go, the least needed first, into <see cref="clearable"/>.</summary>
        private static void Clearable(Op op, Character m, CharacterInventory inv, Item wanted)
        {
            clearable.Clear();
            var loose = new HashSet<Item>(CarryLedger.Orphans(m, Tidy.KeptWhy(m), GameClock.Now, slotsOnly: true));
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any || inv.GetItemAt(i) is not Item first) { continue; }
                var worth = WorthOf(op, m, inv, i, first, wanted, loose.Contains(first));
                if (worth != Worth.Never) { clearable.Add((i, worth)); }
            }
            clearable.Sort((a, b) => a.Worth != b.Worth ? a.Worth.CompareTo(b.Worth) : a.Slot.CompareTo(b.Slot));
        }

        /// <summary>How much the surgeon needs the stack in slot <paramref name="slot"/> (the strictest of its items' protections).</summary>
        private static Worth WorthOf(Op op, Character m, CharacterInventory inv, int slot, Item first, Item wanted, bool loose)
        {
            foreach (var i in inv.GetItemsAt(slot))
            {
                // Protect the kit as a whole when clearing a main slot, including untagged field and surgical kits.
                if (Pockets.Pocket(i, null) != null ||
                    i.OwnInventory?.FindItem(child => child == wanted || Planned(op, child) || Tidy.IsGiven(child, m) || Keeps(child),
                        recursive: true) != null) { return Worth.Never; }
                if (i == wanted || Planned(op, i) || !i.IsInteractable(m) || Tidy.IsGiven(i, m) || TakeGate.Judge(i) != PlayerFirstVerdict.Free) { return Worth.Never; }
                // A refused pocket move must not turn a reserved delivery into a cabinet move or floor drop.
                if (Pockets.ReservedForDuty(m, i)) { return Worth.Never; }
            }
            bool medicine = ItemCatalog.Of(first)?.IsMedicine == true;
            if (DivingGear.IsDivingGear(first) || (!medicine && Weapons.IsWeapon(first)) || first.HasTag(CarriedBox) || first.GetComponent<Barotrauma.Items.Components.IdCard>() != null) { return Worth.Never; }
            if (first.AllowedSlots.Any(s => s is InvSlotType.Bag or InvSlotType.Card or InvSlotType.Headset)) { return Worth.Never; }
            var id = first.Prefab.Identifier;
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules != null && (rules.Painkillers.ContainsKey(id) || rules.Anesthetics.Contains(id))) { return Worth.Never; }
            if (loose && !medicine) { return Worth.Loose; }
            if (!medicine || MedicalKnowledge.IsReusable(id)) { return Worth.Tool; }
            if (Suits(op.Patient, first)) { return Worth.Remedy; }
            if (loose) { return Worth.Loose; }
            int kind = m.Inventory.FindAllItems(i => i.Prefab == first.Prefab, recursive: true).Count;
            return kind > inv.GetItemsAt(slot).Count() ? Worth.Spare : Worth.Medicine;
        }

        /// <summary>The item treats something the patient has now (the game's suitability, as medical.xml corrects it).</summary>
        private static bool Suits(Character p, Item item)
        {
            if (p?.CharacterHealth == null) { return false; }
            foreach (var a in p.CharacterHealth.GetAllAfflictions())
            {
                if (a.Strength > 0f && a.Prefab.GetTreatmentSuitability(item) > 0f) { return true; }
            }
            return false;
        }

        /// <summary>Every item of the slot goes by <paramref name="put"/>, until one doesn't; true: the slot is empty now.</summary>
        private static bool Empty(CharacterInventory inv, int slot, System.Func<Item, bool> put, out string name)
        {
            var stack = inv.GetItemsAt(slot).ToList();
            name = stack.Count == 0 ? "" : stack.Count > 1 ? $"{stack[0].Name} ×{stack.Count}" : stack[0].Name;
            foreach (var i in stack) { if (!put(i)) { break; } }
            return inv.GetItemAt(slot) == null;
        }

        /// <summary>Into the nearest cabinet of the room this bot can reach and open that takes the item (any of them, not the first of the room).</summary>
        private static bool Shelve(Character m, Item item) =>
            SupplySource.ShelfIn(m.CurrentHull, item, m, null, m.WorldPosition)?.OwnInventory is Inventory shelf && shelf.TryPutItem(item, m);

        /// <summary>The operation plans this item (or it is a Neurotrauma surgery tool, or the very item being fetched).</summary>
        private static bool Planned(Op op, Item item)
        {
            if (item == null) { return false; }
            RefreshTools();
            var id = item.Prefab.Identifier;
            return item == op.Picked || op.Needs.Contains(id) || surgeryTools.Contains(id);
        }

        /// <summary>The room line (Detail, once per operation) and its words back.</summary>
        private static string Said(Op op, Character m, string what)
        {
            Once(op, $"[CWP 手術] {m.Name} 拿器械前先騰位置：{what}（<CareFixes makeroom>）", Microsoft.Xna.Framework.Color.LightBlue);
            return what;
        }
    }
}
