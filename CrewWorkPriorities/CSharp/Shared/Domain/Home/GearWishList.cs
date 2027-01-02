using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Only public stock at selection, only the maker's gathered parts at machine start.</summary>
    internal static class GearWishRules
    {
        internal static bool MayUsePart(bool atMachine, bool carried, bool withMaker, bool reserved) =>
            !reserved && (atMachine ? carried && withMaker : !carried);
    }

    /// <summary>A short queue of unapproved quotes. Keep each crew member and product on the list only once.</summary>
    internal sealed class GearWishList<T> where T : class
    {
        private readonly List<(T Quote, int Owner, string Item, double Until)> waiting =
            new List<(T, int, string, double)>();
        private readonly Dictionary<(int Owner, string Need), double> byNeed = new Dictionary<(int, string), double>();
        private readonly Dictionary<(int Owner, string Item), double> byItem = new Dictionary<(int, string), double>();

        internal T Offered { get; private set; }
        internal IEnumerable<T> Quotes => waiting.Select(w => w.Quote);
        internal bool Room => waiting.Count < 6;

        internal bool Waiting(int owner) => waiting.Any(w => w.Owner == owner);
        internal bool Listed(string item) => waiting.Any(w => w.Item == item);

        /// <summary>Aliases for the same product and alternate products for the same slot both respect an answer.</summary>
        internal bool Ready(int owner, string need, string item, double now) =>
            byNeed.GetValueOrDefault((owner, need)) <= now && (item == null || byItem.GetValueOrDefault((owner, item)) <= now);

        internal void Remember(int owner, string need, string item, byte choice, double now, double delay)
        {
            if (choice < 1 || choice > 3) { return; }
            double until = choice == 2 ? double.PositiveInfinity : now + delay;
            byNeed[(owner, need)] = until;
            byItem[(owner, item)] = until;
        }

        /// <summary>Docking releases a refusal. A skip or an approval keeps its promised interval across docking.</summary>
        internal void NewVisit(double now)
        {
            void Expire(Dictionary<(int, string), double> entries)
            {
                foreach (var entry in entries.ToArray())
                {
                    if (double.IsPositiveInfinity(entry.Value) || entry.Value <= now) { entries.Remove(entry.Key); }
                }
            }
            Expire(byNeed);
            Expire(byItem);
        }

        internal bool Add(T quote, int owner, string need, string item, double now)
        {
            if (!Room || quote == null || Waiting(owner) || Listed(item) || !Ready(owner, need, item, now)) { return false; }
            waiting.Add((quote, owner, item, now + 240));
            return true;
        }

        /// <summary>The decision service owns the time limit once a question is open.</summary>
        internal void Prune(double now, Func<T, bool> valid)
        {
            if (waiting.Count == 0) { return; }
            waiting.RemoveAll(w => (now >= w.Until && w.Quote != Offered) || !valid(w.Quote));
            if (Offered != null && !waiting.Any(w => w.Quote == Offered)) { Offered = null; }
        }

        internal T Offer()
        {
            if (Offered != null || waiting.Count == 0) { return null; }
            Offered = waiting[0].Quote;
            return Offered;
        }

        /// <summary>A late cancellation from a previous question must never close a newer one.</summary>
        internal void End(T quote)
        {
            waiting.RemoveAll(w => w.Quote == quote);
            if (Offered == quote) { Offered = null; }
        }
    }
}
