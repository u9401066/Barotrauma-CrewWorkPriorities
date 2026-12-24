// FIXPLAN-1218 S7-4 (2.22.7 F1, <StockFixes mainrepick>): a main cabinet is no longer kept for good. In the 12-18 rounds the
// station's 6-slot supplies cabinet was main for 7 kinds with 0 slots free while an empty medicine cabinet and toxin cabinet
// stood in the same room, and the sub's "other" main was a cabinet with 0 free. From the 30 s count (StepRoom): a main that
// has been full for MainFullFor, or is main for more kinds than its size allows (KindCap), gives one kind per count to a
// fixed cabinet of the same zone that takes that kind and has far more usable free slots (never over a main the players
// set with cwp_storage home, cwphomeset); ChooseMain prefers a cabinet under its kind cap and with the most free slots.
// 2.22.7 review (storage-2, storage-3): "full" is the main's own empty slots (not the crew's usable room: a refill shelf or
// cold box main is never "full", fire or radiation at it pauses the clock); a full main gives its kind only to a cabinet
// that holds all of the kind's stacks at the place with a slot to spare, never back to one it left this round, and at most
// once per RepickHold per (place, kind), so gathering doesn't carry the same stacks back and forth.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>S7-4: main cabinets re-chosen when full or over their kind cap.</summary>
    internal static partial class Storage
    {
        /// <summary>A main full this long (game seconds) gives a kind away.</summary>
        private const double MainFullFor = 300.0;
        /// <summary>The new main has at least this many usable free slots, and at least twice the old one's plus two.</summary>
        private const int RepickFree = 3;
        /// <summary>storage-2: a (place, kind) re-chosen because its main was full waits this long (game seconds) before the next.</summary>
        private const double RepickHold = 1800.0;

        /// <summary>Since when each (place, kind)'s main cabinet has had no free slot.</summary>
        private static Dictionary<(HomePlace, StoreKind), double> mainFullSince => Mine.mainFullSince;
        /// <summary>storage-2: each (place, kind)'s last re-choice this round: the cabinet it left and when.</summary>
        private static Dictionary<(HomePlace, StoreKind), (Item From, double At)> lastRepick => Mine.lastRepick;
        /// <summary>The round's re-choices.</summary>
        private static ref int mainsRepicked => ref Mine.mainsRepicked;
        /// <summary>2.22.7 review 2 (r2a-3): the last count's time, so a count in fire or radiation moves a full clock on by its gap (a pause).</summary>
        private static ref double mainsStepAt => ref Mine.mainsStepAt;

        /// <summary>&lt;StockFixes mainrepick&gt; with &lt;Storage enabled homes&gt;.</summary>
        internal static bool MainRepickOn => Fixes.StockMainRepick.On && Settings.Enabled && Settings.Homes;

        /// <summary>How many kinds a cabinet may be main for: one per four slots, at least one.</summary>
        private static int KindCap(Box box) => Math.Max(1, (box.Container?.Capacity ?? 0) / 4);

        /// <summary>How many kinds the cabinet is main for (its cwphome tags).</summary>
        private static int MainKinds(Box box)
        {
            int n = 0;
            for (int k = 0; k < KindIds.Length; k++)
            {
                if (box.Item.HasTag(HomeTag((StoreKind)k))) { n++; }
            }
            return n;
        }

        /// <summary>The cabinet's empty slots (0 when it is no usable general room: Storage.Capacity.Usable, or this bot may not open it).</summary>
        private static int FreeSlots(Box box, Character sample) => Usable(box) && (sample == null || box.Item.HasAccess(sample)) ? MainEmpty(box) : 0;

        /// <summary>
        /// storage-3: the main's own empty slots, whoever may use them (a burning or locked main isn't "full"). 2.26.0: those for
        /// ordinary things: with only slots for bags left it is full, and its kinds go to another. A weapon rack or a suit locker,
        /// which has no others, by all it has.
        /// </summary>
        private static int MainEmpty(Box box)
        {
            var inv = box.Container?.Inventory;
            if (inv == null) { return 0; }
            bool any = SingleUse(box.Container);
            int free = 0;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.GetItemAt(i) == null && (any || Ordinary(box.Container, i))) { free++; }
            }
            return free;
        }

        /// <summary>storage-3: fire or (for the sample bot) radiation at the cabinet: its full clock waits.</summary>
        private static bool MainInDanger(Box box, Character sample)
        {
            var hull = box.Item.CurrentHull;
            return hull == null || hull.FireSources.Count > 0 || (sample != null && Hazards.KeepsOut(sample, box.Item.WorldPosition, hull));
        }

        /// <summary>storage-2: the slots holding the kind in the place's cabinets and crates (the sale pile and decon bin left out).</summary>
        private static int StacksOf(HomePlace place, StoreKind kind, Box except)
        {
            int n = 0;
            foreach (var box in boxes.Values)
            {
                if (box == except || box.Place != place || box.Item.Removed || box.Container?.Inventory == null) { continue; }
                if (IsSalePile(box.Item) || DeconBins.IsBin(box.Item)) { continue; }
                n += StacksIn(box, kind);
            }
            return n;
        }

        /// <summary>storage-2: the slots holding the kind in one cabinet.</summary>
        private static int StacksIn(Box box, StoreKind kind)
        {
            var inv = box.Container?.Inventory;
            if (inv == null) { return 0; }
            int n = 0;
            for (int i = 0; i < inv.Capacity; i++)
            {
                var it = inv.GetItemAt(i);
                if (it?.Prefab != null && KindOf(it.Prefab) == kind) { n++; }
            }
            return n;
        }

        /// <summary>
        /// Once per count: every main cabinet that isn't the players' choice, full or over its kind cap; the first that a
        /// same-zone cabinet can take over gives that kind to it (one per count, so the crew sees each change).
        /// </summary>
        private static void StepMains(double now)
        {
            var sample = SampleBot();
            double gap = double.IsNaN(mainsStepAt) || now < mainsStepAt ? 0.0 : now - mainsStepAt;
            mainsStepAt = now;
            foreach (var main in boxes.Values)
            {
                if (main.Mobile || main.Item.Removed || main.Container?.Inventory == null || PlayerHome(main.Item)) { continue; }
                int kinds = MainKinds(main);
                if (kinds == 0) { continue; }
                // storage-3: its own empty slots; a refill shelf or cold box is never "full", fire or radiation pauses the clock.
                int free = MainEmpty(main);
                bool special = IsRefillerKind(main.Item, false) || IsRefillerKind(main.Item, true) || IsColdBox(main.Item);
                bool rawFull = free == 0 && !special;
                bool danger = rawFull && MainInDanger(main, sample);
                bool full = rawFull && !danger;
                bool over = kinds > KindCap(main);
                for (int k = 0; k < KindIds.Length; k++)
                {
                    var kind = (StoreKind)k;
                    if (!main.Item.HasTag(HomeTag(kind))) { continue; }
                    var key = (main.Place, kind);
                    if (!full && !over)
                    {
                        // 2.22.7 review 2 (r2a-3): fire or radiation at a main that is still full pauses its clock (the full
                        // time counted so far is kept, the time in danger isn't); only a free slot, a refill shelf or a cold box
                        // resets it.
                        if (!danger) { mainFullSince.Remove(key); }
                        else if (mainFullSince.TryGetValue(key, out var paused)) { mainFullSince[key] = Math.Min(now, paused + gap); }
                        continue;
                    }
                    double since = now;
                    if (full && !mainFullSince.TryGetValue(key, out since)) { mainFullSince[key] = since = now; }
                    if (!over && now - since < MainFullFor) { continue; }
                    // storage-2: one full re-choice per (place, kind) per RepickHold.
                    if (!over && lastRepick.TryGetValue(key, out var last) && now - last.At < RepickHold) { continue; }
                    if (TryRepick(main, kind, free, over, now - since, sample, now))
                    {
                        mainFullSince.Remove(key);
                        return;
                    }
                }
            }
        }

        /// <summary>
        /// Gives <paramref name="kind"/> from <paramref name="main"/> to the best same-zone cabinet that takes it (Plan.Takes with
        /// an item of the kind at that place), under its own kind cap, with at least RepickFree usable free slots and twice the
        /// old main's plus two; the most free first, then nearest the old main. False: none. storage-2: never the cabinet the
        /// kind left this round; for a full main the new one also holds every stack of the kind at the place with a slot spare.
        /// </summary>
        private static bool TryRepick(Box main, StoreKind kind, int free, bool over, double fullFor, Character sample, double now)
        {
            var item = SampleOf(main.Place, kind, main);
            if (item == null) { return false; }
            var zone = KindZone(kind);
            int needFree = Math.Max(RepickFree, 2 * free + 2);
            var key = (main.Place, kind);
            Item left = lastRepick.TryGetValue(key, out var last) ? last.From : null;
            int stacks = over ? 0 : StacksOf(main.Place, kind, null);
            Box best = null;
            int bestFree = 0;
            float bestDistance = float.MaxValue;
            foreach (var box in boxes.Values)
            {
                if (box == main || box.Mobile || box.Craft || box.Place != main.Place || box.Item.Removed || box.Container?.Inventory == null) { continue; }
                if (box.Zone != main.Zone && box.Zone != zone) { continue; }
                if (IsSalePile(box.Item) || DeconBins.IsBin(box.Item) || box.Item.HasTag(HomeTag(kind)) || MainKinds(box) >= KindCap(box)) { continue; }
                if (box.Item == left || AssignedFor(box, kind) == Assigned.ForOthers || !Takes(box, item, zone)) { continue; }
                int room = FreeSlots(box, sample);
                if (room < needFree) { continue; }
                // storage-2: gathering brings every stack of the kind here; the new main must not be full again at once.
                if (!over && room < stacks - StacksIn(box, kind) + 1) { continue; }
                float distance = Distance(box.Item.WorldPosition, main.Item.WorldPosition);
                if (room < bestFree || (room == bestFree && distance >= bestDistance)) { continue; }
                best = box;
                bestFree = room;
                bestDistance = distance;
            }
            if (best == null) { return false; }
            var tag = HomeTag(kind);
            main.Item.RemoveTag(tag);
            best.Item.AddTag(tag);
            plans.Remove((main.Place, kind));
            lastRepick[key] = (main.Item, now);
            mainsRepicked++;
            string why = over ? $"舊的是 {MainKinds(main) + 1} 類的主櫃，只放得下 {KindCap(main)} 類" : $"舊的滿了 {fullFor / 60:0} 分鐘";
            Log.Key(LogArea.Logistics, $"[CWP 收納] 主櫃換了：{KindName(kind)}（{HomeScope.PlaceName(main.Place)}）{Where(main)} → {Where(best)}（{why}，新的空 {bestFree} 格；cwp_storage home 可以自己指定）", Color.LightBlue);
            return true;
        }

        /// <summary>An item of the kind at the place: in the old main first, then any home cabinet there (null: none stored).</summary>
        private static Item SampleOf(HomePlace place, StoreKind kind, Box main)
        {
            foreach (var it in main.Container.Inventory.AllItems)
            {
                if (KindOf(it.Prefab) == kind) { return it; }
            }
            foreach (var box in boxes.Values)
            {
                if (box.Place != place || box.Container?.Inventory == null) { continue; }
                foreach (var it in box.Container.Inventory.AllItems)
                {
                    if (KindOf(it.Prefab) == kind) { return it; }
                }
            }
            return null;
        }

        /// <summary>The round line's part: main cabinets re-chosen; "" when none.</summary>
        private static string MainsRound() => mainsRepicked > 0 ? $"；換主櫃 {mainsRepicked}" : "";
    }
}
