// FIXPLAN-1218 S7-1 (2.22.7 F1, <StockFixes noplace>): "nowhere to put this kind here" as one crew-wide memory. In the 12-18
// rounds every bot asked again for the same full cabinets (374 "沒有地方收" lines in round 1, vanilla's cleanup walking to
// the same items over and over), because only the floor sweep (3 min) and tidying (10 min) kept a wait of their own, and
// vanilla's cleanup filter read only the sweep's. Here HomeFor's null answer writes the memory when its cause is a fact about
// the place (no cabinet, none takes the kind, all full, all in fire or radiation); tidying, the floor sweep, vanilla's
// cleanup filter (FloorSweep.Skipping) and FindContainerPrefix read it. It is cleared when something of the kind is put into
// a home cabinet of that place (the put observer, Storage.PlayerPutPostfix) and, for "full", when one of the cabinets that
// take the kind has room for it again (the 30 s count; a take is seen too) or the place's cabinets change in number; every
// entry also ends on its own. (2.22.7 review, storage-1: the whole place's room grew with any take anywhere, so a "full"
// entry rarely outlived one count.)
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>S7-1: the shared "nowhere to put it" memory, its causes and counts, and its live self-check.</summary>
    internal static partial class Storage
    {
        /// <summary>One remembered "nowhere": why, when written, until when, an item it was asked for, the cabinets that take it.</summary>
        private struct NoPlaceEntry
        {
            public NoPlaceCause Cause;
            public double At, Until;
            public Item Sample;
            /// <summary>"Full" only: the place's fixed cabinets that take the kind (CauseOf's fitting set; all full when written).</summary>
            public Item[] Fits;
        }

        /// <summary>The memory by (kind, home place).</summary>
        private static Dictionary<(ItemPrefab, HomePlace), NoPlaceEntry> noPlaceMemory => Mine.noPlaceMemory;
        /// <summary>The cause of the last null answer per item (None: it had a home).</summary>
        private static Dictionary<Item, NoPlaceCause> lastCause => Mine.lastCause;
        /// <summary>A cause counted for (kind, place) within the last minute (the round's counts are per kind and minute, not per ask).</summary>
        private static Dictionary<(ItemPrefab, HomePlace, NoPlaceCause), double> causeCounted => Mine.causeCounted;
        /// <summary>The round's counts by cause (index = NoPlaceCause).</summary>
        private static int[] causeCounts => Mine.causeCounts;
        /// <summary>The keys the step drops (reused).</summary>
        private static List<(ItemPrefab, HomePlace)> noPlaceDrop => Mine.noPlaceDrop;
        /// <summary>The round's memory: entries written, cleared by a put, cleared by room, vanilla's searches answered from it.</summary>
        private static ref int remembered => ref Mine.remembered;
        private static ref int forgotByPut => ref Mine.forgotByPut;
        private static ref int forgotByRoom => ref Mine.forgotByRoom;
        private static ref int answeredFromMemory => ref Mine.answeredFromMemory;

        private const double NoFitHold = 1200.0;
        private const double FullHold = 600.0;
        private const double FireHold = 60.0;
        private const double CauseCountHold = 60.0;
        /// <summary>A trip stopped far from its cabinet got closer by at least this (pixels): it was on its way, not lost.</summary>
        private const float CloserBy = 100f;

        /// <summary>The shared memory is on: &lt;StockFixes noplace&gt; with &lt;Storage enabled homes&gt;.</summary>
        internal static bool NoPlaceOn => Fixes.StockNoPlace.On && Settings.Enabled && Settings.Homes;

        /// <summary>The cause of HomeFor's last null answer for the item (None: it had a home, or was not asked).</summary>
        internal static NoPlaceCause LastCause(Item item) => item != null && lastCause.TryGetValue(item, out var c) ? c : NoPlaceCause.None;

        private static void NoteCause(Item item, NoPlaceCause cause)
        {
            if (cause == NoPlaceCause.None) { lastCause.Remove(item); return; }
            if (lastCause.Count > 512) { lastCause.Clear(); }
            lastCause[item] = cause;
        }

        /// <summary>A fact about the place (any bot would find the same): written into the memory.</summary>
        private static bool Shared(NoPlaceCause c) => c is NoPlaceCause.NoCabinet or NoPlaceCause.NoFit or NoPlaceCause.Full or NoPlaceCause.Fire or NoPlaceCause.LockedAll;

        /// <summary>
        /// Why no cabinet of <paramref name="place"/> takes <paramref name="item"/> for <paramref name="bot"/>: no cabinet at all;
        /// none that takes this kind (its rules or labels, Plan.Takes); all of those full; else the cause most of those with
        /// room share: fire or radiation, no access (locked, not to be touched), no way there for this bot, or another rule.
        /// </summary>
        private static NoPlaceCause CauseOf(Item item, Character bot, HomePlace place)
        {
            if (item?.Prefab == null || bot == null) { return NoPlaceCause.None; }
            var zone = KindZone(KindOf(item.Prefab));
            var here = item.Container != null && boxes.TryGetValue(item.Container, out var lying) ? lying : null;
            int any = 0, fit = 0, fire = 0, locked = 0, far = 0, other = 0;
            foreach (var box in boxes.Values)
            {
                if (box.Place != place || box.Mobile || box.Item.Removed || box.Container?.Inventory == null) { continue; }
                if (IsSalePile(box.Item) || DeconBins.IsBin(box.Item)) { continue; }
                any++;
                if (!Takes(box, item, zone)) { continue; }
                fit++;
                if (box != here && !HasRoom(box.Container, item)) { continue; }
                var hull = box.Item.CurrentHull;
                if (hull == null || hull.FireSources.Count > 0 || FireSafety.InDanger(box.Item.WorldPosition, FireSafety.Settings.Standoff, hull) ||
                    Hazards.KeepsOut(bot, box.Item.WorldPosition, hull)) { fire++; }
                else if (!box.Item.HasAccess(bot)) { locked++; }
                else if (Unreachable(bot, box.Item)) { far++; }
                else { other++; }
            }
            if (any == 0) { return NoPlaceCause.NoCabinet; }
            if (fit == 0) { return NoPlaceCause.NoFit; }
            if (fire + locked + far + other == 0) { return NoPlaceCause.Full; }
            // 2.22.7 review (storage-4): Fire (written for the whole crew) only when every cabinet with room is in fire or
            // radiation; a mix names this bot's own cause (locked, no way, another rule), which the memory keeps out.
            if (locked + far + other == 0) { return NoPlaceCause.Fire; }
            int own = Math.Max(locked, Math.Max(far, other));
            return locked == own ? LockedForAll(item, place) : far == own ? NoPlaceCause.Unreachable : NoPlaceCause.Other;
        }

        /// <summary>
        /// storage-1: the place's fixed cabinets that take <paramref name="sample"/>'s kind (CauseOf's fitting set, the sale pile
        /// and the decon bin left out). A "full" entry is dropped when one of these has room again.
        /// </summary>
        private static Item[] FitsOf(Item sample, HomePlace place)
        {
            var zone = KindZone(KindOf(sample.Prefab));
            var fits = new List<Item>();
            foreach (var box in boxes.Values)
            {
                if (box.Place != place || box.Mobile || box.Item.Removed || box.Container?.Inventory == null) { continue; }
                if (IsSalePile(box.Item) || DeconBins.IsBin(box.Item)) { continue; }
                if (Takes(box, sample, zone)) { fits.Add(box.Item); }
            }
            return fits.ToArray();
        }

        /// <summary>One of the entry's cabinets has room for its kind now (the sample, or the kind once it is gone).</summary>
        private static bool HasRoomFor(in NoPlaceEntry e, ItemPrefab prefab, Item cabinet) =>
            cabinet != null && !cabinet.Removed && boxes.TryGetValue(cabinet, out var box) && box.Container?.Inventory is ItemInventory inv &&
            (e.Sample != null && !e.Sample.Removed ? inv.CanBePut(e.Sample) : inv.CanProbablyBePut(prefab));

        /// <summary>
        /// storage-1: a cabinet that takes the entry's kind has room for it again (the sample, or the kind once it is gone).
        /// 2.22.7 review 2 (r2a-2): or a crate of <paramref name="place"/> that already holds the kind has room, as Candidates'
        /// last overflow (tier 6) would offer it (never one vanilla's cleanup empties, with &lt;HomeFixes cleanupcrates&gt;).
        /// </summary>
        private static bool KindHasRoom(in NoPlaceEntry e, ItemPrefab prefab, HomePlace place)
        {
            if (e.Fits == null) { return false; }
            bool alive = e.Sample != null && !e.Sample.Removed;
            foreach (var cabinet in e.Fits)
            {
                if (HasRoomFor(e, prefab, cabinet)) { return true; }
            }
            foreach (var box in boxes.Values)
            {
                if (!box.Mobile || box.Place != place || box.Item.Removed || box.Container?.Inventory == null) { continue; }
                if (Fixes.CleanupCrates.On && box.Item.HasTag(Tags.AllowCleanup)) { continue; }
                var inv = box.Container.Inventory;
                if (!inv.AllItems.Any(i => i.Prefab == prefab)) { continue; }
                if (alive ? inv.CanBePut(e.Sample) && box.Container.ShouldBeContained(e.Sample, out _) : inv.CanProbablyBePut(prefab)) { return true; }
            }
            return false;
        }

        /// <summary>The cause in words for HomeReason ("船上能放它的櫃子都滿了" ...).</summary>
        private static string CauseWords(NoPlaceCause cause, string place, Character bot) => cause switch
        {
            NoPlaceCause.NoCabinet => $"{place}沒有櫃子（或現在不算家）",
            NoPlaceCause.NoFit => $"{place}沒有櫃子放得下這種東西（標籤不收）",
            NoPlaceCause.Full => $"{place}能放它的櫃子都滿了",
            NoPlaceCause.Locked => $"{place}有空位的櫃子 {bot?.Name} 打不開（上鎖或不能碰）",
            NoPlaceCause.LockedAll => $"{place}有空位的櫃子沒有一個 bot 打得開（上鎖或不能碰）",
            NoPlaceCause.Unreachable => $"{place}有空位的櫃子 {bot?.Name} 走不到",
            NoPlaceCause.Fire => $"{place}有空位的櫃子在火場或輻射範圍",
            _ => $"{place}有空位的櫃子這次不能用（別人在用、歸屬或搜尋規則）"
        };

        /// <summary>The short word of a cause (counts, the memory's lines).</summary>
        private static string CauseShort(NoPlaceCause cause) => cause switch
        {
            NoPlaceCause.NoCabinet => "沒有櫃子",
            NoPlaceCause.NoFit => "標籤不收",
            NoPlaceCause.Full => "滿",
            NoPlaceCause.Locked => "上鎖",
            NoPlaceCause.LockedAll => "沒人打得開",
            NoPlaceCause.Unreachable => "走不到",
            NoPlaceCause.Fire => "火場",
            NoPlaceCause.Other => "其他",
            _ => ""
        };

        /// <summary>
        /// HomeFor answered null: the causes counted (per kind, place and minute), and with the memory on and every tried
        /// place's cause shared, the memory written for each of them. Never for what lies in a home cabinet already, a spent
        /// tank or cell (a shelf may free up), or what must be kept cold (its own path).
        /// </summary>
        private static void RememberNoPlace(Item item, HomePlace[] places, NoPlaceCause first, NoPlaceCause second)
        {
            var prefab = item?.Prefab;
            if (prefab == null || places.Length == 0) { return; }
            double now = GameClock.Now;
            CountCause(prefab, places[0], first, now);
            if (places.Length > 1) { CountCause(prefab, places[1], second, now); }
            if (!NoPlaceOn || places[0] == HomePlace.Away || !Rememberable(item) || !Shared(first) || (places.Length > 1 && !Shared(second))) { return; }
            if (noPlaceMemory.Count >= 256) { noPlaceMemory.Clear(); }
            WriteNoPlace(prefab, places[0], first, item, now);
            if (places.Length > 1) { WriteNoPlace(prefab, places[1], second, item, now); }
        }

        private static bool Rememberable(Item item) =>
            !(item.Container != null && boxes.ContainsKey(item.Container)) && !NeedsRefill(item, out _) && !(Fixes.ColdStore.On && NeedsCold(item.Prefab));

        private static void CountCause(ItemPrefab prefab, HomePlace place, NoPlaceCause cause, double now)
        {
            if (cause == NoPlaceCause.None) { return; }
            var key = (prefab, place, cause);
            if (causeCounted.TryGetValue(key, out double at) && now - at < CauseCountHold) { return; }
            if (causeCounted.Count > 512) { causeCounted.Clear(); }
            causeCounted[key] = now;
            causeCounts[(int)cause]++;
        }

        private static void WriteNoPlace(ItemPrefab prefab, HomePlace place, NoPlaceCause cause, Item sample, double now)
        {
            double hold = cause == NoPlaceCause.Fire ? FireHold : cause is NoPlaceCause.Full or NoPlaceCause.LockedAll ? FullHold : NoFitHold;
            var key = (prefab, place);
            bool fresh = !noPlaceMemory.TryGetValue(key, out var old) || now >= old.Until;
            noPlaceMemory[key] = new NoPlaceEntry { Cause = cause, At = now, Until = now + hold, Sample = sample, Fits = cause is NoPlaceCause.Full or NoPlaceCause.LockedAll ? FitsOf(sample, place) : null };
            if (!fresh) { return; }
            remembered++;
            if (cause == NoPlaceCause.LockedAll) { SayLocked(sample, place, hold); }
            Log.Detail(LogArea.Logistics, $"[CWP 收納] 記住：{HomeScope.PlaceName(place)}沒地方放 {prefab.Name}（{CauseShort(cause)}）→ 大家先不收這種東西，" +
                $"直到有人放進同種東西{(cause == NoPlaceCause.Full ? "、空出位置" : "")}或 {hold / 60:0} 分鐘後", Color.LightBlue);
        }

        /// <summary>
        /// The memory says this item has nowhere to go at every place HomeFor would try (with &lt;StockFixes noplace&gt;; false
        /// for what lies in a home cabinet, a spent tank or cell, a cold item, or with nothing remembered). No allocation.
        /// </summary>
        internal static bool KnownNoPlace(Item item)
        {
            if (noPlaceMemory.Count == 0 || item?.Prefab == null || !NoPlaceOn || !Rememberable(item)) { return false; }
            double now = GameClock.Now;
            var places = PlacesOf(item, null, HomeScope.Origin(item, quiet: true));
            foreach (var place in places)
            {
                if (!noPlaceMemory.TryGetValue((item.Prefab, place), out var e) || now >= e.Until) { return false; }
            }
            return true;
        }

        /// <summary>
        /// The put observer (Ownership.PutPostfix → PlayerPutPostfix, any put into a container): something of the kind went into
        /// a home cabinet, so that place has room for it again: its memory entry is cleared.
        /// </summary>
        private static void NoPlacePut(Barotrauma.ItemInventory inventory, Item item)
        {
            if (noPlaceMemory.Count == 0 || item?.Prefab == null) { return; }
            var container = inventory?.Container?.Item;
            if (container == null || !boxes.TryGetValue(container.RootContainer ?? container, out var box)) { return; }
            if (!noPlaceMemory.Remove((item.Prefab, box.Place))) { return; }
            forgotByPut++;
            Log.Detail(LogArea.Logistics, $"[CWP 收納] 忘掉：{HomeScope.PlaceName(box.Place)}的 {item.Prefab.Name} 又有地方放了（有人放進 {container.Name}）", Color.LightBlue);
        }

        /// <summary>
        /// From the 30 s count (StepRoom, <paramref name="now"/>): expired entries dropped; a "full" entry dropped when a cabinet
        /// that takes its kind has room for it again (storage-1: not the whole place's room, which any take anywhere raised).
        /// </summary>
        private static void StepNoPlace(double now)
        {
            noPlaceDrop.Clear();
            foreach (var pair in noPlaceMemory)
            {
                var e = pair.Value;
                bool grew = now < e.Until && RoomAgain(e, pair.Key.Item1, pair.Key.Item2);
                if (now >= e.Until || grew) { noPlaceDrop.Add(pair.Key); }
                if (grew) { forgotByRoom++; }
            }
            foreach (var key in noPlaceDrop) { noPlaceMemory.Remove(key); }
        }

        /// <summary>What the entry remembers is over: a full place has room again, a locked one opens.</summary>
        private static bool RoomAgain(in NoPlaceEntry e, ItemPrefab prefab, HomePlace place) =>
            e.Cause == NoPlaceCause.Full ? KindHasRoom(e, prefab, place) : e.Cause == NoPlaceCause.LockedAll && OpenedAgain(e, prefab);

        /// <summary>
        /// S7-1: a trip that stopped far from its cabinet means "no way there" only when the bot got no closer than
        /// <paramref name="startGap"/> (how far the cabinet was when it set off); with &lt;StockFixes noplace&gt; off, always.
        /// </summary>
        internal static bool GotNoCloser(Character bot, Item cabinet, float startGap) =>
            !Fixes.StockNoPlace.On || startGap <= 0f || bot == null || cabinet == null ||
            Vector2.Distance(bot.WorldPosition, cabinet.WorldPosition) > startGap - CloserBy;

        /// <summary>
        /// S7-1/S7-5: a [CWP 收納]/[CWP 地板] "nowhere to put it" line of tidying or the floor sweep: printed the first time
        /// this round for the kind (B6, &lt;StockFixes storage&gt;), then the journal only; storage off: printed (2.22.6).
        /// </summary>
        internal static void NoteNoPlace(string text, Item item)
        {
            if (!RoomOn)
            {
                Log.Key(LogArea.Logistics, text, Color.Orange);
                return;
            }
            Note(text, Color.Orange, change: item?.Prefab != null && NewHomeless(item));
        }

        /// <summary>The round line's part: the "nowhere" causes counted and the memory's work; "" when none.</summary>
        private static string NoPlaceRound()
        {
            if (!Fixes.StockNoPlace.On) { return ""; }
            int total = 0;
            foreach (int n in causeCounts) { total += n; }
            if (total == 0) { return ""; }
            var parts = new List<string>();
            for (int i = 1; i < causeCounts.Length; i++)
            {
                if (causeCounts[i] > 0) { parts.Add($"{CauseShort((NoPlaceCause)i)} {causeCounts[i]}"); }
            }
            string memory = NoPlaceOn || remembered > 0 ? $"（記住 {remembered}、放進後忘掉 {forgotByPut}、空出位置忘掉 {forgotByRoom}、原版找櫃子照記憶答 {answeredFromMemory}）" : "";
            return $"；沒地方放 {string.Join("、", parts)}{memory}";
        }

        /// <summary>
        /// The live check (cwp_board check, 物流): the memory against a fresh search. A remembered kind (written more than one
        /// count ago, still held) that a bot at home could put away now, at the same place, by HomeFor's own search with the
        /// memory left out, is a stale memory: the put or room trigger missed it. Not while the place's room has grown since the
        /// entry (the next 30 s count drops it: pending, not missed).
        /// </summary>
        internal static void SelfCheck(Action<string, bool, string> check)
        {
            if (!NoPlaceOn || !Config.IsAuthority || noPlaceMemory.Count == 0) { return; }
            var bot = SampleBot();
            if (bot == null) { return; }
            double now = GameClock.Now;
            int looked = 0;
            var stale = new List<string>();
            foreach (var pair in noPlaceMemory)
            {
                var e = pair.Value;
                // Fire ends by time only (60 s); a sample that moved into a cabinet or went bad is no longer the question.
                if (e.Cause == NoPlaceCause.Fire || now >= e.Until || now - e.At < RoomEvery + 5.0 || e.Sample == null || e.Sample.Removed ||
                    e.Sample.Prefab != pair.Key.Item1 || !Rememberable(e.Sample)) { continue; }
                looked++;
                if (RoomAgain(e, pair.Key.Item1, pair.Key.Item2)) { continue; }
                var list = Candidates(e.Sample, bot, pair.Key.Item2, HomeScope.Origin(e.Sample, quiet: true), null, null);
                if (list.Count > 0) { stale.Add($"{pair.Key.Item1.Name}（{HomeScope.PlaceName(pair.Key.Item2)}，記住的是{CauseShort(e.Cause)}，現在 {Where(Best(list).Box)} 收得下）"); }
            }
            if (looked == 0) { return; }
            check("收納：沒地方放的記憶和現在的搜尋一致（放進或空出位置就忘掉）", stale.Count == 0,
                $"看了 {looked} 種；{(stale.Count == 0 ? "都一致" : string.Join("、", stale.GetRange(0, Math.Min(4, stale.Count))))}");
        }

        /// <summary>The fixed cabinets per home place at the last map build (index = HomePlace).</summary>
        private static int[] placeBoxes => Mine.placeBoxes;
        /// <summary>The count under way (reused).</summary>
        private static int[] placeBoxesNow => Mine.placeBoxesNow;

        /// <summary>
        /// The map was built again (Storage.Map): a place whose cabinets changed in number (our station joined or left, a
        /// cabinet built or gone) drops its "no cabinet", "none takes it" and "full" entries (storage-1: a new cabinet may take
        /// the kind).
        /// </summary>
        private static void NoPlaceMapBuilt()
        {
            var now = placeBoxesNow;
            Array.Clear(now, 0, now.Length);
            foreach (var box in boxes.Values)
            {
                if (!box.Mobile) { now[(int)box.Place]++; }
            }
            for (int p = 0; p < placeBoxes.Length; p++)
            {
                if (now[p] == placeBoxes[p]) { continue; }
                placeBoxes[p] = now[p];
                noPlaceDrop.Clear();
                foreach (var pair in noPlaceMemory)
                {
                    if ((int)pair.Key.Item2 == p && pair.Value.Cause is NoPlaceCause.NoCabinet or NoPlaceCause.NoFit or NoPlaceCause.Full or NoPlaceCause.LockedAll) { noPlaceDrop.Add(pair.Key); }
                }
                foreach (var key in noPlaceDrop) { noPlaceMemory.Remove(key); }
            }
        }

        /// <summary>Round start (Storage.Reset): the memory, causes and counts start again.</summary>
        private static void ResetNoPlace()
        {
            noPlaceMemory.Clear();
            ResetAccess();
            lastCause.Clear();
            causeCounted.Clear();
            Array.Clear(causeCounts, 0, causeCounts.Length);
            Array.Clear(placeBoxes, 0, placeBoxes.Length);
            remembered = forgotByPut = forgotByRoom = answeredFromMemory = 0;
        }
    }
}
