using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.0.2 (&lt;ShipFixes outsideedge edgememory&gt;): a snag outside the hull is avoided by everyone for a while. On 12-17
    /// Liza Donovan spent three minutes outside K-01's lower left, and the crewmate who came to drag her got stuck in the
    /// same place: every way in she was given (the lower and upper docking hatches, the reactor room, engineering) started
    /// along the same outside waypoints #1261 → #1262 → #1263, and each time Unstuck gave the target up after 16 s, the
    /// come-aboard took the next room, and the path finder chose the same edge again. In the sub file those waypoints
    /// (file ids 1318-1320; the round's ids are 57 higher) run 0.1-0.4 m under the 25° shell plating, right under the
    /// lower-left pulse laser (whose StaticBody the swimmer has to pass). When Unstuck gives up on a bot outside, the edge it
    /// was on (the one into the node it was heading for, and on from it) becomes dear (<see cref="Penalty"/>) in the
    /// direction it was going, for every managed bot's path, for edgememory seconds: the next way in, or the drag home,
    /// goes round another way. Said once per edge.
    /// </summary>
    internal static class OutsideEdges
    {
        internal static Module Register() => new Module("船外卡點")
        {
            Reset = Reset,
            // 2.22.2 M4: the remembered-edge cost runs third inside SuitRun.PathCostPostfix (one GetNodePenalty postfix).
        };

        /// <summary>An avoided edge costs this much more (more than any lane or vanilla's lethal pressure; with no other way it is still taken).</summary>
        private const float Penalty = 2000f;

        /// <summary>One remembered edge.</summary>
        private sealed class Edge
        {
            /// <summary>Until when it is avoided.</summary>
            public double Until;
            /// <summary>How often someone gave up on it.</summary>
            public int Count;
            /// <summary>Who got stuck on it.</summary>
            public readonly HashSet<string> Bots = new HashSet<string>();
        }

        private static readonly Dictionary<(WayPoint From, WayPoint To), Edge> edges = new Dictionary<(WayPoint, WayPoint), Edge>();

        /// <summary>A new round: nothing avoided.</summary>
        public static void Reset() => edges.Clear();

        /// <summary>
        /// From <see cref="Unstuck"/> when it gives up on a bot out in the water: the edge into the node it was heading for
        /// and the one on from it are avoided (in that direction), journalled once per edge, said once by the bot.
        /// </summary>
        internal static void GaveUp(Character bot, SteeringPath path, double seconds)
        {
            if (!Fixes.OutsideEdge.On || bot == null || bot.CurrentHull != null || path == null || path.CurrentNode == null) { return; }
            double now = Timing.TotalTime;
            var current = path.CurrentNode;
            var previous = path.CurrentIndex > 0 ? path.Nodes[path.CurrentIndex - 1] : null;
            bool fresh = false;
            if (previous != null) { fresh |= Remember(previous, current, bot, now); }
            if (path.NextNode != null) { fresh |= Remember(current, path.NextNode, bot, now); }
            if (!fresh) { return; }
            // 2.22.2 (ADDENDUM §6, C8): the outside routes changed for everyone: the path cache drops its outside entries.
            ShipEvents.Publish(ShipEventKind.RouteAvoided, current.ID, 0, (float)Fixes.EdgeMemory.Value);
            string dragging = AIObjectiveOutsideRescue.TowState(bot);
            Journal.Note("卡住", $"{bot.Name} 在船外 {(previous != null ? $"#{previous.ID}→" : "")}#{current.ID}{(path.NextNode != null ? $"→#{path.NextNode.ID}" : "")} 過不去（{seconds:0} 秒）" +
                $" → {Fixes.EdgeMemory.Value:0} 秒內大家船外的路線避開這一段，改走別的入口{(string.IsNullOrEmpty(dragging) ? "" : "，拖著人的也換路")}（outsideedge）", always: true);
            Speech.Say(bot, Talk.Help, Topic.SelfRescue, Lines.Get("ship.stuck.edge", "這邊過不去，我換條路回船！"), $"cwpstuckedge{current.ID}", 120f);
        }

        /// <summary>Remembers one directed edge; true when it wasn't avoided yet.</summary>
        private static bool Remember(WayPoint from, WayPoint to, Character bot, double now)
        {
            if (from == null || to == null || (from.CurrentHull != null && to.CurrentHull != null)) { return false; }
            var key = (from, to);
            bool fresh = !edges.TryGetValue(key, out var edge) || now > edge.Until;
            if (edge == null)
            {
                if (edges.Count > 128) { edges.Clear(); }
                edge = new Edge();
                edges[key] = edge;
            }
            edge.Until = now + Fixes.EdgeMemory.Value;
            edge.Count++;
            edge.Bots.Add(bot.Name);
            return fresh;
        }

        /// <summary>IndoorsSteeringManager.GetNodePenalty: a remembered edge, in the direction a bot got stuck on it, costs <see cref="Penalty"/> more.</summary>
        internal static void NodePenaltyPostfix(IndoorsSteeringManager __instance, PathNode node, PathNode nextNode, ref float? __result)
        {
            if (edges.Count == 0 || !__result.HasValue) { return; }
            try
            {
                if (!Fixes.OutsideEdge.On || node?.Waypoint == null || nextNode?.Waypoint == null) { return; }
                if (!edges.TryGetValue((node.Waypoint, nextNode.Waypoint), out var edge) || Timing.TotalTime > edge.Until) { return; }
                var c = __instance.character;
                if (c == null || !Config.IsManagedBot(c)) { return; }
                __result += Penalty;
            }
            catch (Exception e) { ModLog.Error("OutsideEdges.NodePenalty", e); }
        }
    }
}
