using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Out of a site before going anywhere else.</summary>
    internal static partial class Travel
    {
        /// <summary>The goal is outside the site the bot is in, too far for vanilla to find by itself.</summary>
        private static bool Outside(AIObjectiveGoTo goTo, Character bot)
        {
            var target = goTo.Target;
            if (goTo.Abandon || target == null || target is Gap || !WorldState.IsSite(bot.Submarine)) { return false; }
            var to = target is Character c ? (c.CurrentHull ?? c.AnimController?.CurrentHull)?.Submarine : target.Submarine;
            if (to == bot.Submarine || (to != null && bot.Submarine.IsConnectedTo(to))) { return false; }
            if (to == null && Vector2.DistanceSquared(target.WorldPosition, bot.WorldPosition) < GapSeek * GapSeek) { return false; }
            // Not into the water without a suit: find safety and the gear come first.
            return bot.IsImmuneToPressure || HumanAIController.HasDivingSuit(bot, 0f, requireOxygenTank: false);
        }

        private static bool LeaveFirst(AIObjectiveGoTo goTo, Character bot)
        {
            if (!Outside(goTo, bot)) { return false; }
            var exit = exits.GetOrCreateValue(goTo);
            double now = Timing.TotalTime;
            if (exit.Leave != null && !goTo.SubObjectives.Contains(exit.Leave)) { exit.Leave = null; }
            if (exit.Leave != null || now < exit.Retry || goTo.SubObjectives.Any()) { return false; }
            var site = bot.Submarine;
            string where = goTo.Target is Character c ? c.Name : goTo.Target is Hull h ? Storage.HullName(h) : "目的地";
            goTo.TryAddSubObjective(ref exit.Leave,
                () => new AIObjectiveLeaveSub(bot, goTo.objectiveManager, () => goTo.Target?.WorldPosition ?? bot.WorldPosition,
                    () => Trail.EntryInto(bot, site), $"要去的{where}不在{site.Info?.Name ?? "這裡"}", () => Outside(goTo, bot)),
                onCompleted: () => goTo.RemoveSubObjective(ref exit.Leave),
                onAbandon: () =>
                {
                    goTo.RemoveSubObjective(ref exit.Leave);
                    exit.Retry = Timing.TotalTime + LeaveRetry;
                });
            leaves++;
            return exit.Leave != null;
        }

        /// <summary>
        /// Postfix of AIObjectiveGoTo.SeekGaps. A follow takes the nearest opening of any sub that lies towards the one it
        /// follows: out of a wreck with our sub beyond it, that is the opening it just came out of, back in and out again
        /// for minutes. From the water only openings of the sub the goal is in (or docked to it).
        /// </summary>
        public static void SeekGapsPostfix(AIObjectiveGoTo __instance)
        {
            try
            {
                var gap = __instance.TargetGap;
                var bot = __instance.character;
                if (gap?.Submarine == null || !Settings.Leave || !Config.Enabled || !Config.IsAuthority || bot == null || bot.CurrentHull != null || !Config.IsManagedBot(bot)) { return; }
                var to = __instance.Target?.Submarine;
                if (gap.Submarine != to && (to == null || !to.IsConnectedTo(gap.Submarine))) { __instance.TargetGap = null; }
            }
            catch (Exception e) { ModLog.Error("Travel.SeekGaps", e); }
        }
    }
}
