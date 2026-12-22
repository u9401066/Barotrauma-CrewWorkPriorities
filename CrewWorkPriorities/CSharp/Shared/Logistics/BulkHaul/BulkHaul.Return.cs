// 2.23.0 fix: the crate's way home as a stage of the haul of its own, so whoever takes the haul up brings it back, and who may
// open what the pieces lie in. Character.CanInteractWith asks reach, sight and Item.IsInteractable, not a cabinet's required ID
// card; Item.HasAccess does (the item's own container chain, Ref R158).
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K4): the way back of the crate, a haul given up, and who has access to the pieces.</summary>
    internal static partial class BulkHaul
    {
        /// <summary>
        /// The crate is back: in what it stood in, or on the floor of the room it came from when it lay there (or its shelf has no
        /// room for it any more).
        /// </summary>
        internal static bool CrateBack(Haul h)
        {
            if (h.Crate.ParentInventory != null) { return h.Crate.Container != null && h.Crate.Container == h.CrateHome; }
            return (h.CrateRoom == null || h.Crate.CurrentHull == h.CrateRoom) && HomeShelf(h) == null;
        }

        /// <summary>What the crate stood in, while that still takes it (null: it goes back onto the floor).</summary>
        internal static Item HomeShelf(Haul h) =>
            h.CrateHome is Item home && !home.Removed && home.OwnInventory?.CanBePut(h.Crate) == true ? home : null;

        /// <summary>A given-up haul's load goes back into the one container all of it came from (null: none, it stays in the crate).</summary>
        internal static Inventory PutsBackInto(Haul h) =>
            h.Returning && h.Delivering && h.Source is Item source && !source.Removed && Holds(h) ? source.OwnInventory : null;

        /// <summary>One piece of a given-up haul back into its container; no room for any: the crate goes home with the rest in it.</summary>
        internal static void PutBackOne(Haul h, Character bot, Inventory into)
        {
            var item = h.Box.Inventory.AllItems.FirstOrDefault(i => h.Load.Contains(i) && into.CanBePut(i));
            if (item == null || !h.Source.HasAccess(bot) || !into.TryPutItem(item, bot)) { h.Delivering = false; return; }
            Leave(h, item, "放回原來的櫃子");
            h.ProgressAt = Timing.TotalTime;
        }

        /// <summary>
        /// The haul can't be finished: its waiting pieces are everyone's again at once, and one more run brings what is in the crate
        /// back to the container it came from and the crate home; then it ends, however that run went. It ends at once when the crate
        /// is lost, or empty and back. With everything delivered only the crate is late, and the haul still counts as done.
        /// </summary>
        internal static void GiveUp(Haul h, string why, double now)
        {
            if (h.Over) { return; }
            if (h.Returning || !On || LostCrate(h) != null || (h.Load.Count == 0 && CrateBack(h)))
            {
                End(h, h.GaveUp ?? why, now);
                return;
            }
            h.Returning = true;
            h.GaveUp = h.Left.Count + h.Load.Count == 0 ? null : why;
            h.Delivering = true;
            h.AwaitsMachine = false;
            h.Failures = 0;
            h.IdleSince = now;
            foreach (var item in h.Left) { claims.Remove(item); }
            h.Out += h.Left.Count;
            h.Left.Clear();
            Journal.Note(Tag, $"大批搬運{(h.GaveUp == null ? "都送到了，箱子還沒回去" : "不做了")}（{why}）：{h.What}，把{h.Crate.Name}{(h.Load.Count > 0 ? "和裡面的東西" : "")}放回原處");
        }

        // ---------------------------------------------------------------- access

        /// <summary>How many of the pieces <paramref name="c"/> may take where they are (the cabinet's ID card included).</summary>
        private static int AccessTo(List<Item> items, Character c)
        {
            int n = 0;
            Item last = null;
            bool lastOk = false;
            foreach (var item in items)
            {
                // Pieces lie many to a cabinet: its card is asked once in a row.
                if (item.Container != null && item.Container == last) { if (lastOk && !item.IgnoreByAI(c)) { n++; } continue; }
                last = item.Container;
                lastOk = item.HasAccess(c);
                if (lastOk) { n++; }
            }
            return n;
        }

        /// <summary>
        /// The one who may take the most of the pieces, and those: of the crew's bots, else (all of it plain station things, with the
        /// residents' help on) of the residents. Null: nobody may take <see cref="Fixes.BulkMin"/> of them.
        /// </summary>
        private static Character HandFor(List<Item> items, out List<Item> his)
        {
            var best = Most(items, c => c.IsBot && Config.IsManagedBot(c) && WorldState.IsAvailable(c), out int n);
            if (n < Fixes.BulkMin.Value && Fixes.StationHands.On && items.All(StationHands.MayTouch)) { best = Most(items, HomeScope.IsDweller, out n); }
            if (best == null || n < Fixes.BulkMin.Value)
            {
                his = null;
                return null;
            }
            var who = best;
            his = n == items.Count ? items : items.Where(i => i.HasAccess(who)).ToList();
            return best;
        }

        /// <summary>Who of <paramref name="which"/> with two hands may take the most of the pieces.</summary>
        private static Character Most(List<Item> items, System.Func<Character, bool> which, out int most)
        {
            most = 0;
            Character best = null;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !which(c) || !WorldState.HasHands(c, both: true)) { continue; }
                int n = AccessTo(items, c);
                if (n <= most) { continue; }
                most = n;
                best = c;
                if (n == items.Count) { break; }
            }
            return best;
        }
    }
}
