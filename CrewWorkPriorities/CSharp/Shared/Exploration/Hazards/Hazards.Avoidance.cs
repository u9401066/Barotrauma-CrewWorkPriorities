using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Keeping out of them, and getting out of one.</summary>
    internal static partial class Hazards
    {
        /// <summary>The hazard at a place, for this character (null: none, or only a mild one).</summary>
        internal static Hazard At(Character c, Vector2 world, Hull hull)
        {
            if (hazards.Count == 0) { return null; }
            foreach (var h in hazards)
            {
                if (!h.Mild && (h.For == null || h.For(c)) && h.Covers(world, hull)) { return h; }
            }
            return null;
        }

        private static bool Mildly(Vector2 world, Hull hull)
        {
            foreach (var h in hazards) { if (h.Mild && h.Covers(world, hull)) { return true; } }
            return false;
        }

        internal static Hazard At(Character c) => At(c, c.WorldPosition, c.CurrentHull);

        /// <summary>What the stretch between two path nodes costs more (into a hazard; moving on inside one only a little).</summary>
        internal static float Cost(Character c, WayPoint from, WayPoint to)
        {
            if (hazards.Count == 0 || to?.Submarine == null || c == null || !c.IsBot || !Sides.IsCrew(c)) { return 0f; }
            // 2.22.2 M4: a loop, not a closure per path edge (this runs for every edge vanilla's A* weighs).
            bool any = false;
            foreach (var h in hazards) { if (h.Site == to.Submarine) { any = true; break; } }
            if (!any) { return 0f; }
            var ahead = At(c, to.WorldPosition, to.CurrentHull);
            // A few metres' detour, not the long way round.
            if (ahead == null) { return Mildly(to.WorldPosition, to.CurrentHull) ? MildCost : 0f; }
            return from != null && At(c, from.WorldPosition, from.CurrentHull) == ahead ? WayCost / 20f : WayCost;
        }

        /// <summary>
        /// Its next steps go into a hazard: stops where it is. Following someone it waits as long as it takes; on its own
        /// way (out of there, to a patient) it goes through after a while unless that kills. With little air left it goes.
        /// </summary>
        internal static bool HoldsBack(AIObjectiveGoTo goTo, Character bot)
        {
            if (!Settings.Enabled) { return false; }
            if (TooDeep(goTo, bot)) { return true; }
            if (hazards.Count == 0 || bot.AIController is not HumanAIController ai) { return false; }
            // Aboard: where it is going is in one, and it is nearly there (the last steps are made without a path).
            if (goTo.Target is ISpatialEntity goal && Vector2.DistanceSquared(goal.WorldPosition, bot.WorldPosition) < 500f * 500f && At(bot) == null &&
                At(bot, goal.WorldPosition, Hull.FindHull(goal.WorldPosition, bot.CurrentHull, useWorldCoordinates: true)) is Hazard there && there.Aboard)
            {
                return Stop(goTo, bot, there);
            }
            var path = ai.PathSteering?.CurrentPath;
            if (ai.SteeringManager != ai.PathSteering || path == null || path.Unreachable || path.Finished || path.CurrentNode == null) { return false; }
            // Already in it: getting out is another matter.
            if (At(bot) != null) { return false; }
            Hazard ahead = null;
            foreach (var node in new[] { path.CurrentNode, path.NextNode })
            {
                if (node == null || Vector2.DistanceSquared(node.WorldPosition, bot.WorldPosition) > 500f * 500f) { continue; }
                ahead ??= At(bot, node.WorldPosition, node.CurrentHull);
            }
            return ahead != null && Stop(goTo, bot, ahead);
        }

        /// <summary>The same for a place it is steered to (along someone's route).</summary>
        internal static bool HoldsBack(AIObjectiveGoTo goTo, Character bot, Vector2 place)
        {
            if (!Settings.Enabled || hazards.Count == 0 || At(bot) != null) { return false; }
            // Everything on the next stretch, not only where it ends: one swam straight through the middle.
            Vector2 from = bot.WorldPosition, way = place - from;
            float length = Math.Min(way.Length(), StretchAhead);
            if (length < 1f) { return false; }
            way.Normalize();
            for (float d = Math.Min(StretchStep, length); d <= length; d += StretchStep)
            {
                Vector2 at = from + way * d;
                if (At(bot, at, Hull.FindHull(at, bot.CurrentHull, useWorldCoordinates: true)) is Hazard ahead) { return Stop(goTo, bot, ahead); }
            }
            return false;
        }

        private const float StretchAhead = 600f;
        private const float StretchStep = 100f;

        private static bool Stop(AIObjectiveGoTo goTo, Character bot, Hazard ahead)
        {
            double now = Timing.TotalTime;
            if (!waits.TryGetValue(bot, out var wait) || wait.Key != ahead.Key || now - wait.Last > 5.0)
            {
                double pass = wait?.PassUntil ?? 0.0;
                waits[bot] = wait = new Wait { Key = ahead.Key, Since = now, PassUntil = wait != null && wait.Key == ahead.Key ? pass : 0.0 };
                if (now >= wait.PassUntil)
                {
                    holds++;
                    string place = Storage.HullName(ahead.Hull ?? Hull.FindHull(ahead.World, null, useWorldCoordinates: true));
                    Log.Line($"[CWP 危害] {bot.Name} 停在 {Storage.HullName(bot.CurrentHull)}：前面的 {place} {ahead.Reason}", Color.Orange);
                    if (goTo.IsFollowOrder && goTo.Target is Character lead)
                    {
                        Speech.Say(bot, Talk.Alert, Topic.Escort, $"{lead.DisplayName}，{place}有{ahead.Reason}，我過不去，在這裡等你！", $"cwphazardhold{bot.ID}", 45f);
                    }
                }
            }
            wait.Last = now;
            // R20 instance: one bot's wait at a hazard
            if (now < wait.PassUntil) { return false; }
            if (ahead.Aboard)
            {
                // Our own sub: through it only with a reason that has a clock; other work gives this trip up.
                if (Justified(bot, out string why, ahead))
                {
                    wait.PassUntil = now + PassTime;
                    Log.Line($"[CWP 危害] {bot.Name} 穿過 {ahead.Reason} 的範圍：{why}", Color.Orange);
                    return false;
                }
                if (now - wait.Since > AboardWait)
                {
                    // The same wait goes on (no "stops at" line again when the job sends it straight back).
                    wait.Since = now;
                    DropTrip(goTo, bot, ahead);
                }
                bot.AIController.SteeringManager.Reset();
                return true;
            }
            bool desperate = bot.IsLowInOxygen || (DivingGear.WornDivingGear(bot, out float tank) != null && tank < 10f);
            if (!ahead.Lethal && (desperate || (!goTo.IsFollowOrder && now - wait.Since > WaitLimit)))
            {
                wait.PassUntil = now + PassTime;
                Log.Line($"[CWP 危害] {bot.Name} 沒有別的路{(desperate ? "、氧氣快沒了" : "")} → 穿過去（{ahead.Reason}）", Color.Orange);
                return false;
            }
            bot.AIController.SteeringManager.Reset();
            return true;
        }

        /// <summary>Standing at the edge of something right now (not stuck).</summary>
        internal static bool IsHolding(Character bot) => waits.TryGetValue(bot, out var wait) && Timing.TotalTime - wait.Last < 1.0 && Timing.TotalTime >= wait.PassUntil;

        /// <summary>In the water, the way leads deeper than its suit takes: no farther down.</summary>
        private static bool TooDeep(AIObjectiveGoTo goTo, Character bot)
        {
            if (!Settings.Pressure || Level.Loaded == null || goTo.Target == null || bot.IsImmuneToPressure || bot.PressureProtection <= 0f) { return false; }
            if (bot.CurrentHull != null && bot.CurrentHull.LethalPressure <= 0f) { return false; }
            Vector2 target = goTo.Target.WorldPosition;
            float limit = bot.PressureProtection - Settings.DepthMargin;
            if (target.Y >= bot.WorldPosition.Y || Level.Loaded.GetRealWorldDepth(target.Y) <= limit || Level.Loaded.GetRealWorldDepth(bot.WorldPosition.Y) <= limit - 10f) { return false; }
            double now = Timing.TotalTime;
            if (!depthCalled.TryGetValue(bot, out double last) || now - last > CallInterval)
            {
                depthCalled[bot] = now;
                holds++;
                Log.Line($"[CWP 危害] {bot.Name} 在深度 {Level.Loaded.GetRealWorldDepth(bot.WorldPosition.Y):0} 停下：潛水衣只撐到 {bot.PressureProtection:0}", Color.Orange);
                Speech.Say(bot, Talk.Alert, Topic.Escort, $"{Travel.LeaderName(bot)}，再下去我的潛水衣會撐不住（最多 {bot.PressureProtection:0} 公尺），我在這裡等你。", $"cwpdepth{bot.ID}", 60f);
            }
            bot.AIController.SteeringManager.Reset();
            return true;
        }

        /// <summary>Through the waypoints, the nearest place out of every hazard (null: none near).</summary>
        internal static WayPoint SafeSpot(Character bot)
        {
            var start = WayPoint.WayPointList.Where(w => !w.Removed && w.Submarine == bot.Submarine && w.CurrentHull != null && (bot.CurrentHull == null || w.CurrentHull == bot.CurrentHull))
                .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, bot.WorldPosition)).FirstOrDefault();
            if (start == null) { return null; }
            var cost = new Dictionary<WayPoint, float> { [start] = 0f };
            var done = new HashSet<WayPoint>();
            var queue = new PriorityQueue<WayPoint, float>();
            queue.Enqueue(start, 0f);
            // Between a ruin's modules some waypoints are in no room: a way through, not a place to wait.
            bool ruin = bot.Submarine?.Info?.IsRuin == true;
            WayPoint second = null;
            while (queue.TryDequeue(out var node, out _) && done.Count < 150)
            {
                if (!done.Add(node)) { continue; }
                if (node.CurrentHull != null && node.Ladders == null && node.ConnectedDoor == null)
                {
                    if (Safe(bot, node)) { return node; }
                    // Out of it but close to the edge: better than staying, if there's nothing else.
                    if (second == null && At(bot, node.WorldPosition, node.CurrentHull) == null) { second = node; }
                }
                foreach (var next in node.linkedTo.OfType<WayPoint>())
                {
                    if (next.Removed || next.Submarine != bot.Submarine || (next.CurrentHull == null && !ruin) || done.Contains(next) || !next.IsTraversable) { continue; }
                    if (next.ConnectedDoor is Door door && !door.CanBeTraversed && DoorControl.FindButton(door, bot, node.CurrentHull) == null) { continue; }
                    float d = cost[node] + Vector2.Distance(node.WorldPosition, next.WorldPosition);
                    if (cost.TryGetValue(next, out float known) && known <= d) { continue; }
                    cost[next] = d;
                    queue.Enqueue(next, d);
                }
            }
            return second;
        }

        private static bool Safe(Character bot, WayPoint node)
        {
            foreach (var h in hazards)
            {
                if (h.Mild || (h.For != null && !h.For(bot))) { continue; }
                if (h.Covers(node.WorldPosition, node.CurrentHull)) { return false; }
                if (h.Hull == null && !h.Sight && Vector2.DistanceSquared(h.World, node.WorldPosition) < (h.Radius + SafeMargin) * (h.Radius + SafeMargin)) { return false; }
            }
            return true;
        }

        internal static void Escaping(Character bot, Hazard hazard, WayPoint to)
        {
            escapes++;
            Log.Line($"[CWP 危害] {bot.Name} 在 {hazard.Reason}裡 → 退到 {Storage.HullName(to.CurrentHull)}", Color.Orange);
            Speech.Say(bot, Talk.Alert, Topic.Escort, $"這裡{hazard.Reason}，我先退出去！", $"cwphazardout{bot.ID}", 30f, fresh: true);
        }
    }
}
