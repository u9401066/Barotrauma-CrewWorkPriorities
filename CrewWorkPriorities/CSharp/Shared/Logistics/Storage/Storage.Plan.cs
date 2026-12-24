using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The storage plan: one main cabinet for each kind of stock (<see cref="StoreKind"/>) at each home place, chosen once
    /// and kept on the cabinet as a tag ("cwphome:&lt;kind&gt;", saved with the sub like the player-placed tag), so it holds
    /// across rounds and does not depend on where a bot stands. It is chosen again when that cabinet is gone, or the player
    /// picks another (cwp_storage home &lt;kind&gt; &lt;item id&gt;); 2.22.7 F1 (FIXPLAN-1218 S7-4, &lt;StockFixes mainrepick&gt;)
    /// also when it stays full or is main for too many kinds (Storage.Mains.cs), and a new one is chosen by free slots.
    /// </summary>
    internal static partial class Storage
    {
        private sealed class Plan
        {
            public HomePlace Place;
            public StoreKind Kind;
            public Zone Zone;
            /// <summary>The main cabinet (null: none takes this kind at this place).</summary>
            public Box Main;
            public string Why;
            /// <summary>Where overflow is measured from when there is no main cabinet: the zone's device, if any.</summary>
            public Vector2? Anchor;
            /// <summary>A plan without a main cabinet is tried again (with a new sample) after this.</summary>
            public double RetryAt;
        }

        private const double PlanRetry = 30.0;
        private static Dictionary<(HomePlace, StoreKind), Plan> plans => Mine.plans;
        private static Identifier[] homeTags;

        /// <summary>The tag a kind's main cabinet carries.</summary>
        private static Identifier HomeTag(StoreKind kind)
        {
            homeTags ??= KindIds.Select(id => $"cwphome:{id}".ToIdentifier()).ToArray();
            return homeTags[(int)kind];
        }

        /// <summary>
        /// The plan of a kind at a place: from the tag if a cabinet carries it; otherwise chosen now, with
        /// <paramref name="sample"/> (and the stock of that kind already at the place) telling what the cabinet must take.
        /// </summary>
        private static Plan PlanFor(HomePlace place, StoreKind kind, Item sample)
        {
            double now = GameClock.Now;
            if (plans.TryGetValue((place, kind), out var plan))
            {
                bool mainGone = plan.Main != null && (plan.Main.Item.Removed || !boxes.ContainsKey(plan.Main.Item));
                if (!mainGone && (plan.Main != null || now < plan.RetryAt || sample == null)) { return plan; }
            }
            plan = new Plan { Place = place, Kind = kind, Zone = KindZone(kind), RetryAt = now + PlanRetry };
            plan.Anchor = ZoneAnchor(place, plan.Zone);
            var tag = HomeTag(kind);
            var tagged = boxes.Values.Where(b => b.Place == place && !b.Mobile && b.Item.HasTag(tag))
                .OrderByDescending(b => AssignedFor(b, kind) == Assigned.ForThis).ThenBy(b => b.Item.ID).ToList();
            // 2.26.2: never aboard a small craft, unless the players chose it.
            tagged.RemoveAll(b => b.Craft && !PlayerHome(b.Item) && Untag(b.Item, tag));
            if (tagged.Count > 0)
            {
                plan.Main = tagged[0];
                plan.Why = "記在櫃子上";
                // Two cabinets with one kind's tag (a copied sub, an old override): the first keeps it. 2.25.0: players may set several.
                foreach (var extra in tagged.Skip(1))
                {
                    if (AssignedFor(extra, kind) == Assigned.ForThis) { continue; }
                    extra.Item.RemoveTag(tag);
                    Log.Line($"[CWP 收納] 主櫃：{KindName(kind)}（{HomeScope.PlaceName(place)}）有兩個，留 {Where(tagged[0])}，{Where(extra)} 不再是主櫃", Color.Orange);
                }
            }
            else if (sample != null)
            {
                plan.Main = ChooseMain(place, kind, plan.Zone, plan.Anchor, sample, out plan.Why);
                if (plan.Main != null)
                {
                    plan.Main.Item.AddTag(tag);
                    Log.Line($"[CWP 收納] 主櫃：{KindName(kind)}（{HomeScope.PlaceName(place)}）→ {Where(plan.Main)}（{plan.Why}）", Color.LightBlue);
                }
            }
            plans[(place, kind)] = plan;
            return plan;
        }

        /// <summary>Takes a main cabinet's tag off (true, for a filter).</summary>
        private static bool Untag(Item cabinet, Identifier tag)
        {
            cabinet.RemoveTag(tag);
            return true;
        }

        /// <summary>
        /// Choosing a kind's main cabinet: the cabinet labelled for it (vanilla's PreferredContainer of the stock there, in
        /// its zone first), else the biggest fixed cabinet in the kind's zone, else the general cabinet nearest the zone's
        /// device, else the biggest general (cargo or unzoned) cabinet. Never a crate; it must take the stock.
        /// </summary>
        private static Box ChooseMain(HomePlace place, StoreKind kind, Zone zone, Vector2? anchor, Item sample, out string why)
        {
            why = null;
            var samples = new List<Item> { sample };
            foreach (var box in boxes.Values)
            {
                if (box.Place != place || samples.Count >= 24) { continue; }
                foreach (var it in box.Container.Inventory.AllItems)
                {
                    if (samples.Count < 24 && KindOf(it.Prefab) == kind && samples.All(s => s.Prefab != it.Prefab)) { samples.Add(it); }
                }
            }
            // 2.25.0: never one the players set for other things; 2.27.0: nor one nobody touches.
            var takes = boxes.Values.Where(b => b.Place == place && !b.Mobile && !b.Craft && !b.Item.Removed && !Kept(b.Item) && AssignedFor(b, kind) != Assigned.ForOthers && samples.Any(s => Takes(b, s, zone))).ToList();
            if (takes.Count == 0) { return null; }
            int Votes(Box b) => samples.Count(s => s.IsContainerPreferred(b.Container, out bool defined, out bool secondary) && defined && !secondary);
            // 2.22.7 F1 (FIXPLAN-1218 S7-4, <StockFixes mainrepick>): a cabinet under its kind cap first, and the most usable
            // free slots instead of the biggest (a 6-slot cabinet full of seven kinds is no main); off: by size.
            bool repick = MainRepickOn;
            int UnderCap(Box b) => repick && MainKinds(b) < KindCap(b) ? 1 : 0;
            int Room(Box b) => repick ? FreeSlots(b, null) : b.Container.Capacity;
            var labelled = takes.Select(b => (Box: b, Votes: Votes(b))).Where(p => p.Votes > 0)
                .OrderByDescending(p => p.Box.Zone == zone).ThenByDescending(p => UnderCap(p.Box)).ThenByDescending(p => p.Votes).ThenByDescending(p => Reach(p.Box.Item, kind)).ThenByDescending(p => Room(p.Box))
                .ThenByDescending(p => p.Box.Container.Capacity).ThenByDescending(p => p.Box.Near).ThenBy(p => p.Box.Item.ID).ToList();
            if (labelled.Count > 0)
            {
                why = $"標籤：這類東西 {labelled[0].Votes} 種指定放這種櫃子";
                return labelled[0].Box;
            }
            var inZone = takes.Where(b => b.Zone == zone).OrderByDescending(UnderCap).ThenByDescending(b => Reach(b.Item, kind)).ThenByDescending(Room).ThenByDescending(b => b.Container.Capacity)
                .ThenByDescending(b => b.Near).ThenBy(b => b.Item.ID).FirstOrDefault();
            if (inZone != null)
            {
                why = repick ? $"{Name(zone)}空位最多的櫃子（空 {Room(inZone)}／{inZone.Container.Capacity} 格）" : $"{Name(zone)}最大的櫃子（{inZone.Container.Capacity} 格）";
                return inZone;
            }
            if (anchor is Vector2 at)
            {
                var near = takes.Where(b => b.Zone == Zone.None || b.Zone == Zone.Cargo || Fallback(zone, b.Zone))
                    .OrderByDescending(b => repick && UnderCap(b) == 1 && Room(b) > 0).ThenBy(b => Distance(b.Item.WorldPosition, at)).ThenBy(b => b.Item.ID).FirstOrDefault();
                if (near != null)
                {
                    why = $"{Name(zone)}沒有櫃子，離{Name(zone)}設備最近的一般櫃子";
                    return near;
                }
            }
            var general = takes.Where(b => b.Zone == Zone.None || b.Zone == Zone.Cargo)
                .OrderByDescending(UnderCap).ThenByDescending(Room).ThenByDescending(b => b.Container.Capacity).ThenBy(b => b.Item.ID).FirstOrDefault();
            if (general != null) { why = repick ? $"沒有{Name(zone)}，空位最多的一般櫃子（空 {Room(general)}／{general.Container.Capacity} 格）" : $"沒有{Name(zone)}，最大的一般櫃子（{general.Container.Capacity} 格）"; }
            return general;
        }

        /// <summary>
        /// The cabinet can hold this item at all (room not needed): its own rules allow it and, when the item's labels
        /// don't list it, it is a general cabinet (not a device or a labelled cabinet of another zone).
        /// </summary>
        private static bool Takes(Box box, Item item, Zone zone)
        {
            var c = box.Container;
            if (c == null || !TakesKind(c, item) || !c.CanBeContained(item) || !c.ShouldBeContained(item, out _)) { return false; }
            if (item.IsContainerPreferred(c, out bool defined, out _) || !defined || box.Item.HasTag(Tags.FallbackLocker)) { return true; }
            if (AssignedFor(box, KindOf(item.Prefab)) == Assigned.ForThis) { return true; }
            var (deviceZone, _) = DeviceZone(box.Item);
            return deviceZone == Zone.None || deviceZone == zone;
        }

        /// <summary>A zone's device (fabricator, reactor, medical cabinet...) at a place, else its named room; null if neither.</summary>
        private static Vector2? ZoneAnchor(HomePlace place, Zone zone)
        {
            var a = anchors.Where(x => x.Zone == zone && x.Hull != null && HomeScope.PlaceOf(x.Hull.Submarine) == place)
                .OrderByDescending(x => x.Rank == 2).ThenByDescending(x => x.Rank).FirstOrDefault();
            return a?.Pos;
        }

        /// <summary>
        /// How far apart two spots are for carrying things: across a deck counts three times (ladders, hatches), so the
        /// overflow of a cabinet is the one next to it on the same deck before the one right above.
        /// </summary>
        private static float Distance(Vector2 a, Vector2 b) => Math.Abs(a.X - b.X) + 3f * Math.Abs(a.Y - b.Y);

        private static string Where(Box box) => $"{box.Item.Name} @ {HullName(box.Item.CurrentHull)}";

        /// <summary>The player picks a kind's main cabinet (cwp_storage home &lt;kind&gt; &lt;item id&gt;), or lets it be chosen again ("auto").</summary>
        private static string SetHome(StoreKind kind, string target)
        {
            EnsureMap(GameClock.Now);
            var tag = HomeTag(kind);
            if (string.Equals(target, "auto", StringComparison.OrdinalIgnoreCase))
            {
                int cleared = 0;
                foreach (var box in boxes.Values.Where(b => b.Item.HasTag(tag)))
                {
                    box.Item.RemoveTag(tag);
                    // 2.22.1: no longer a player's choice (unless it is still the main cabinet of another kind they chose).
                    if (box.Item.HasTag(PlayerHomeTag) && !KindIds.Select((_, k) => HomeTag((StoreKind)k)).Any(box.Item.HasTag)) { Unmark(box.Item); }
                    cleared++;
                }
                foreach (var key in plans.Keys.Where(k => k.Item2 == kind).ToList()) { plans.Remove(key); }
                return $"[CWP] {KindName(kind)} 的主櫃已清除（{cleared} 個），下次有人收這類東西時重新選";
            }
            if (!ushort.TryParse(target, out ushort id) || Entity.FindEntityByID(id) is not Item item || !boxes.TryGetValue(item, out var chosen))
            {
                return $"[CWP] 找不到編號 {target} 的櫃子（cwp_storage 的清單有每個櫃子的編號；只能選船上或接上的自家哨站的櫃子）";
            }
            if (chosen.Mobile) { return $"[CWP] {chosen.Item.Name}#{id} 是貨箱，不能當主櫃"; }
            foreach (var box in boxes.Values.Where(b => b.Place == chosen.Place && b != chosen && b.Item.HasTag(tag)))
            {
                box.Item.RemoveTag(tag);
                // 2.25.0: with its last kind gone it is no player's choice any more.
                if (box.Item.HasTag(PlayerHomeTag) && MainKinds(box) == 0) { Unmark(box.Item); }
            }
            if (!item.HasTag(tag)) { item.AddTag(tag); }
            // 2.22.1: a player's main cabinet: the surplus never takes from it (Harbor), saved with the sub like the kind's tag.
            if (!item.HasTag(PlayerHomeTag)) { item.AddTag(PlayerHomeTag); }
            plans.Remove((chosen.Place, kind));
            LookAgain(GameClock.Now);
            Log.Line($"[CWP 收納] 主櫃：{KindName(kind)}（{HomeScope.PlaceName(chosen.Place)}）→ {Where(chosen)}（玩家指定）", Color.LightBlue);
            return $"[CWP] {KindName(kind)}（{HomeScope.PlaceName(chosen.Place)}）的主櫃改成 {Where(chosen)}";
        }
    }
}
