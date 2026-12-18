// 2.22.8 (K1, SPEC-2.22.8 §3.1 "Appraisal"): the fire team's fetch seconds, read by FireFighting.Appraise for a bot that holds
// no working extinguisher: the walk to the extinguisher on the way (the straight detour picks it; the chart's walk prices it)
// and on to the fire. The candidates follow vanilla's own search for the objective's AIObjectiveGetItem (the bot's sub and the
// connected ones, stealing allowed for a fire, never from a DontTakeItems container, not one someone holds, condition left),
// listed once a second from the item snapshot (ItemScan.Tagged; with the snapshot off, the home list) and priced per bot and
// fire once a second. Ref R106: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb) AIObjectiveGetItem.cs :482, :499, :506, :765;
// AIObjectiveExtinguishFire.cs :92-96 (AllowStealing = true) - idea only.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K1): how long a bot needs to fetch an extinguisher on its way to a fire.</summary>
    internal static partial class Extinguishers
    {
        /// <summary>Vertical distance counts this much more than horizontal in the straight detour (ladders; vanilla's item search weighs it 5×).</summary>
        private const float Climb = 3f;

        /// <summary>The working extinguishers nobody holds, at home (listed once a second).</summary>
        private static readonly List<Item> fetchable = new List<Item>();
        /// <summary>The whole second <see cref="fetchable"/> and <see cref="fetchCache"/> are of.</summary>
        private static long fetchSecond = -1;
        /// <summary>Each (bot, fire) fetch seconds this second.</summary>
        private static readonly Dictionary<(Character, Hull), float> fetchCache = new Dictionary<(Character, Hull), float>();

        /// <summary>
        /// Seconds for <paramref name="bot"/> to take the extinguisher on its way and walk on to <paramref name="fire"/> (running
        /// for Life and Ship work); +infinity: none it could take (all held, used up, locked away or not at home). Cached per bot
        /// and fire for the second.
        /// </summary>
        internal static float FetchSeconds(Character bot, Hull fire, bool running)
        {
            if (bot == null || fire == null) { return float.PositiveInfinity; }
            long second = (long)Timing.TotalTime;
            if (second != fetchSecond)
            {
                fetchSecond = second;
                fetchCache.Clear();
                ListFetchable();
            }
            if (fetchCache.TryGetValue((bot, fire), out float known)) { return known; }
            Item best = null;
            float bestDetour = float.MaxValue;
            foreach (var item in fetchable)
            {
                if (item.Removed || item.CurrentHull == null) { continue; }
                float detour = Apart(bot.WorldPosition, item.WorldPosition) + Apart(item.WorldPosition, fire.WorldPosition);
                if (detour < bestDetour) { best = item; bestDetour = detour; }
            }
            float seconds = best == null ? float.PositiveInfinity
                : HullChart.Seconds(bot, best.CurrentHull, running, out _) + HullChart.Seconds(best.CurrentHull, fire);
            if (float.IsNaN(seconds)) { seconds = float.PositiveInfinity; }
            fetchCache[(bot, fire)] = seconds;
            return seconds;
        }

        /// <summary>The straight distance with climbing weighed <see cref="Climb"/> times.</summary>
        private static float Apart(Vector2 a, Vector2 b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) * Climb;

        /// <summary>The working extinguishers at home nobody holds and vanilla's search may take.</summary>
        private static void ListFetchable()
        {
            fetchable.Clear();
            if (ItemScan.Snapshot)
            {
                foreach (var item in ItemScan.Tagged(Tags.FireExtinguisher)) { if (Fetchable(item)) { fetchable.Add(item); } }
                return;
            }
            foreach (var item in AtHome()) { if (Fetchable(item)) { fetchable.Add(item); } }
        }

        /// <summary>One extinguisher vanilla's fetch could take: at home, condition left, not on anyone, not in a DontTakeItems container.</summary>
        private static bool Fetchable(Item item)
        {
            if (item == null || item.Removed || item.Condition <= 0f || !item.HasTag(Tags.FireExtinguisher)) { return false; }
            if (item.GetRootInventoryOwner() is Character) { return false; }
            if (item.Container != null && item.Container.HasTag(Tags.DontTakeItems)) { return false; }
            return HomeScope.IsHome(item.Submarine ?? item.GetRootInventoryOwner()?.Submarine);
        }

        /// <summary>The fetch tables forgotten (round start).</summary>
        private static void ResetFetch()
        {
            fetchable.Clear();
            fetchCache.Clear();
            fetchSecond = -1;
        }
    }
}
