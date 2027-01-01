// 2.26.0 (play 12-23): five bots were sent to one suit locker with one free place within three seconds, and seven carried something across
// the ship to a slot that was gone when they got there; vanilla then drops it. Every chooser asked only whether it fits now.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What is on its way to a cabinet: a place somebody carries something to is spoken for. Read from the bots' live carries
    /// (Executor.CarryOf: ours, a weapon's way back, and vanilla's tidying, whose attempt carries through a MoveItem too), so nothing is
    /// kept for a trip that is over.
    /// </summary>
    internal static partial class Storage
    {
        /// <summary>The bots' trips are read anew after this long (s), and at once when a trip of ours was added (Executor.Trips.Added).</summary>
        private const double ArrivalsEvery = 0.5;
        /// <summary>With every place spoken for, looked at again after this long (s): not a full cabinet, a moment's queue.</summary>
        internal const double PromisedWait = 15.0;
        /// <summary>The reason of <see cref="HomeReason"/> then.</summary>
        private const string PromisedWhy = "空位都有人要放了";

        /// <summary>One thing on its way to a cabinet and who brings it (null: a suit whose place is kept, <see cref="KeepSlot"/>).</summary>
        private readonly struct Arrival
        {
            public readonly Item Thing;
            public readonly Character By;

            public Arrival(Item thing, Character by)
            {
                Thing = thing;
                By = by;
            }
        }

        /// <summary>By cabinet (the lists are reused).</summary>
        private static Dictionary<Item, List<Arrival>> arrivals => Mine.arrivals;
        private static ref double arrivalsNext => ref Mine.arrivalsNext;
        /// <summary>How many trips had been added at the last look.</summary>
        private static ref int arrivalsTrips => ref Mine.arrivalsTrips;
        /// <summary>Suits taken out of their locker: the locker, and until when its place is kept.</summary>
        private static Dictionary<Item, (Item Locker, double Until)> keptSlots => Mine.keptSlots;
        /// <summary>Cabinets the last <see cref="Candidates"/> left out only because their places are spoken for.</summary>
        private static ref int spokenFor => ref Mine.spokenFor;

        /// <summary>Things with nowhere to go but places that are spoken for, and until when that answer stands.</summary>
        private static Dictionary<Item, double> promised => Mine.promised;

        /// <summary>
        /// The answer for this item less than <see cref="PromisedWait"/> ago was "nowhere", only because every place for it is spoken for.
        /// Tidying, the floor sweep and vanilla's tidying (FloorSweep.Skipping) ask again after that: with a suit's place kept for ten
        /// minutes, every idle bot would set out for the loose suits again and again.
        /// </summary>
        internal static bool RoomPromised(Item item) => promised.Count > 0 && item != null && promised.TryGetValue(item, out double until) && GameClock.Now < until;

        /// <summary><see cref="Home"/> answered: only spoken-for places (<paramref name="spoken"/>), or anything else.</summary>
        private static void NotePromised(Item item, bool spoken)
        {
            if (!spoken)
            {
                promised.Remove(item);
                return;
            }
            if (promised.Count > 256) { promised.Clear(); }
            promised[item] = GameClock.Now + PromisedWait;
        }

        /// <summary>
        /// The bots' live carries, read every <see cref="ArrivalsEvery"/>, and after each trip that was added: once a boarding is over all
        /// bots choose a cabinet for their rifle in one pass, each of them after the last one's trip was added.
        /// </summary>
        private static void SeeArrivals(double now)
        {
            if (arrivalsTrips != Executor.Trips.Added) { arrivalsNext = now; }
            if (!Cadence.Due(ref arrivalsNext, now, ArrivalsEvery)) { return; }
            arrivalsTrips = Executor.Trips.Added;
            foreach (var list in arrivals.Values) { list.Clear(); }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                foreach (var o in ai.ObjectiveManager.Objectives) { AddArrival(o, c); }
                for (var o = ai.ObjectiveManager.CurrentObjective; o != null; o = o.CurrentSubObjective) { AddArrival(o, c); }
            }
            if (keptSlots.Count == 0) { return; }
            foreach (var suit in keptSlots.Keys.Where(s => !StillKept(s, now)).ToList()) { keptSlots.Remove(suit); }
            foreach (var kept in keptSlots) { Arrives(kept.Value.Locker, kept.Key, null); }
        }

        /// <summary>One objective of the bot's, if it brings something somewhere (not into what somebody carries: a tank into a suit).</summary>
        private static void AddArrival(AIObjective o, Character bot)
        {
            var (thing, to) = Executor.CarryOf(o);
            if (thing == null || to == null || o.Abandon || thing.Removed || to.Item.GetRootInventoryOwner() is Character) { return; }
            Arrives(to.Item, thing, bot);
        }

        private static void Arrives(Item cabinet, Item thing, Character by)
        {
            if (!arrivals.TryGetValue(cabinet, out var list)) { arrivals[cabinet] = list = new List<Arrival>(); }
            foreach (var a in list) { if (a.Thing == thing) { return; } }
            list.Add(new Arrival(thing, by));
        }

        /// <summary>
        /// Vanilla was given this cabinet for the thing and makes its trip next (<see cref="FindContainerPrefix"/>): spoken for at once, for
        /// whoever is asked before the next look. A trip of ours needs no such word.
        /// </summary>
        private static void Promise(Item cabinet, Item thing, Character bot)
        {
            SeeArrivals(GameClock.Now);
            Arrives(cabinet, thing, bot);
        }

        /// <summary>
        /// A bot goes for this suit in its locker: the place stays the suit's until <paramref name="until"/>, or the loose suits would be
        /// hung up there while he wears his own, and his would have none (16 suits, 10 places). The same for a good round that changes
        /// places with a plain one off a full shelf (AmmoStock.Precious.cs).
        /// </summary>
        internal static void KeepSlot(Item locker, Item suit, double until)
        {
            if (locker == null || suit == null || !boxes.ContainsKey(locker)) { return; }
            if (keptSlots.Count > 64) { keptSlots.Clear(); }
            keptSlots[suit] = (locker, until);
        }

        /// <summary>The suit still wants its place: on one of the crew, alive, or lying about; not once it hangs in another cabinet at home.</summary>
        private static bool StillKept(Item suit, double now)
        {
            var (locker, until) = keptSlots[suit];
            if (now >= until || suit.Removed || locker.Removed) { return false; }
            if (suit.GetRootInventoryOwner() is Character wearer) { return !wearer.IsDead && Sides.IsCrew(wearer); }
            return suit.Container == null || suit.Container == locker || !boxes.ContainsKey(suit.Container);
        }

        /// <summary>
        /// The cabinet has a place for the thing beside what others are bringing: on a stack that isn't full, or more empty slots for it
        /// than arrivals that need one of them. What this bot brings itself, and the thing's own kept place, never count against it.
        /// </summary>
        private static bool Leaves(Box box, Item item, Character bot)
        {
            if (!arrivals.TryGetValue(box.Item, out var list) || list.Count == 0) { return true; }
            var container = box.Container;
            var inv = container.Inventory;
            int onStacks = 0, empty = 0, sample = -1;
            for (int i = 0; i < inv.slots.Length; i++)
            {
                var items = inv.slots[i].Items;
                if (items.Count > 0) { if (items[0]?.Prefab == item.Prefab) { onStacks += inv.HowManyCanBePut(item.Prefab, i, null); } }
                else if (container.CanBeContained(item, i))
                {
                    empty++;
                    sample = i;
                }
            }
            int needSlot = 0;
            foreach (var a in list)
            {
                if (a.Thing == item || (a.By != null && a.By == bot) || a.Thing.Removed || a.Thing.Container == box.Item) { continue; }
                // On the same stacks: as many fewer places there. Else a slot of its own, if it goes into one of those this thing needs.
                if (a.Thing.Prefab == item.Prefab && onStacks > 0) { onStacks -= StackOf(a.Thing); }
                else if (sample >= 0 && container.CanBeContained(a.Thing, sample) && !OnAStack(inv, a.Thing.Prefab)) { needSlot++; }
            }
            return onStacks > 0 || empty > needSlot;
        }

        /// <summary>A stack of the kind lies there with room for more.</summary>
        private static bool OnAStack(Inventory inv, ItemPrefab prefab)
        {
            for (int i = 0; i < inv.slots.Length; i++)
            {
                var items = inv.slots[i].Items;
                if (items.Count > 0 && items[0]?.Prefab == prefab && inv.HowManyCanBePut(prefab, i, null) > 0) { return true; }
            }
            return false;
        }

        /// <summary>The cabinet takes the thing now, and its place isn't spoken for (asked again right before a trip: it was chosen a while ago).</summary>
        internal static bool HasPlace(ItemContainer container, Item item, Character bot)
        {
            if (container?.Inventory == null || container.Item.Removed || InTransit(container.Item) ||
                !MayStoreOnCargo(container.Item, item) || !container.Inventory.CanBePut(item)) { return false; }
            SeeArrivals(GameClock.Now);
            return !boxes.TryGetValue(container.Item, out var box) || Leaves(box, item, bot);
        }

        /// <summary>
        /// The bot has the thing in hand and the cabinet can't take it any more (null: it can): its trip stops here, before vanilla
        /// arrives, fails and drops it.
        /// </summary>
        internal static string LostPlace(Item cabinet, Item item, Character bot)
        {
            if (cabinet == null || item == null || bot == null) { return null; }
            if (InTransit(cabinet)) { return "整箱搬運中"; }
            if (!MayStoreOnCargo(cabinet, item)) { return $"{cabinet.Name} 留給貨物，換別的地方"; }
            if (item.GetRootInventoryOwner() != bot) { return null; }
            return cabinet.Removed || cabinet.OwnInventory?.CanBePut(item) != true ? $"{cabinet.Name} 沒位子了，換別的地方" : null;
        }
    }
}
