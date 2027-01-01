using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Which garment, bag or other thing waits for one bot: nobody else goes for it, nothing tidies it away.</summary>
    internal static partial class Outfit
    {
        /// <summary>Someone else is on the way to put it on, or it is reserved for someone else. No allocation (2.26.0: asked for every loose thing).</summary>
        internal static bool Claimed(Item item, Character character)
        {
            if (IsReserved(item, character)) { return true; }
            foreach (var p in states)
            {
                if (p.Value.Objective?.Target == item && p.Key != character) { return true; }
            }
            return false;
        }

        private static Dictionary<Item, (Character By, double Until)> reserved => Mine.reserved;

        /// <summary>Someone other than <paramref name="character"/> is on the way to put it on (a bag, an escort's suit).</summary>
        internal static bool IsReserved(Item item, Character character) =>
            item != null && reserved.TryGetValue(item, out var r) && r.By != character && !r.By.Removed && !r.By.IsDead && GameClock.Now < r.Until;

        /// <summary>Who is on the way to put it on right now (null: nobody).</summary>
        internal static Character ReservedBy(Item item) =>
            item != null && reserved.TryGetValue(item, out var r) && !r.By.Removed && !r.By.IsDead && GameClock.Now < r.Until ? r.By : null;

        /// <summary>An escort is on its way to put this bag (or suit) on: no one else's outfit swap goes for it meanwhile.</summary>
        internal static void Reserve(Item item, Character by, double seconds)
        {
            if (item == null || by == null) { return; }
            // Starting the escort's kit trip must not restart the single-use authorisation clock.
            if (Mine.Bags.Pending is BagConsent.Offer q && q.Bot == by && q.Bag == item && GameClock.Now < q.Until)
            {
                seconds = System.Math.Min(seconds, q.Until - GameClock.Now);
            }
            if (reserved.Count > 64)
            {
                // 2.21.3 review: only what has run out or lost its holder goes (clearing it all dropped the combat loadout's
                // hour-long hold on the everyday garment); still full, the one that ends soonest goes.
                double now = GameClock.Now;
                foreach (var gone in reserved.Where(kv => kv.Key.Removed || kv.Value.By.Removed || kv.Value.By.IsDead || now >= kv.Value.Until).Select(kv => kv.Key).ToList()) { reserved.Remove(gone); }
                if (reserved.Count > 64) { reserved.Remove(reserved.OrderBy(kv => kv.Value.Until).First().Key); }
            }
            reserved[item] = (by, GameClock.Now + seconds);
        }

        /// <summary>2.21.3: lets go of a reservation <paramref name="by"/> holds (a combat record kept the everyday garment).</summary>
        internal static void Unreserve(Item item, Character by)
        {
            if (item != null && reserved.TryGetValue(item, out var r) && r.By == by) { reserved.Remove(item); }
        }
    }
}
