// 2.23.0 K4 (SPEC-2.23.0 §4). The crate's content as the run asks for it: the next piece on the round, a piece in, a piece out.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K4): filling and emptying the crate.</summary>
    internal static partial class BulkHaul
    {
        /// <summary>The pieces' positions (scratch, reused).</summary>
        private static readonly List<(float X, float Y)> route = new List<(float, float)>();

        /// <summary>
        /// The next piece on the round: the nearest to the bot that the crate still takes (null: none left, or the crate is full). One
        /// that somebody took, that a player now holds back or that lies in fire or deep water is left out.
        /// </summary>
        internal static Item NextPiece(Haul h, Character bot)
        {
            for (int i = h.Left.Count - 1; i >= 0; i--)
            {
                var item = h.Left[i];
                if (!StillThere(h, item, bot)) { Leave(h, item, "已經不在那裡，或現在不能拿"); }
                else if (h.Load.Count == 0 && h.Box.Inventory.IsEmpty() && !h.Box.Inventory.CanBePut(item)) { Leave(h, item, "放不進箱子"); }
            }
            route.Clear();
            foreach (var item in h.Left)
            {
                bool fits = h.Box.Inventory.CanBePut(item);
                route.Add(fits ? (item.WorldPosition.X, item.WorldPosition.Y) : (float.NaN, float.NaN));
            }
            int next = BulkRules.Nearest(bot.WorldPosition.X, bot.WorldPosition.Y, route);
            return next < 0 ? null : h.Left[next];
        }

        /// <summary>The piece may still be taken, by this one (it is claimed by us: asked without the claim).</summary>
        private static bool StillThere(Haul h, Item item, Character bot)
        {
            claims.Remove(item);
            bool ok = MayTake(item, h.From) && item.HasAccess(bot) && (h.From != Pile.Marked || Item.DeconstructItems.Contains(item));
            if (ok) { claims.Add(item); }
            return ok;
        }

        /// <summary>Pieces are left to gather.</summary>
        internal static bool More(Haul h) => h.Left.Count > 0;

        /// <summary>A piece of the haul is in the crate.</summary>
        internal static bool Holds(Haul h) => h.Box.Inventory.AllItems.Any(h.Load.Contains);

        /// <summary>A piece went into the crate; one going to the other home place's shelf carries its origin with it (a saved tag).</summary>
        internal static void Loaded(Haul h, Item item)
        {
            h.Left.Remove(item);
            h.Load.Add(item);
            h.ProgressAt = Timing.TotalTime;
            if (h.Cross) { HomeScope.TagOrigin(item, HomeScope.Origin(item, quiet: true)); }
        }

        /// <summary>The crate is empty again: what was counted in it but is gone is left out, the next round may begin.</summary>
        internal static void Emptied(Haul h)
        {
            foreach (var item in h.Load.Where(i => i.Removed || i.Container != h.Crate).ToList()) { Leave(h, item, "不在箱子裡了"); }
            h.Delivering = h.Load.Count > 0;
            h.ProgressAt = Timing.TotalTime;
        }

        /// <summary>
        /// One piece out of the crate into the shelf or the bin; when that takes no more, the piece's own way out decides where the
        /// crate goes on to (Empties.PlanFor). False: nowhere, what is left stays in the crate.
        /// </summary>
        internal static bool PutOne(Haul h, Character bot)
        {
            var item = h.Box.Inventory.AllItems.FirstOrDefault(i => h.Load.Contains(i) && h.To.Inventory.CanBePut(i));
            if (item != null && h.To.Inventory.TryPutItem(item, bot))
            {
                Delivered(h, item);
                if (Storage.IsRefillable(item, out bool cell) && Storage.IsRefillerKind(h.To.Item, cell)) { StockLedger.Restored(RemedyKind.Refill, 1); }
                return true;
            }
            var next = h.Box.Inventory.AllItems.FirstOrDefault(h.Load.Contains);
            if (next == null) { return true; }
            var plan = Empties.PlanFor(next, bot, Empties.Source.Floor, Empties.Classify(next));
            if (plan.To?.Item == null || plan.To == h.To || plan.Machine != null || !plan.To.Inventory.CanBePut(next)) { return false; }
            Journal.Note(Tag, $"{h.To.Item.Name} 滿了，箱子改去 {plan.To.Item.Name} @ {Storage.HullName(plan.To.Item.CurrentHull)}");
            h.To = plan.To;
            return true;
        }
    }
}
