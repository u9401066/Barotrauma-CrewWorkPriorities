// 2.22.7 (K4): Recharge's start, split from Recharge.cs (the file limit). TryStart is the 2.22.6 restock-pass pick (with
// <BoardFixes jobswave2> off or the board's jobs off); Begin is the start both the old pick and the board's grant run
// (Recharge.Board.cs). The fresh-cell search reads ItemScan.Candidates (SPEC-2.22.7 W6; ItemIndex is deleted at the settle).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Recharge's start: the old restock-pass pick, the shared start and the searches for gear to swap in.</summary>
    internal static partial class Recharge
    {
        /// <summary>The fresh-cell search's candidates (reused; ItemScan.Candidates clears it).</summary>
        private static readonly List<Item> freshScratch = new List<Item>();

        /// <summary>Peace for the swaps: no fight and no damage control (outside it only a medic's own medical gear).</summary>
        private static bool Peace() => WorldState.Holds(Cond.Peace) && !DamageControl.Active;

        /// <summary>Boarders aboard: no swap at all.</summary>
        private static bool BoardedNow() => WorldState.Boarded;

        /// <summary>
        /// From the restock pass, after tidying: one swap at <see cref="Settings.Priority"/> (above tidying, below every
        /// task in <paramref name="above"/>), only in peace, one job crew-wide. 2.22.7: only off the board (with the board's
        /// wave-2 jobs on, <see cref="Publish"/> offers the swaps and the board picks who goes).
        /// </summary>
        internal static bool TryStart(AIObjectiveManager manager, Character character, float above, double now)
        {
            if (!Settings.Enabled || !Config.Enabled || job != null || BoardedNow() || ChoreBoard.On) { return false; }
            // Outside peace only a medic's own medical gear.
            bool peace = Peace();
            if (!peace && !character.IsMedic) { return false; }
            float priority = peace ? Settings.Priority : Math.Max(Settings.Priority, MedicalPriority);
            // A scanner's cell ranks below blood typing and the blood bank (HealthScanner), and only in peace.
            float scannerPriority = Math.Min(Settings.Priority, HealthScanner.Settings.Priority);
            if (Math.Min(priority, scannerPriority) <= above) { return false; }
            var current = manager.CurrentObjective;
            // 2.21: the common part through the roster.
            bool legacy = WorldState.IsAvailable(character) && !(current != null && current is not AIObjectiveIdle && current.Priority >= priority);
            if (!RosterSweep.Free(character, new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, priority, null, FreeFlags.MainSub | FreeFlags.AllowOrdered, FreeClaims.None), "Recharge.TryStart", legacy)) { return false; }
            if (!Ready(character, manager)) { return false; }
            // Its own gear doesn't wait for the crew-wide scan (medical gear first); anyone else's stored gear does.
            var (gear, spent, battery) = FindOwn(character, now, medical: true, peace, priority > above, scannerPriority > above);
            if (gear == null && peace) { (gear, spent, battery) = FindOwn(character, now, medical: false, peace, priority > above, scannerPriority > above); }
            // 2.21.1: the spare scanners (cabinets, crates, the floor) before the crew-wide scan, at the scanner's rank.
            if (gear == null && peace && scannerPriority > above) { (gear, spent) = HealthScanner.NextSpare(character, now); battery = gear != null; }
            if (gear != null && HealthScanner.IsScanner(gear)) { priority = scannerPriority; }
            if (gear == null)
            {
                if (!peace || now < nextScan) { return false; }
                nextScan = now + ScanInterval;
                long scanned = Perf.Begin();
                (gear, spent, battery) = FindStored(character, now);
                Perf.End(PStored, scanned);
            }
            if (gear == null) { return false; }
            return Begin(manager, character, gear, spent, battery, priority, peace, now, null);
        }

        /// <summary>The bot can do a swap where it is: a hand free, in a room, at home, its inventory there, no order keeping its diving gear on.</summary>
        private static bool Ready(Character character, AIObjectiveManager manager) =>
            WorldState.HasHands(character, both: false) && character.CurrentHull != null && Loadout.AtHome(character) &&
            character.Inventory is CharacterInventory && !DivingGear.OrderKeepsGear(manager);

        /// <summary>
        /// Starts the swap of <paramref name="spent"/> (null: an empty cell slot) in <paramref name="gear"/> by
        /// <paramref name="character"/> at <paramref name="priority"/>: a fresh one must exist (a scanner's: <see cref="ScannerMin"/>,
        /// said when there is none), and the bot carries one or has a free slot to fetch one. <paramref name="lease"/>: the
        /// board's grant (2.22.7, jobswave2; the lease is the claim); null: the old pick, claimed as an errand. False: not started
        /// (the gear may wait, <see cref="skip"/>).
        /// </summary>
        private static bool Begin(AIObjectiveManager manager, Character character, Item gear, Item spent, bool battery, float priority, bool peace, double now, BoardLease lease)
        {
            if (character.Inventory is not CharacterInventory inv) { return false; }
            var container = spent == null ? CellContainer(gear) ?? gear.GetComponent<ItemContainer>() : gear.GetComponent<ItemContainer>();
            bool scanner = HealthScanner.IsScanner(gear);
            float min = scanner ? ScannerMin(container, spent, character) : FreshCondition;
            // No cell for a scanner aboard: said (once in ten minutes), not skipped silently (2.21.1).
            if (float.IsNaN(min))
            {
                HealthScanner.NoCell(gear, character, now);
                skip[gear] = now + SkipTime / 4;
                return false;
            }
            // Fetching a fresh one takes a free backpack slot (the swap itself trades places, no second one).
            bool carriesFresh = inv.FindItem(i => i != spent && IsFreshFor(i, container, battery, character, min), recursive: true) != null;
            // A caregiver's scanner with a crewmate already bringing the cell (Teamwork): the medic swaps it in when it comes.
            if (!carriesFresh && scanner && HealthScanner.WaitsForBattery(character, gear)) { return false; }
            if (!carriesFresh && !FreeSlot(inv)) { return false; }
            long looked = Perf.Begin();
            bool none = !carriesFresh && !AnyFresh(container, battery, character, min);
            Perf.End(PFresh, looked);
            if (none) { skip[gear] = now + SkipTime / 4; return false; }
            var objective = new AIObjectiveSwap(character, manager, gear, spent, battery, priority, min);
            var started = new Job { Bot = character, Objective = objective, Gear = gear, Started = now, Lease = lease };
            job = started;
            if (lease == null)
            {
                // R34 legacy jobswave2 // R36 kept jobswave2 2.22.10
                RosterSweep.Claim(character, ErrandSource.Recharge, character.ID, $"{(battery ? "換電池" : "換氧氣瓶")}@{gear.Name}", "Recharge", WorkClass.Upkeep, null, objective,
                    held: () => job == started, lapse: () => started.Lapsed = true);
            }
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Fill, $"{(battery ? "換電池" : "換氧氣瓶")}({gear.Name})", priority, peace ? Cond.Peace : Cond.None));
            string where = gear.GetRootInventoryOwner() == character ? "身上的" : $"{(gear.RootContainer ?? gear).Name} 裡的";
            if (scanner) { HealthScanner.NoteSwap(character, gear, spent, carriesFresh); }
            else
            {
                Log.Line(spent == null
                    ? $"[CWP 充電] {character.Name}：{where}{gear.Name} 沒有電池 → 裝一個充飽的{(carriesFresh ? "（身上就有）" : "")}{(lease != null ? "（工作板）" : "")}"
                    : $"[CWP 充電] {character.Name}：{where}{gear.Name} 的 {spent.Name} 剩 {spent.ConditionPercentage:0}% → 換一個{(battery ? "充飽的電池" : "滿的氧氣瓶")}，舊的拿去{(battery ? "充電" : "充氣")}{(carriesFresh ? "（身上就有）" : "")}{(lease != null ? "（工作板）" : "")}", Color.LightBlue);
            }
            Speech.Say(character, Talk.Chatter, Topic.Tidy, $"{gear.Name}的{(battery ? "電池" : "氧氣")}快沒了，我換一個。", "cwprecharge", 300f);
            return true;
        }

        /// <summary>The bot's inventory has an empty Any slot (room to fetch a fresh one).</summary>
        private static bool FreeSlot(CharacterInventory inv)
        {
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { return true; }
            }
            return false;
        }

        /// <summary>
        /// A fresh one for this gear exists anywhere the bot may take it from. Only the items whose prefab the gear can
        /// hold (ItemScan.Candidates; the test per item is the same; 2.22.9: &lt;StationFixes perf&gt; retired), else (no
        /// container) every item.
        /// </summary>
        private static bool AnyFresh(ItemContainer container, bool battery, Character character, float min)
        {
            if (container != null)
            {
                ItemScan.Candidates(p => container.CanBeContained(p), freshScratch);
                foreach (var i in freshScratch)
                {
                    if (IsFreshFor(i, container, battery, character, min)) { freshScratch.Clear(); return true; }
                }
                freshScratch.Clear();
                return false;
            }
            return Item.ItemList.Any(i => IsFreshFor(i, container, battery, character, min));
        }

        /// <summary>
        /// Gear the bot carries (not worn diving gear: the diving modules swap that while it's in use); medical gear or the
        /// rest; a spent cell or tank, or an empty cell slot. A scanner only in peace and when its rank is free
        /// (<paramref name="scanners"/>), other gear when its own is (<paramref name="others"/>).
        /// </summary>
        private static (Item, Item, bool) FindOwn(Character character, double now, bool medical, bool peace, bool others, bool scanners)
        {
            foreach (var gear in character.Inventory.FindAllItems(i => i.OwnInventory != null && i.HasTag(MedicalTag) == medical, recursive: true))
            {
                if (skip.TryGetValue(gear, out double until) && now < until) { continue; }
                if ((DivingGear.IsDivingGear(gear) && character.HasEquippedItem(gear)) || !OnSideOf(gear, character)) { continue; }
                bool scanner = HealthScanner.IsScanner(gear);
                if (scanner ? !(peace && scanners) : !others) { continue; }
                var spent = SpentIn(gear, out bool battery);
                if (spent != null) { return (gear, spent, battery); }
                if (EmptyCellSlot(gear)) { return (gear, null, true); }
            }
            return (null, null, false);
        }

        /// <summary>
        /// The nearest gear stored in a cabinet or locker at home that the bot may open: the sub's for a bot aboard, our
        /// station's (joined, 2.20.6) for a bot in the station that the station gate lets work there.
        /// </summary>
        private static (Item, Item, bool) FindStored(Character character, double now)
        {
            Item bestGear = null, bestSpent = null;
            bool bestBattery = false;
            float bestDistance = float.MaxValue;
            foreach (var gear in Item.ItemList)
            {
                if (!StoredSpent(gear, now, out var root, out var spent, out bool battery) || !MayServe(character, gear, root)) { continue; }
                float distance = Vector2.DistanceSquared(character.WorldPosition, root.WorldPosition);
                if (distance >= bestDistance) { continue; }
                bestDistance = distance;
                bestGear = gear;
                bestSpent = spent;
                bestBattery = battery;
            }
            return (bestGear, bestSpent, bestBattery);
        }

        /// <summary>Gear stored in a cabinet or locker (legitimate, not waiting after a failure) with a spent tank or cell; <paramref name="root"/>: its storage.</summary>
        private static bool StoredSpent(Item gear, double now, out Item root, out Item spent, out bool battery)
        {
            root = null;
            spent = null;
            battery = false;
            if (gear.Removed || gear.OwnInventory == null || gear.Container == null || gear.Illegitimate) { return false; }
            root = gear.RootContainer;
            if (root == null || !Storage.IsStorage(root) || Skipped(gear, now)) { return false; }
            spent = SpentIn(gear, out battery);
            return spent != null;
        }
    }
}
