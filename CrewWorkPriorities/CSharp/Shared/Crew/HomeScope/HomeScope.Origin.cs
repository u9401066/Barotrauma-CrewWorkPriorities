using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Where an item came from (the data; the patch that records it is the ownership boundary's, in Logistics). The record
    /// lives on the item and is sticky: it survives drops, hand-offs and vanilla's unequip drops, and only a store into
    /// its own place, a player's move, using it up or its removal clears it. Records are kept for the round; 2.21.0 g5: a
    /// thing lying in the other home place when the sub undocks keeps its record in a saved item tag
    /// (<see cref="PersistOrigins"/>, &lt;Empties origintags&gt;), turned back into the record when the station is found in a
    /// later round (<see cref="RestoreOrigins"/>), so it goes home on the next visit (2.20.7 lost it at the round's end).
    /// </summary>
    internal static partial class HomeScope
    {
        private static Dictionary<Item, HomePlace> origins => Mine.origins;
        /// <summary>"No record" was logged this round (once is enough to know the record point missed a move).</summary>
        private static ref bool unrecordedSaid => ref Mine.unrecordedSaid;
        /// <summary>The saved tag of a station thing lying in the sub (Item.Tags are saved with the item).</summary>
        internal static readonly Identifier StationTag = "cwporigin_station".ToIdentifier();
        /// <summary>The saved tag of a sub thing lying in the station.</summary>
        internal static readonly Identifier SubTag = "cwporigin_sub".ToIdentifier();
        /// <summary>The sub undocked from the station this round: while it is away, a new record of a lent thing is tagged at once.</summary>
        private static ref bool undockedThisRound => ref Mine.undockedThisRound;
        /// <summary>The radio said this departure's "things on the wrong side" line (once per departure).</summary>
        private static ref bool lentSaid => ref Mine.lentSaid;

        /// <summary>The sub undocked from our station this round (the smoke check asks whether the tags are written).</summary>
        internal static bool UndockedThisRound => undockedThisRound;

        /// <summary>2.22.7 cold-3 (&lt;HomeFixes endtags&gt;): this round ended docked and its tags were written (the end's live check asks).</summary>
        internal static bool EndTagged { get => Mine.EndTagged; private set => Mine.EndTagged = value; }

        /// <summary>
        /// Records where <paramref name="item"/> came from (it keeps this until <see cref="Forget"/>); a saved tag of the
        /// other place no longer holds and goes.
        /// </summary>
        internal static void Record(Item item, HomePlace place)
        {
            if (item == null || item.Removed) { return; }
            origins[item] = place;
            if (place != HomePlace.Station && item.HasTag(StationTag)) { item.RemoveTag(StationTag); }
            if (place != HomePlace.Sub && item.HasTag(SubTag)) { item.RemoveTag(SubTag); }
            // Undocked, nothing crosses the dock any more: a new record of a thing in the other place is tagged right away.
            if (undockedThisRound && !Joined && Lent(place, LyingPlace(item))) { TagOrigin(item, place); }
        }

        /// <summary>Clears the record and its saved tag: stored in its own place, moved by a player, used up, or removed.</summary>
        internal static void Forget(Item item)
        {
            if (item == null) { return; }
            origins.Remove(item);
            ClearOriginTags(item);
        }

        /// <summary>Removes both saved origin tags (the thing is home, or a player decided where it goes).</summary>
        internal static void ClearOriginTags(Item item)
        {
            if (item == null || item.Removed) { return; }
            if (item.HasTag(StationTag)) { item.RemoveTag(StationTag); }
            if (item.HasTag(SubTag)) { item.RemoveTag(SubTag); }
        }

        /// <summary>The saved tag of a home place (empty for away).</summary>
        internal static Identifier OriginTag(HomePlace place) => place == HomePlace.Station ? StationTag : place == HomePlace.Sub ? SubTag : Identifier.Empty;

        /// <summary>The place a saved tag names (Away: none, or both, which no path writes).</summary>
        internal static HomePlace TaggedOrigin(Item item)
        {
            bool station = item.HasTag(StationTag), sub = item.HasTag(SubTag);
            return station == sub ? HomePlace.Away : station ? HomePlace.Station : HomePlace.Sub;
        }

        /// <summary>
        /// The mission's cargo, or something else that isn't ours to use, move or sell. The tag as well: an outpost of our own team makes the
        /// game call nothing illegitimate, and vanilla asks that only when it searches by tag, never for one given item (2.26.0).
        /// </summary>
        internal static bool Foreign(Item item) => item.Illegitimate || item.HasTag(Tags.CargoMissionItem);

        /// <summary><see cref="Foreign"/>, or (2.27.0) in a cabinet the players keep to themselves: no stock, and nobody takes it.</summary>
        internal static bool NotOurs(Item item) => Foreign(item) || TakeGate.IsKept(item);

        /// <summary>Where a thing lies now: the carrier's place for what someone carries, else the sub it is in.</summary>
        internal static HomePlace LyingPlace(Item item) =>
            PlaceOf(item?.GetRootInventoryOwner() is Character carrier ? carrier.Submarine : item?.Submarine);

        /// <summary>Writes the saved tag of one thing about to lie in the other place (a crossing to be refilled), with &lt;Empties origintags&gt;.</summary>
        internal static void TagOrigin(Item item, HomePlace place)
        {
            if (!Settings.OriginTags || !Config.IsAuthority || Station == null || item == null || item.Removed || place == HomePlace.Away) { return; }
            var tag = OriginTag(place);
            if (!item.HasTag(tag)) { item.AddTag(tag); }
            var other = OriginTag(place == HomePlace.Station ? HomePlace.Sub : HomePlace.Station);
            if (item.HasTag(other)) { item.RemoveTag(other); }
        }

        /// <summary>
        /// Every recorded thing that lies in the other home place than its record gets its saved tag; one lying in its own
        /// place again loses it. At the undock (records made later, while nothing can cross, are tagged by <see cref="Record"/>)
        /// and, 2.22.7 cold-3, at the end of a round still docked (<see cref="RoundEnding"/>, <paramref name="roundEnd"/>).
        /// Returns how many things are lent.
        /// </summary>
        internal static int PersistOrigins(bool roundEnd = false)
        {
            if (!Settings.OriginTags || !Config.IsAuthority || Station == null) { return 0; }
            int lent = 0;
            foreach (var pair in origins)
            {
                var item = pair.Key;
                if (item.Removed) { continue; }
                var lying = roundEnd ? EndPlace(item) : LyingPlace(item);
                if (Lent(pair.Value, lying))
                {
                    TagOrigin(item, pair.Value);
                    lent++;
                }
                else if (lying == pair.Value) { ClearOriginTags(item); }
            }
            return lent;
        }

        /// <summary>
        /// The station was found (this round's first <see cref="Refresh"/> that sees it, before the ownership boundary stamps
        /// what bots carry): every tagged thing lying in the other place gets its record back, one lying home loses the
        /// tag, one away keeps it. One line when anything was restored.
        /// </summary>
        private static void RestoreOrigins()
        {
            // origintags="false" is 2.20.7: tags written before stay on the items, unread, until the switch is on again.
            if (!Settings.OriginTags || !Config.IsAuthority || Station == null) { return; }
            var restored = new List<Item>();
            int home = 0;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || (!item.HasTag(StationTag) && !item.HasTag(SubTag))) { continue; }
                var place = TaggedOrigin(item);
                var lying = LyingPlace(item);
                if (place == HomePlace.Away || lying == place)
                {
                    ClearOriginTags(item);
                    home++;
                    continue;
                }
                if (lying == HomePlace.Away) { continue; }
                if (!Recorded(item, out var have) || have != place) { origins[item] = place; }
                restored.Add(item);
            }
            if (restored.Count == 0 && home == 0) { return; }
            Log.Line($"[CWP 回收] 找到自家哨站 {StationName(Station)}：{restored.Count} 件照物品上的記號記回原處（{LentWords(restored)}），會帶回去" +
                (home > 0 ? $"；{home} 件已經在原處，記號拿掉" : ""), Color.LightBlue);
        }

        /// <summary>The things lent, grouped in words: "哨站的 氧氣罐 ×2 還在船上的 氧氣瓶架上".</summary>
        private static string LentWords(IEnumerable<Item> items)
        {
            var groups = items.GroupBy(i =>
            {
                var at = i.GetRootInventoryOwner() is Character c ? $"（{c.Name} 帶著）" : i.Container != null ? $"的 {i.Container.Name}上" : "的地上";
                return $"{PlaceName(Origin(i, quiet: true))}的 {i.Name}|還在{PlaceName(LyingPlace(i))}{at}";
            });
            var words = groups.Select(g =>
            {
                var parts = g.Key.Split('|');
                return $"{parts[0]}{(g.Count() > 1 ? $" ×{g.Count()}" : "")} {parts[1]}";
            }).ToList();
            return string.Join("、", words.Take(6)) + (words.Count > 6 ? $" 等 {words.Count} 種" : "");
        }

        /// <summary>
        /// At the recall's start and at the undock: one line when recorded things lie in the other home place (and the radio
        /// says it once per departure): "[CWP 回收] 哨站的 氧氣罐 ×2 還在船上的架子上（已記在物品上，下次回家帶回）".
        /// </summary>
        internal static void ReportLent(bool undocked)
        {
            if (!Config.IsAuthority || Station == null || origins.Count == 0) { return; }
            var lent = origins.Where(p => !p.Key.Removed && Lent(p.Value, LyingPlace(p.Key))).Select(p => p.Key).ToList();
            if (lent.Count == 0) { return; }
            string note = !Settings.OriginTags ? "（origintags=\"false\"：沒有記在物品上，下次回家不會自動帶回）"
                : undocked ? "（已記在物品上，下次回家帶回）" : "（離港時會記在物品上，下次回家帶回）";
            Log.Line($"[CWP 回收] {LentWords(lent)}{note}", Color.Orange);
            if (!Settings.OriginTags || lentSaid) { return; }
            string names = string.Join("、", lent.GroupBy(i => i.Name).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key).Take(4));
            lentSaid = Speech.Say(Speech.Anyone(), Talk.Report, Topic.Readiness,
                Lines.Get("gaps.lent", "還有 [count] 件東西放在另一邊（[items]），已經記下來，下次回家帶回。", ("count", lent.Count.ToString()), ("items", names)),
                "cwplent", 300f, crew: true);
        }

        /// <summary>
        /// Where a thing will be at the next round's start, at the end of one still docked: what a crew member carries goes with
        /// the crew into the sub (2.22.7 cold-3: 12-18, a station Gel Pack in a bot's pocket lost its record across a docked
        /// round change and went into a sub cabinet); anything else stays where it lies.
        /// </summary>
        internal static HomePlace EndPlace(Item item) =>
            item?.GetRootInventoryOwner() is Character carrier && Sides.IsCrew(carrier) ? HomePlace.Sub : LyingPlace(item);

        /// <summary>
        /// 2.22.7 cold-3 (&lt;HomeFixes endtags&gt;; App's LuaCs "roundEnd", the prefix of GameSession.EndRound, before the save):
        /// a round ending while still docked writes the saved tags as the undock does, so the next round, docked again, gets
        /// the records back (<see cref="RestoreOrigins"/> runs before the ownership boundary stamps what bots carry). One line
        /// when anything is lent. Off, undocked or without a station: nothing (the undock already wrote them).
        /// </summary>
        internal static void RoundEnding()
        {
            if (!Fixes.EndTags.On || !Joined || Station == null || !Settings.OriginTags || !Config.IsAuthority) { return; }
            int lent = PersistOrigins(roundEnd: true);
            EndTagged = true;
            if (lent > 0) { Log.Key(LogArea.Logistics, $"[CWP 回收] 回合結束時還停靠在 {StationName(Station)}：{lent} 件放在另一邊的東西記在物品上（帶在身上的算船上），下一回合帶回", Color.LightBlue); }
        }

        /// <summary>The departure's state for the tags: undocked now (tag what is lent and say it), docked again (a new departure).</summary>
        private static void TrackDeparture(bool joined, bool wasJoinedBefore)
        {
            if (joined)
            {
                if (!wasJoinedBefore) { lentSaid = false; }
                return;
            }
            if (!wasJoinedBefore) { return; }
            undockedThisRound = true;
            PersistOrigins();
            // 2.21.1 (E-01): the undocking's console line is the 2.21.0 recall's (2.22.9: always, recall retired).
            ReportLent(undocked: true);
        }

        /// <summary>The item's own record, if it has one (not its container's).</summary>
        internal static bool Recorded(Item item, out HomePlace place)
        {
            place = HomePlace.Away;
            return item != null && origins.TryGetValue(item, out place);
        }

        /// <summary>
        /// Where the item belongs: the record of the outermost item around it that has one (a tank in a worn mask, a
        /// medkit's contents take that record); with none, an item lying or stored somewhere belongs to that place, one
        /// carried by a crew member to the sub (logged once a round while there is a station: the record point may have
        /// missed that move; <paramref name="quiet"/> for the record point itself), and one a dweller carries to where the
        /// dweller is. The saved origin tags aren't read here (a round away from home uses things aboard as the sub's, as
        /// 2.20.7 did: fuel, storage and restock); only <see cref="SalvageOrigin"/> reads them.
        /// </summary>
        internal static HomePlace Origin(Item item, bool quiet = false) => OriginOf(item, quiet, tags: false);

        /// <summary>
        /// <see cref="Origin"/> for scrapping, recycling, salvage and ingredients (<see cref="MaySalvage(HomePlace)"/>'s
        /// callers): with no record, the saved origin tag of the outermost tagged item around it (with origintags on) is the
        /// origin (g5: a round away from home has no record of a station thing left aboard, and it must still never be
        /// scrapped or used up as the sub's).
        /// </summary>
        internal static HomePlace SalvageOrigin(Item item) => OriginOf(item, quiet: true, tags: Settings.OriginTags);

        /// <summary>The origin rule; <paramref name="tags"/>: the saved origin tags stand in for a missing record.</summary>
        private static HomePlace OriginOf(Item item, bool quiet, bool tags)
        {
            if (item == null) { return HomePlace.Away; }
            HomePlace? record = null, tagged = null;
            var top = item;
            for (var cur = item; cur != null; cur = cur.Container)
            {
                if (origins.TryGetValue(cur, out var p)) { record = p; }
                else if (tags && TaggedOrigin(cur) is var t && t != HomePlace.Away) { tagged = t; }
                top = cur;
            }
            record ??= tagged;
            bool carried = top.ParentInventory?.Owner is Character carrier && carrier.OnOurTeam();
            if (record == null && carried && !quiet && !unrecordedSaid && Station != null && Config.IsAuthority)
            {
                unrecordedSaid = true;
                Log.Line($"[CWP 收納] 原處：未記錄（{item.Name} 帶在 {(top.ParentInventory.Owner as Character)?.Name} 身上，當成船上的）", Color.Orange);
            }
            return ResolveOrigin(record, carried, PlaceOf(top.Submarine));
        }

        /// <summary>
        /// The origin rule on plain values: the outermost record wins; with none, carried by a crew member means the sub,
        /// otherwise where it lies (or where the dweller carrying it is).
        /// </summary>
        internal static HomePlace ResolveOrigin(HomePlace? outermostRecord, bool carriedByCrew, HomePlace lyingPlace) =>
            outermostRecord ?? (carriedByCrew ? HomePlace.Sub : lyingPlace);

        /// <summary>The outermost record of what the item sits in (not its own); null if none of them has one.</summary>
        internal static HomePlace? OuterRecord(Item item)
        {
            HomePlace? record = null;
            for (var cur = item?.Container; cur != null; cur = cur.Container)
            {
                if (origins.TryGetValue(cur, out var p)) { record = p; }
            }
            return record;
        }

        /// <summary>Every item with a record of its own and that record (a copy: the caller may change the records).</summary>
        internal static List<KeyValuePair<Item, HomePlace>> RecordList() => origins.ToList();

        /// <summary>
        /// Something of <paramref name="origin"/> may go into <paramref name="container"/>: not one of Home &amp; Harbor's machines
        /// nor in a pen, not the other home place's (<see cref="MayStore(HomePlace, HomePlace)"/>), and (2.27.0) never a cabinet the
        /// players keep to themselves. Without an own station every other container is allowed, as before.
        /// </summary>
        internal static bool MayStore(HomePlace origin, Item container)
        {
            if (container == null || TakeGate.Keeps(container)) { return false; }
            if (Station == null) { return true; }
            if (IsHarborMachine(container) || IsPen((container.RootContainer ?? container).CurrentHull)) { return false; }
            return MayStore(origin, PlaceOf(container.Submarine));
        }

        /// <summary><see cref="MayStore(HomePlace, Item)"/> for this item, by its <see cref="Origin"/>.</summary>
        internal static bool MayStore(Item item, Item container) =>
            MayStore(Station == null ? HomePlace.Away : Origin(item), container) && CargoAllows(container, item);

        /// <summary>The storage policy for this destination and item, wired once by App.</summary>
        internal static System.Func<Item, Item, bool> CargoAllows = (container, item) => true;

        /// <summary>
        /// A loose item may be tidied away where it lies (vanilla cleanup, the floor sweep): not food in a pen, and not
        /// something of the other home place (that goes back by the carry-back instead).
        /// </summary>
        internal static bool MayTidy(Item item) =>
            Station == null || item == null || (!IsPen(item.CurrentHull) && MayStore(Origin(item, quiet: true), PlaceOf(item.Submarine)));

        /// <summary><see cref="MayWear(HomePlace, HomePlace)"/> for this item and bot (by its <see cref="Origin"/>); without an own station, anything.</summary>
        internal static bool MayWear(Item item, Character c) =>
            Station == null || item == null || c == null || MayWear(Origin(item, quiet: true), PlaceOf(c.Submarine));

        /// <summary>A place in the crew's words (for the console and the radio).</summary>
        internal static string PlaceName(HomePlace place) => place == HomePlace.Sub ? "船上" : place == HomePlace.Station ? "哨站" : "外面";

        /// <summary>Drops the records of items that are gone (once a minute from <see cref="Refresh"/>).</summary>
        private static void PruneOrigins()
        {
            if (origins.Count == 0) { return; }
            foreach (var item in origins.Keys.Where(i => i.Removed).ToList()) { origins.Remove(item); }
        }
    }
}
