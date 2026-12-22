// 2.25.0 W2: what lies in the wrong cabinet, shown. The same judgement as cwp_storage's 放錯區, with the players' choices first.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What lies in the wrong place, for the players and the round line. Read only: Storage.Gather.cs moves it.</summary>
    internal static partial class Storage
    {
        /// <summary>Kinds of things named per cabinet, and cabinets named in one answer.</summary>
        private const int WrongNames = 5, WrongRows = 8;

        /// <summary>
        /// The item is in the wrong cabinet: one a player set for other kinds; or, in a cabinet nobody set, one of a zone that is not
        /// its own nor a fair second choice, unless the cabinet is its kind's main one or labelled for it, or a player put it there.
        /// </summary>
        private static bool Wrong(Box box, Item item)
        {
            var kind = KindOf(item.Prefab);
            switch (AssignedFor(box, kind))
            {
                case Assigned.ForThis: return false;
                case Assigned.ForOthers: return !PlayerPlaced(item);
            }
            if (box.Mobile || box.Zone == Zone.None || IsSalePile(box.Item) || DeconBins.IsBin(box.Item) || PlayerPlaced(item) || Empties.InBin(item)) { return false; }
            var want = KindZone(kind);
            return want != box.Zone && !Fallback(want, box.Zone) && !box.Item.HasTag(HomeTag(kind)) && LabelHere(box.Container, item) < 5f;
        }

        /// <summary>The things lying wrongly in one cabinet ("鋼 ×4、繃帶"); "" when none.</summary>
        private static string WrongWords(Box box)
        {
            if (box.Container?.Inventory == null) { return ""; }
            var names = box.Container.Inventory.AllItems.Where(i => Wrong(box, i)).GroupBy(i => i.Name).OrderByDescending(g => g.Count()).ToList();
            var shown = names.Take(WrongNames).Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key);
            return SaidList(shown) + (names.Count > WrongNames ? "…" : "");
        }

        /// <summary>Everything lying wrongly at home, a cabinet a line, those the players set first.</summary>
        private static string WrongText()
        {
            var rows = new List<string>();
            int more = 0;
            foreach (var box in boxes.Values.OrderByDescending(b => IsAssigned(b.Item)).ThenBy(b => b.Place).ThenBy(b => b.Item.ID))
            {
                string items = WrongWords(box);
                if (items.Length == 0) { continue; }
                if (rows.Count >= WrongRows)
                {
                    more++;
                    continue;
                }
                rows.Add(Lines.Get("storage.cab.row", "[cabinet]（[room]）：[what]", ("cabinet", box.Item.Name), ("room", HullName(box.Item.CurrentHull)), ("what", items)));
            }
            if (rows.Count == 0) { return Lines.Get("storage.cab.clean", "沒有放錯地方的東西。"); }
            string tail = more > 0 ? "\n" + Lines.Get("storage.cab.more", "還有 [n] 個櫃子。", ("n", more.ToString())) : "";
            return Lines.Get("storage.cab.wrongall", "放錯地方的（有空會搬）：") + "\n" + string.Join("\n", rows) + tail;
        }

        /// <summary>The round line's part: the cabinets the players set and what still lies wrongly; "" when neither.</summary>
        private static string MisplacedRound()
        {
            int set = 0, wrong = 0;
            foreach (var box in boxes.Values)
            {
                if (box.Item.Removed || box.Container?.Inventory == null) { continue; }
                if (IsAssigned(box.Item)) { set++; }
                foreach (var item in box.Container.Inventory.AllItems) { if (Wrong(box, item)) { wrong++; } }
            }
            return (set > 0 ? $"；玩家指定的櫃子 {set}" : "") + (wrong > 0 ? $"；還放錯的 {wrong} 件" : "");
        }
    }
}
