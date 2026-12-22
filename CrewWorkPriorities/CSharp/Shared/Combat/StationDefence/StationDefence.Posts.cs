// 2.23.0 K2 (SPEC-2.23.0 §2): the guard rooms. A fighter with nothing to fight stands where its idle room is
// (TaskSpawner.ApplyIdle, as a tethered bot's or a resting one's): no objective of its own, so any real work goes first.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The station's defence: where the fighters stand between the intruders and what loses the station.</summary>
    internal static partial class StationDefence
    {
        /// <summary>The guard rooms, the most valuable first: by the people, then by the reactor.</summary>
        private static readonly List<Hull> posts = new List<Hull>();
        /// <summary>Each fighter's guard room this second.</summary>
        private static readonly Dictionary<Character, Hull> postOf = new Dictionary<Character, Hull>();
        /// <summary>Scratch: how many people who don't fight are in each of the station's rooms.</summary>
        private static readonly Dictionary<Hull, int> people = new Dictionary<Hull, int>();

        /// <summary>
        /// The room this bot stays in while it has nothing better to do (null: as usual): its guard room; or, once the station is
        /// given up and it is aboard, the room it is in, so it doesn't stroll back.
        /// </summary>
        internal static Hull PostOf(Character bot)
        {
            if (bot == null) { return null; }
            if (Withdrawing && WorldState.IsAboard(bot, Submarine.MainSub)) { return bot.CurrentHull; }
            return postOf.TryGetValue(bot, out var hull) && !hull.Removed ? hull : null;
        }

        /// <summary>Round start: no posts.</summary>
        private static void ResetPosts()
        {
            posts.Clear();
            postOf.Clear();
            people.Clear();
        }

        /// <summary>
        /// The posts of this second, only while the station is defended and not given up. What loses a station (vanilla's
        /// Mission.IsOutpostDestroyed, Ref R220): its people, then its reactor, then the hull (which the damage control
        /// guards). A post is the room before it on the intruders' way, or the room itself.
        /// </summary>
        private static void StepPosts()
        {
            ResetPosts();
            if (State != StationDefenceState.Defend || Withdrawing || !AtHome || intruders.Count == 0 || fighters.Count == 0) { return; }
            var from = HomeScope.RoomOf(intruders[0]);
            if (from == null) { return; }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || c.CurrentHull == null || !HomeScope.InStation(c) || (!Sides.IsCrew(c) && !HomeScope.IsDweller(c)) || fighters.Contains(c)) { continue; }
                people.TryGetValue(c.CurrentHull, out int n);
                people[c.CurrentHull] = n + 1;
            }
            Hull crowd = null;
            int most = 0;
            foreach (var pair in people)
            {
                if (!Occupied(pair.Key) && (pair.Value > most || (pair.Value == most && crowd != null && pair.Key.ID < crowd.ID))) { (crowd, most) = (pair.Key, pair.Value); }
            }
            AddPost(crowd, from);
            foreach (var reactor in ItemScan.Of(ScanBucket.Reactor))
            {
                if (reactor.Submarine == HomeScope.Station && !reactor.Removed) { AddPost(reactor.CurrentHull, from); }
            }
            int index = 0;
            foreach (var f in fighters)
            {
                if (!Config.IsManagedBot(f) || Gunnery.HoldsPost(f) || SubWatch.IsWatch(f)) { continue; }
                int post = StationDefenceRules.PostFor(index++, posts.Count);
                if (post >= 0) { postOf[f] = posts[post]; }
            }
        }

        /// <summary>An intruder is in the room.</summary>
        private static bool Occupied(Hull hull)
        {
            foreach (var e in intruders) { if (HomeScope.RoomOf(e) == hull) { return true; } }
            return false;
        }

        /// <summary>Adds the guard room for <paramref name="guarded"/>: the neighbour on the way from the intruders, else the room itself.</summary>
        private static void AddPost(Hull guarded, Hull from)
        {
            if (guarded == null || guarded.Removed) { return; }
            var post = guarded;
            float direct = HullChart.Seconds(from, guarded);
            float best = float.PositiveInfinity;
            foreach (var gap in guarded.ConnectedGaps)
            {
                if (!gap.IsRoomToRoom) { continue; }
                foreach (var end in gap.linkedTo)
                {
                    if (end is not Hull next || next == guarded || next.Removed || next.IsWetRoom || next.Submarine != guarded.Submarine || Occupied(next)) { continue; }
                    float ahead = HullChart.Seconds(from, next), back = HullChart.Seconds(next, guarded);
                    if (StationDefenceRules.OnTheWay(ahead, back, direct) && back < best) { (post, best) = (next, back); }
                }
            }
            if (!posts.Contains(post)) { posts.Add(post); }
        }
    }
}
