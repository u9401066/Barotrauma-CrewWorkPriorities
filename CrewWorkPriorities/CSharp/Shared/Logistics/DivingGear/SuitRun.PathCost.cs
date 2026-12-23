using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.2 M4 (SPEC-2.22.2 §4 M4, ADDENDUM §13 C2): the one postfix of IndoorsSteeringManager.GetNodePenalty
    /// (ds_all.cs 75497 @ v1.15.40.0, called for every edge vanilla's A* weighs). Five modules patched it at the same
    /// priority; Harmony ran them in registration order (inspect.ps1 registry order of the base: StayInside, FiringLanes,
    /// OutsideEdges, SuitRun, SelfRescue), and so does this, each body on the same <c>ref</c> result in turn (a null, "no
    /// way", stays null: every body returns at once on it). Each keeps its own try and switch. While the path cache asks
    /// (<see cref="PathCache.Querying"/>) the bodies keep no memory and write no line, and StayInside's body steps aside
    /// altogether (2.22.2 review fix: its hold is per bot and the cached route must not depend on whether the representative
    /// happens to be held).
    /// </summary>
    internal static partial class SuitRun
    {
        /// <summary>Postfix of GetNodePenalty: the path costs, 2.22.2's five in the base's order and the doors nobody can open (2.26.1).</summary>
        public static void PathCostPostfix(IndoorsSteeringManager __instance, Character ___character, PathNode node, PathNode nextNode, ref float? __result)
        {
            // 2.22.2 review (spec-10, SPEC C1/M2): sampled timing of the per-edge patch.
            long sampled = Perf.SampleBegin(PathCostSlot);
            try
            {
                StayInside.NodePenaltyPostfix(__instance, nextNode, ref __result);
                FiringLanes.NodePenaltyPostfix(__instance, nextNode, ref __result);
                OutsideEdges.NodePenaltyPostfix(__instance, node, nextNode, ref __result);
                NodePenaltyPostfix(__instance, nextNode, ref __result);
                DoorControl.NodePenaltyPostfix(___character, node, nextNode, ref __result);
                // SelfRescue's body had no try of its own (an exception went into vanilla's A*): it gets one here.
                try { SelfRescue.NodePenaltyPostfix(___character, node, nextNode, ref __result); }
                catch (Exception e) { ModLog.Error("SelfRescue.NodePenalty", e); }
            }
            finally { Perf.SampleEnd(PathCostSlot, sampled); }
        }

        /// <summary>The path-cost patch's sampled time (cwp_perf, the round's perf line).</summary>
        private static readonly Perf.Slot PathCostSlot = Perf.Sampled("路徑成本（補丁，抽樣）");
    }
}
