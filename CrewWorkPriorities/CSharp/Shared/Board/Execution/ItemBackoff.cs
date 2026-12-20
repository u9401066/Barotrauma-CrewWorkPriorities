// contract 2.22.10 C0 (SPEC-2.22.10 §3.6 "Cooldowns", §4.2, D-10.26; cut item 2). Owner after fan-out: K1. K2/K3 move their
// per-item skip dictionaries onto it (F-17). C0 deviation from the spec's "stub that stores nothing": the store is live in C0
// (a dictionary, purged as FailMemory is), so a conversion that passes its own seconds and its own purpose is behaviour-equal
// at its own merge, whatever order K1 lands in. Seconds default to Cooldowns.Of(cause). Off the per-tick paths' allocations:
// one dictionary write per noted failure, a lookup per ask.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The per-item back-off (2.22.10 §3.6): an item a job failed on is left alone for a while by the same purpose (a feature's
    /// ErrandSource or WorkKind value), whoever tries next; <see cref="FailMemory"/> stays the per-bot, per-task memory.
    /// </summary>
    internal static class ItemBackoff
    {
        /// <summary>Drop past entries at most this often (seconds).</summary>
        private const double PurgeEvery = 30.0;

        /// <summary>Game seconds until which an item is left alone, by (purpose, item id).</summary>
        private static readonly Dictionary<(int, ushort), double> until = new Dictionary<(int, ushort), double>();
        /// <summary>Entries past their time (reused by the purge).</summary>
        private static readonly List<(int, ushort)> stale = new List<(int, ushort)>();
        /// <summary>Game seconds of the last purge.</summary>
        private static double lastPurge;

        /// <summary>
        /// A job of <paramref name="purpose"/> on <paramref name="item"/> ended with <paramref name="cause"/> at
        /// <paramref name="now"/>: the item is left alone for <paramref name="seconds"/> (NaN: Cooldowns.Of(cause); 0 or less
        /// forgets it).
        /// </summary>
        public static void Note(Item item, EndCause cause, double now, int purpose = 0, float seconds = float.NaN)
        {
            if (item == null) { return; }
            if (float.IsNaN(seconds)) { seconds = Cooldowns.Of(cause); }
            var key = (purpose, item.ID);
            if (seconds <= 0f)
            {
                until.Remove(key);
                return;
            }
            until[key] = now + seconds;
            if (now - lastPurge >= PurgeEvery) { Purge(now); }
        }

        /// <summary><paramref name="item"/> is still backed off for <paramref name="purpose"/> at <paramref name="now"/>.</summary>
        public static bool Blocked(Item item, double now, int purpose = 0) =>
            item != null && until.TryGetValue((purpose, item.ID), out double end) && now < end;

        /// <summary>Live entries (cwp_board, the self-checks).</summary>
        internal static int Count => until.Count;

        /// <summary>Forgets every item (the round reset, with FailMemory's).</summary>
        public static void Clear()
        {
            until.Clear();
            stale.Clear();
            lastPurge = 0;
        }

        /// <summary>Drops the entries past their time.</summary>
        private static void Purge(double now)
        {
            lastPurge = now;
            stale.Clear();
            foreach (var pair in until)
            {
                if (now >= pair.Value) { stale.Add(pair.Key); }
            }
            foreach (var k in stale) { until.Remove(k); }
            stale.Clear();
        }
    }
}
