using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The tether's rule in the executor (critique 0 #3): vanilla's own loops without a CWP target filter (pumps, batteries,
    /// operating devices, a go-to) can't pull a tethered bot (the reactor warden) beyond its leash and back: such an
    /// objective no lease holds is capped below the warden's Near band. A patient is never capped here (a life is excepted;
    /// the rescue loops have their own tether filter with the life clock).
    /// </summary>
    internal static partial class Executor
    {
        /// <summary>The cap for a tethered bot's unleased work beyond its leash (below the warden's Near band, 15).</summary>
        public const float TetherCap = 14f;

        /// <summary>Rule 2: a tethered bot's top-level objective whose target room is beyond the leash → min(ruled, <see cref="TetherCap"/>).</summary>
        private static bool CapBeyondLeash(AIObjective objective, Character bot, AIObjectiveManager manager, float vanilla, float ruled, ref WorkKind kind, out float priority)
        {
            priority = ruled;
            if (Untouched(objective, bot, manager, vanilla, ruled)) { return false; }
            var tether = Leases.TetherOf(bot);
            if (tether == null) { return false; }
            kind = tether.Kind;
            if (ruled <= TetherCap || !WorkBoard.IsOn(kind) || !manager.Objectives.Contains(objective)) { return false; }
            var hull = TargetHull(objective, depth: 0);
            if (hull == null || !Roster.TetherBlocks(bot, hull)) { return false; }
            priority = TetherCap;
            return true;
        }

        /// <summary>
        /// The room an objective's work is in: an operated or repaired item's, a go-to target's, a leak's, a fire's, an item to
        /// clean up; for a loop or a chain, its current sub-objective's. Null: none, or a patient (never capped).
        /// </summary>
        internal static Hull TargetHull(AIObjective objective, int depth)
        {
            switch (objective)
            {
                case null:
                    return null;
                case AIObjectiveRescue:
                case AIObjectiveRescueAll:
                case AIObjectiveFindSafety:
                case AIObjectiveCombat:
                case AIObjectiveIdle:
                    return null;
                case AIObjectiveOperateItem operate:
                    return operate.Component?.Item?.CurrentHull;
                case AIObjectiveRepairItem repair:
                    return repair.Item?.CurrentHull;
                case AIObjectiveFixLeak leak:
                    return LeakHull(leak.Leak);
                case AIObjectiveExtinguishFire fire:
                    return fire.targetHull;
                case AIObjectiveCleanupItem cleanup:
                    return cleanup.item?.CurrentHull;
                case AIObjectiveGoTo go:
                    return go.Target switch
                    {
                        Hull h => h,
                        Item i => i.CurrentHull,
                        Character c => c.CurrentHull,
                        _ => null,
                    };
            }
            if (depth >= 2) { return null; }
            return TargetHull(objective.CurrentSubObjective, depth + 1);
        }

        /// <summary>The room a leak lets water into (or the first room it touches).</summary>
        private static Hull LeakHull(Gap gap)
        {
            if (gap == null) { return null; }
            if (gap.FlowTargetHull != null) { return gap.FlowTargetHull; }
            foreach (var e in gap.linkedTo)
            {
                if (e is Hull h) { return h; }
            }
            return null;
        }
    }
}
