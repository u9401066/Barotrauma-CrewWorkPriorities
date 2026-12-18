// FIXPLAN-1218 S7-4 (2.22.7 F1, <StockFixes mainrepick>): a main cabinet is no longer kept for good. In the 12-18 rounds the
// station's 6-slot supplies cabinet was main for 7 kinds with 0 slots free while an empty medicine cabinet and toxin cabinet
// stood in the same room, and the sub's "other" main was a cabinet with 0 free. From the 30 s count (StepRoom): a main that
// has been full for MainFullFor, or is main for more kinds than its size allows (KindCap), gives one kind per count to a
// fixed cabinet of the same zone that takes that kind and has far more usable free slots (never over a main the players
// set with cwp_storage home, cwphomeset); ChooseMain prefers a cabinet under its kind cap and with the most free slots.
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

        /// <summary>Since when each (place, kind)'s main cabinet has had no free slot.</summary>
        private static readonly Dictionary<(HomePlace, StoreKind), double> mainFullSince = new Dictionary<(HomePlace, StoreKind), double>();
        /// <summary>The round's re-choices.</summary>
        private static int mainsRepicked;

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

        /// <summary>The cabinet's empty slots (0 when it is no usable general room: Storage.Capacity.Usable).</summary>
        private static int FreeSlots(Box box, Character sample)
        {
            var inv = box.Container?.Inventory;
            if (inv == null || !Usable(box, sample)) { return 0; }
            int free = 0;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.GetItemAt(i) == null) { free++; }
            }
            return free;
        }

        /// <summary>
        /// Once per count: every main cabinet that isn't the players' choice, full or over its kind cap; the first that a
        /// same-zone cabinet can take over gives that kind to it (one per count, so the crew sees each change).
        /// </summary>
        private static void StepMains(double now)
        {
            var sample = SampleBot();
            foreach (var main in boxes.Values)
            {
                if (main.Mobile || main.Item.Removed || main.Container?.Inventory == null || PlayerHome(main.Item)) { continue; }
                int kinds = MainKinds(main);
                if (kinds == 0) { continue; }
                int free = FreeSlots(main, sample);
                bool over = kinds > KindCap(main);
                for (int k = 0; k < KindIds.Length; k++)
                {
                    var kind = (StoreKind)k;
                    if (!main.Item.HasTag(HomeTag(kind))) { continue; }
                    var key = (main.Place, kind);
                    if (free > 0 && !over)
                    {
                        mainFullSince.Remove(key);
                        continue;
                    }
                    double since = now;
                    if (free == 0 && !mainFullSince.TryGetValue(key, out since)) { mainFullSince[key] = since = now; }
                    if (!over && now - since < MainFullFor) { continue; }
                    if (TryRepick(main, kind, free, over, now - since, sample))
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
        /// old main's plus two; the most free first, then nearest the old main. False: none.
        /// </summary>
        private static bool TryRepick(Box main, StoreKind kind, int free, bool over, double fullFor, Character sample)
        {
            var item = SampleOf(main.Place, kind, main);
            if (item == null) { return false; }
            var zone = KindZone(kind);
            int needFree = Math.Max(RepickFree, 2 * free + 2);
            Box best = null;
            int bestFree = 0;
            float bestDistance = float.MaxValue;
            foreach (var box in boxes.Values)
            {
                if (box == main || box.Mobile || box.Place != main.Place || box.Item.Removed || box.Container?.Inventory == null) { continue; }
                if (box.Zone != main.Zone && box.Zone != zone) { continue; }
                if (IsSalePile(box.Item) || DeconBins.IsBin(box.Item) || box.Item.HasTag(HomeTag(kind)) || MainKinds(box) >= KindCap(box)) { continue; }
                if (!Takes(box, item, zone)) { continue; }
                int room = FreeSlots(box, sample);
                if (room < needFree) { continue; }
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

        /// <summary>Round start (Storage.Reset).</summary>
        private static void ResetMains()
        {
            mainFullSince.Clear();
            mainsRepicked = 0;
        }
    }
}
