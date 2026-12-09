using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 充好帶回 (2.21.0 g5): a tank or cell lent to the other home place's shelf goes back as soon as it is full (or its shelf
    /// stopped), every &lt;Empties backevery&gt; seconds between rounds of the routine, one at a time crew-wide like the
    /// routine's own trips (2.20.7 waited for the next round, up to ten minutes and longer). Nothing new during the departure
    /// recall: the station gate refuses the walk into the station then (a bot is never sent back into the station), and the
    /// saved origin tags bring the rest home on the next visit.
    /// </summary>
    internal static partial class Empties
    {
        /// <summary>At most this many due items are tried in one look (each asks for a free bot).</summary>
        private const int BackTries = 3;
        private static double nextBack;
        /// <summary>Since when each lent item has been due back (seen by the looks; the smoke check's "overdue").</summary>
        private static readonly Dictionary<Item, double> dueSince = new Dictionary<Item, double>();
        /// <summary>Why the last look didn't start a trip for each due item.</summary>
        private static readonly Dictionary<Item, string> backWhy = new Dictionary<Item, string>();

        private static void ResetBack()
        {
            nextBack = 0;
            dueSince.Clear();
            backWhy.Clear();
        }

        /// <summary>
        /// Every &lt;Empties backevery&gt; seconds outside a round of the routine: the first lent item due back that has a bot
        /// and a way home gets its trip (<see cref="TryOne"/> with <see cref="Source.Away"/>). True: a trip started.
        /// </summary>
        private static bool BackOne(double now)
        {
            if (Settings.BackEvery <= 0f || now < nextBack || HomeScope.Station == null) { return false; }
            nextBack = now + Settings.BackEvery;
            var due = DueBack();
            foreach (var gone in dueSince.Keys.Where(i => !due.Contains(i)).ToList()) { dueSince.Remove(gone); backWhy.Remove(gone); }
            int tries = 0;
            foreach (var item in due.OrderBy(i => dueSince.TryGetValue(i, out double t) ? t : now))
            {
                if (!dueSince.ContainsKey(item)) { dueSince[item] = now; }
                if (tries >= BackTries || Busy(item) || Skipped(item, now) || trips.Values.Any(t => t.Item == item)) { continue; }
                tries++;
                string why = TryOne(item, Source.Away);
                if (why == null)
                {
                    dueSince.Remove(item);
                    backWhy.Remove(item);
                    return true;
                }
                backWhy[item] = why;
            }
            return false;
        }

        /// <summary>
        /// For the smoke check: lent items due back longer than <paramref name="seconds"/> (plus one look) with no trip, while
        /// the routine's single slot was free, in peace, with a bot free for it and its way home open; each with the reason
        /// the last look gave. Empty when the back trips run as they should.
        /// </summary>
        internal static List<string> BackOverdue(double now, double seconds)
        {
            var late = new List<string>();
            if (Settings.BackEvery <= 0f || routineTrip != null || pass != null || !Peace()) { return late; }
            foreach (var pair in dueSince)
            {
                var item = pair.Key;
                if (item.Removed || now - pair.Value < seconds + Settings.BackEvery || Busy(item) || Skipped(item, now)) { continue; }
                if (trips.Values.Any(t => t.Item == item)) { continue; }
                var bot = PickBot(item, null);
                if (bot == null || BackHome(item, bot, out _) == null) { continue; }
                late.Add($"{Label(item)}（在 {item.Container?.Name}，{now - pair.Value:0} 秒；上次：{backWhy.GetValueOrDefault(item) ?? "沒看到"}）");
            }
            return late;
        }
    }
}
