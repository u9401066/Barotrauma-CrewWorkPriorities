using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The daily round (in peace, soon after docking and every &lt;Empties interval&gt;): a list of the empties at home
    /// (refilled ones on the other place's shelf first, then pockets, floors, cabinets and the bin), worked through one
    /// trip at a time crew-wide, each by <see cref="PlanFor"/>; what stays is counted with its reason. One line at the end:
    /// "[CWP 回收] 日常：口袋 a、地上 b、櫃子 c → 充氣 d、回收 e、拆 f、空罐箱 g".
    /// </summary>
    internal static partial class Empties
    {
        /// <summary>One round stops after this long, whatever is left.</summary>
        private const double PassLimit = 1200.0;
        /// <summary>Empties looked at in one step at most (the rest in the next one, two seconds later).</summary>
        private const int StepBudget = 20;

        /// <summary>One round of the routine: what it found, what it did, what it left and why.</summary>
        private sealed class Pass
        {
            public double Started;
            public int Pockets, Floors, Cabinets, Away;
            public readonly Queue<(Item Item, Source From)> Queue = new Queue<(Item, Source)>();
            public readonly Dictionary<Exit, int> Done = new Dictionary<Exit, int>();
            public readonly Dictionary<string, int> Left = new Dictionary<string, int>();
            /// <summary>2.22.1: items left waiting in place for a refill shelf ("原地等").</summary>
            public int Waiting;
            /// <summary>2.22.1: spent fuel rods left (no recycle path, not scrapped).</summary>
            public int Rods;

            public void Count(Exit exit, int n) => Done[exit] = Done.GetValueOrDefault(exit) + n;

            public void Leave(string why)
            {
                if (string.IsNullOrEmpty(why)) { why = "?"; }
                Left[why] = Left.GetValueOrDefault(why) + 1;
            }
        }

        private static Pass pass;
        private static int passes;

        private static void ResetPass()
        {
            pass = null;
            passes = 0;
            ResetHome();
        }

        /// <summary>The routine's round begins: the empties at home now, in the order they are dealt with.</summary>
        private static void StartPass(double now)
        {
            pass = new Pass { Started = now };
            passes++;
            foreach (var (item, from) in Survey(now))
            {
                pass.Queue.Enqueue((item, from));
                switch (from)
                {
                    case Source.Pocket: pass.Pockets++; break;
                    case Source.Floor: pass.Floors++; break;
                    case Source.Cabinet: pass.Cabinets++; break;
                    default: pass.Away++; break;
                }
            }
        }

        /// <summary>
        /// Every empty at home that might go somewhere, with where it is found: a tank or cell refilled (or stuck on a dead
        /// shelf) at the other place, what the crew's bots carry and don't need, what lies on a floor, what sits in a cabinet
        /// (the bin included). Waiting ones (<see cref="skip"/>) are left out. Also the smoke check's list.
        /// </summary>
        internal static List<(Item Item, Source From)> Survey(double now)
        {
            var list = new List<(Item, Source)>();
            var seen = new HashSet<Item>();
            void Add(Item item, Source from)
            {
                if (item != null && !item.Removed && seen.Add(item) && !Skipped(item, now)) { list.Add((item, from)); }
            }
            // Refilled at the other place, or stuck there on a shelf that stopped.
            foreach (var item in DueBack()) { Add(item, Source.Away); }
            foreach (var c in Character.CharacterList)
            {
                if (!PocketsListed(c)) { continue; }
                foreach (var item in PocketEmpties(c)) { Add(item, Source.Pocket); }
            }
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.ParentInventory != null || item.CurrentHull == null || item.Illegitimate || !HomeScope.IsHome(item.Submarine)) { continue; }
                // Only what one picks up and carries (not a device, nothing fixed to a wall).
                if (item.GetComponent<Barotrauma.Items.Components.Pickable>() == null || item.GetComponent<Barotrauma.Items.Components.Holdable>()?.Attached == true) { continue; }
                if (Classify(item) != EmptyKind.Keep) { Add(item, Source.Floor); }
            }
            // Spent ones on a shelf or dock that doesn't refill (Home & Harbor's small shelf with no oxygen generator linked),
            // whether or not storage's map lists it as a cabinet.
            foreach (var shelf in Item.ContainerItems)
            {
                if (shelf.Removed || shelf.OwnInventory == null || !HomeScope.IsHome(shelf.Submarine) || Storage.RefillerWorks(shelf)) { continue; }
                foreach (var item in shelf.OwnInventory.AllItems)
                {
                    if (Storage.IsRefillable(item, out bool battery) && Storage.IsRefillerKind(shelf, battery) && item.ConditionPercentage < Storage.RefillTripBelow && !item.Illegitimate) { Add(item, Source.Cabinet); }
                }
            }
            foreach (var cabinet in Storage.MapCabinets().OrderByDescending(c => c.HasTag(BinTag)))
            {
                var inv = cabinet.OwnInventory;
                // Never a machine it feeds (an oxygen dispenser some mod tags as a container).
                if (inv == null || !Storage.HoldsSpares(cabinet)) { continue; }
                foreach (var item in inv.AllItems)
                {
                    // A tank or cell still well filled isn't worth a trip of its own (storage's refill line).
                    if (item.Illegitimate || (Storage.IsRefillable(item, out _) && item.ConditionPercentage >= Storage.RefillTripBelow)) { continue; }
                    if (Classify(item) != EmptyKind.Keep) { Add(item, Source.Cabinet); }
                }
            }
            return list;
        }

        /// <summary>
        /// The tanks and cells of one home place on the other's shelf or dock that are due back: full, or on a shelf that
        /// stopped (the routine's first list, and 2.21.0 g5's back trips between rounds).
        /// </summary>
        internal static List<Item> DueBack()
        {
            var due = new List<Item>();
            foreach (var pair in HomeScope.RecordList())
            {
                var item = pair.Key;
                if (item.Removed || item.Container == null || !Storage.IsRefillable(item, out bool battery) || !Storage.IsRefillerKind(item.Container, battery)) { continue; }
                if (!HomeScope.IsHome(item.Container.Submarine) || !Away(item, item.Container)) { continue; }
                if (RefilledAway(item) || !Storage.RefillerWorks(item.Container)) { due.Add(item); }
            }
            return due;
        }

        /// <summary>
        /// The empties a bot carries and doesn't need: its backpack slots and its bags, not its kit (<see cref="Tidy.KeptFor"/>:
        /// loadout, job items, the spare tank, what a player gave it), not worn, not loaded in a tool.
        /// </summary>
        internal static List<Item> PocketEmpties(Character c)
        {
            var result = new List<Item>();
            if (c.Inventory is not CharacterInventory inv) { return result; }
            HashSet<Item> kept = null;
            foreach (var item in inv.FindAllItems(recursive: true))
            {
                if (item.Removed || c.HasEquippedItem(item) || !Loose(item) || item.IgnoreByAI(c)) { continue; }
                // Slots of the inventory itself: only the backpack ones (not hands, not worn).
                if (item.ParentInventory == inv && inv.FindIndex(item) is int slot && (slot < 0 || inv.SlotTypes[slot] != InvSlotType.Any)) { continue; }
                if (Classify(item) == EmptyKind.Keep) { continue; }
                kept ??= Tidy.KeptFor(c);
                if (kept.Contains(item) || Tidy.IsGiven(item, c)) { continue; }
                result.Add(item);
            }
            return result;
        }

        /// <summary>The routine's next trip: the next empty on the list that has a way out and a bot for it; at the end, its line.</summary>
        private static void Step(double now)
        {
            if (now - pass.Started > PassLimit)
            {
                while (pass.Queue.Count > 0) { pass.Queue.Dequeue(); pass.Leave("這一輪時間到了"); }
            }
            for (int looked = 0; pass.Queue.Count > 0; looked++)
            {
                if (looked >= StepBudget) { return; }
                var (item, from) = pass.Queue.Dequeue();
                if (item.Removed || Busy(item)) { continue; }
                string why = TryOne(item, from);
                if (why == null) { return; }
                if (why.Length > 0)
                {
                    pass.Leave(why);
                    // 2.22.1: what waits in place for a shelf, and spent rods with nowhere to go (the docked summary's).
                    if (why.Contains(WaitWord)) { pass.Waiting++; }
                    else if (item.HasTag(ReactorFuelTag)) { pass.Rods++; }
                }
            }
            EndPass(now);
        }

        /// <summary>One empty of the list: its trip started (null), handed to storage's own refill moves (""), or why it stays as it is.</summary>
        private static string TryOne(Item item, Source from)
        {
            Character bot;
            Plan plan;
            if (from == Source.Away)
            {
                if (item.Container == null) { return ""; }
                bot = PickBot(item, null);
                if (bot == null) { return "沒有空著的人"; }
                if (RefilledAway(item) || !Storage.RefillerWorks(item.Container))
                {
                    var back = BackHome(item, bot, out string why);
                    if (back == null) { return $"充好了但帶不回去：{why}"; }
                    return StartTrip(bot, item, new Plan { Exit = Exit.Back, To = back }, from, routine: true) ? null : "開始不了";
                }
                return "還在充";
            }
            var kind = Classify(item, out string verdict);
            if (kind == EmptyKind.Keep) { return verdict ?? "不是空罐"; }
            if (from == Source.Pocket)
            {
                bot = item.GetRootInventoryOwner() as Character;
                if (!Free(bot, null)) { return "帶著它的人在忙"; }
            }
            else
            {
                bot = PickBot(item, null);
                if (bot == null) { return "沒有空著的人"; }
            }
            plan = PlanFor(item, bot, from, kind);
            NoteNoScrap(item, kind, plan);
            if (plan.Exit == Exit.Storage)
            {
                pass.Count(Exit.Storage, 1);
                return "";
            }
            if (plan.Exit == Exit.None) { return plan.Why; }
            if (GateRefuses(bot, plan) is string gate) { return $"哨站：{gate}"; }
            return StartTrip(bot, item, plan, from, routine: true) ? null : "開始不了";
        }

        /// <summary>The round's line: what was found where, what was done, what stays and why (the most common reasons).</summary>
        private static void EndPass(double now)
        {
            var p = pass;
            pass = null;
            nextRun = now + Settings.Interval;
            int found = p.Pockets + p.Floors + p.Cabinets + p.Away;
            NotePass(p.Waiting, p.Rods, p.Left.Values.Sum());
            if (found == 0) { return; }
            int Done(Exit e) => p.Done.GetValueOrDefault(e);
            // 2.22.1 (stationtidy): docked at home, what waits in place for a shelf is the docked summary's, not every pass's line.
            bool quietWait = QuietWaiting;
            var shown = p.Left.Where(x => !(quietWait && x.Key.Contains(WaitWord))).ToList();
            if (quietWait && p.Done.Values.Sum() == 0 && shown.Count == 0) { return; }
            string left = shown.Count == 0 ? "" : $"｜沒動 {shown.Sum(x => x.Value)}：{string.Join("、", shown.OrderByDescending(x => x.Value).Take(4).Select(x => $"{x.Key} {x.Value}"))}";
            string extra = (Done(Exit.Cross) > 0 ? $"、跨處充 {Done(Exit.Cross)}" : "") + (Done(Exit.Back) > 0 ? $"、帶回 {Done(Exit.Back)}" : "") +
                (Done(Exit.Home) > 0 ? $"、收回櫃子 {Done(Exit.Home)}" : "") + (Done(Exit.Storage) > 0 ? $"、交給收納送去充 {Done(Exit.Storage)}" : "");
            DebugConsole.NewMessage($"[CWP 回收] 日常：口袋 {p.Pockets}、地上 {p.Floors}、櫃子 {p.Cabinets}{(p.Away > 0 ? $"、另一處架子上 {p.Away}" : "")} → " +
                $"充氣 {Done(Exit.Refill) + Done(Exit.Cross)}、回收 {Done(Exit.Recycle)}、拆 {Done(Exit.Scrap)}、空罐箱 {Done(Exit.Bin)}{extra}" +
                $"（第 {passes} 輪，{(now - p.Started) / 60:0.#} 分鐘）{left}", Color.LightBlue);
        }
    }
}
