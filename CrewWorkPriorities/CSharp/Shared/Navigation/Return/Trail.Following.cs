using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>After someone else along theirs, inside wrecks and ruins too.</summary>
    internal static partial class Trail
    {
        /// <summary>How far it is back to our sub (or our station joined to it): along its own route, or else the straight line and a half.</summary>
        internal static float LengthHome(Character c)
        {
            var sub = Submarine.MainSub;
            if (sub == null) { return 0f; }
            Vector2 exit = Hull.HullList.Where(h => HomeScope.IsHome(h.Submarine) && Escort.IsExit(h)).Select(h => h.WorldPosition)
                .DefaultIfEmpty(sub.WorldPosition).OrderBy(p => Vector2.DistanceSquared(p, c.WorldPosition)).First();
            float straight = Vector2.Distance(c.WorldPosition, exit);
            if (!routes.TryGetValue(c, out var route) || !route.Active || route.Points.Count < 2) { return straight * 1.5f; }
            float length = Vector2.Distance(c.WorldPosition, route.Points[route.Points.Count - 1]);
            for (int i = 1; i < route.Points.Count; i++) { length += Vector2.Distance(route.Points[i - 1], route.Points[i]); }
            // The sub may have come nearer, or gone off, since.
            return Math.Max(straight, length + Math.Min(Vector2.Distance(route.Points[0], exit), straight));
        }

        internal static bool HasRoute(Character c) => c != null && routes.TryGetValue(c, out var route) && route.Points.Count > 1;

        /// <summary>The room through which the bot (else a crewmate) came into the site: the way out it knows.</summary>
        internal static Hull EntryInto(Character bot, Submarine site)
        {
            foreach (var route in routes.Where(p => p.Key == bot).Concat(routes.Where(p => p.Key != bot)).Select(p => p.Value))
            {
                var points = route.Points;
                for (int i = points.Count - 2; i >= 0; i--)
                {
                    if (points[i].Inside || !points[i + 1].Inside || points[i + 1].Sub != site) { continue; }
                    Vector2 at = points[i + 1];
                    return Hull.HullList.Where(h => h.Submarine == site && AIObjectiveLeaveSub.SeaGap(h, holes: true) is Gap gap && Vector2.DistanceSquared(gap.WorldPosition, at) < EntryRange * EntryRange)
                        .OrderBy(h => Vector2.DistanceSquared(AIObjectiveLeaveSub.SeaGap(h, holes: true).WorldPosition, at)).FirstOrDefault();
                }
            }
            return null;
        }

        private const float EntryRange = 600f;

        /// <summary>
        /// Where <paramref name="lead"/> last went from the water into <paramref name="site"/>: their first point inside it and
        /// the one before (in the water). False: their route doesn't show it.
        /// </summary>
        internal static bool EntryOf(Character lead, Submarine site, out Vector2 inside, out Vector2 before)
        {
            inside = before = Vector2.Zero;
            if (lead == null || site == null || !routes.TryGetValue(lead, out var route)) { return false; }
            var points = route.Points;
            for (int i = points.Count - 2; i >= 0; i--)
            {
                if (points[i].Inside || !points[i + 1].Inside || points[i + 1].Sub != site) { continue; }
                inside = points[i + 1];
                before = points[i];
                return true;
            }
            return false;
        }

        /// <summary>
        /// The farthest place along the other one's route that can be reached in a straight line from here (in the same
        /// sub), and the place after it. False: none.
        /// </summary>
        internal static bool Ahead(Character bot, Character lead, ref int index, ref double nextScan, float range, float arrive, out Vector2 goal, out Vector2 beyond)
        {
            goal = beyond = Vector2.Zero;
            if (!routes.TryGetValue(lead, out var route)) { return false; }
            var points = route.Points;
            bool Here(int i) => i >= 0 && i < points.Count && Reachable(points[i], bot);
            if (GameClock.Now >= nextScan || !Here(index))
            {
                nextScan = GameClock.Now + ScanInterval;
                int best = -1, close = -1;
                for (int i = points.Count - 1; i >= 0 && best < 0; i--)
                {
                    if (!Here(i)) { continue; }
                    float d = Vector2.DistanceSquared(points[i], bot.WorldPosition);
                    if (d > range * range) { continue; }
                    if (LocalPath.Clear(bot, points[i])) { best = i; }
                    else if (close < 0 && d < 300f * 300f && LocalPath.Clear(bot, points[i], thin: true)) { close = i; }
                }
                index = Math.Max(best, close);
            }
            if (!Here(index)) { return false; }
            if (Vector2.DistanceSquared(points[index], bot.WorldPosition) < arrive * arrive && Here(index + 1) && LocalPath.Clear(bot, points[index + 1], thin: true)) { index++; }
            goal = points[index];
            beyond = Here(index + 1) ? points[index + 1] : goal;
            return true;
        }

        /// <summary>
        /// 2.23.1: where the other one's route leaves the floor the bot stands on: the last place at the bot's height it can get
        /// to, and the place where the climb or the fall from there ended. False: the route stays level, or none of it is near.
        /// </summary>
        internal static bool FloorChange(Character bot, Character lead, float rise, float range, out Vector2 at, out Vector2 after)
        {
            at = after = Vector2.Zero;
            if (!routes.TryGetValue(lead, out var route)) { return false; }
            var points = route.Points;
            float level = bot.WorldPosition.Y;
            int start = -1;
            for (int i = points.Count - 1; i >= 0 && start < 0; i--)
            {
                Vector2 p = points[i];
                if (points[i].Sub == bot.Submarine && Math.Abs(p.Y - level) <= rise && Math.Abs(p.X - bot.WorldPosition.X) <= range && LocalPath.Clear(bot, p, thin: true)) { start = i; }
            }
            if (start < 0) { return false; }
            int next = start + 1;
            while (next < points.Count && points[next].Sub == bot.Submarine && Math.Abs(points[next].World.Y - level) <= rise) { next++; }
            if (next >= points.Count || points[next].Sub != bot.Submarine) { return false; }
            int way = Math.Sign(points[next].World.Y - level);
            while (next + 1 < points.Count && points[next + 1].Sub == bot.Submarine && (points[next + 1].World.Y - points[next].World.Y) * way > rise / 4f) { next++; }
            at = points[start];
            after = points[next];
            return true;
        }

        /// <summary>Of the sub the bot is in, or between its rooms: those walls are what it can be told from.</summary>
        private static bool Reachable(Crumb crumb, Character bot) => crumb.Sub == bot.Submarine || crumb.Sub == null || bot.Submarine == null;

        /// <summary>The latest place on the other one's route this close (walls in between or not), in the same sub.</summary>
        internal static Vector2? Nearest(Character bot, Character lead, float range)
        {
            if (!routes.TryGetValue(lead, out var route)) { return null; }
            for (int i = route.Points.Count - 1; i >= 0; i--)
            {
                if (Reachable(route.Points[i], bot) && Vector2.DistanceSquared(route.Points[i], bot.WorldPosition) < range * range) { return route.Points[i]; }
            }
            return null;
        }

        private sealed class Chase
        {
            public Route Route;
            public bool Entering;
            public int Index = -1;
            public double NextScan;
            public double NextAdvance;
            public float Best = float.MaxValue;
            public double LastProgress;
            public int Around = -1;
            public double PauseUntil;
        }

        private static Dictionary<Character, Chase> chase => Mine.chase;

        /// <summary>
        /// Out in the water with the one it follows out of sight (rock or a hull in between, or gone into a wreck): swims
        /// their own route after them, in through the opening they took, aiming at the farthest point along it that it
        /// can see. False: no usable route (vanilla follows).
        /// </summary>
        /// <param name="entering">They're inside: to where they went in first, not straight at a room behind the hull.</param>
        internal static bool SteerAfter(AIObjectiveGoTo goTo, Character bot, Character charge, float deltaTime, bool entering = false)
        {
            if (!Settings.Enabled || bot?.AIController is not HumanAIController ai) { return false; }
            if (!routes.TryGetValue(charge, out var route) || !route.Active || route.Points.Count < 2) { return false; }
            var points = route.Points;
            double now = GameClock.Now;
            if (!chase.TryGetValue(bot, out var state) || state.Route != route || state.Entering != entering)
            {
                if (chase.Count > 64) { chase.Clear(); }
                chase[bot] = state = new Chase { Route = route, Entering = entering, LastProgress = now };
            }
            // R20 instance: one follower's pause
            if (now < state.PauseUntil) { return false; }
            if (now >= state.NextScan || state.Index >= points.Count)
            {
                // The near-water case runs every frame. Check sight only with an active trail, at most five times a second.
                if (!entering && InSight(bot, charge))
                {
                    state.Index = -1;
                    state.NextScan = now + 0.2;
                    return false;
                }
                int best = -1, last = points.Count - 1;
                if (entering)
                {
                    while (last > 0 && points[last].Inside) { last--; }
                    last = Math.Min(last + 2, points.Count - 1);
                }
                int thin = -1;
                for (int i = last; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(points[i], bot.WorldPosition) > JoinRange * JoinRange * 4f || !Clear(bot, points[i])) { continue; }
                    if (LocalPath.Clear(bot, points[i]))
                    {
                        best = i;
                        break;
                    }
                    if (thin < 0) { thin = i; }
                }
                if (best < 0) { best = thin; }
                state.NextScan = now + ScanInterval;
                if (best != state.Index)
                {
                    state.Index = best;
                    state.Best = float.MaxValue;
                    state.LastProgress = now;
                }
            }
            if (state.Index < 0) { return false; }
            if (Hazards.HoldsBack(goTo, bot, points[state.Index]))
            {
                state.LastProgress = now;
                return true;
            }
            Vector2 direction = points[state.Index] - bot.WorldPosition;
            // A bend can put the next point behind rock even when this one is already within reach.
            if (direction.LengthSquared() < ArriveRange * ArriveRange && state.Index < points.Count - 1 &&
                (entering || (Cadence.Due(ref state.NextAdvance, now, 0.2) && Clear(bot, points[state.Index + 1]))))
            {
                state.Index++;
                state.Best = float.MaxValue;
                state.LastProgress = now;
                direction = points[state.Index] - bot.WorldPosition;
            }
            float distance = direction.Length();
            if (distance < state.Best - StuckProgress)
            {
                state.Best = distance;
                state.LastProgress = now;
            }
            else if (now - state.LastProgress > StuckTime / 2)
            {
                // Held up at an edge (a hatch, a corner): around it once, then vanilla's turn for a moment.
                state.LastProgress = now;
                state.Best = float.MaxValue;
                if (state.Around == state.Index || !Travel.Settings.Unsnag || LocalPath.Plan(bot, points[state.Index]) == null)
                {
                    state.PauseUntil = now + 4.0;
                    state.Around = -1;
                    return false;
                }
                state.Around = state.Index;
                return true;
            }
            Scooters.Drive(bot, points[state.Index], Vector2.Distance(bot.WorldPosition, charge.WorldPosition));
            if (direction.LengthSquared() > 1f) { direction = Vector2.Normalize(direction); }
            ai.SteeringManager.SteeringManual(deltaTime, direction);
            if (distance > AvoidRange) { ai.SteeringManager.SteeringAvoid(deltaTime, 3f, 0.5f); }
            return true;
        }
    }
}
