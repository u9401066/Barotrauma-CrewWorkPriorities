using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.20.7's overhaul in vanilla's repairs (who and what: <see cref="Upkeep"/>, Logistics/Upkeep/Upkeep.Overhaul.cs).
    /// Vanilla's AIObjectiveRepairItems.IsValidTarget refuses a device that is "nearly full" (no part below its repair
    /// threshold) unless it is already being repaired; for the one bot the overhaul gave the device to, that check alone is
    /// passed over (every other vanilla check is asked again here, CWP's own filters follow in the same postfix). Its repair
    /// job then ranks like the profile's repair work (PriorityRules), so a last postfix brings it down to the overhaul's
    /// band while the devices it has are all overhauls: a real repair, an order, or a device below the threshold keep
    /// their rank.
    /// </summary>
    internal static partial class RepairRules
    {
        /// <summary>
        /// The bot was given this device for an overhaul, and vanilla's other checks pass: viable (not burning, no enemy in
        /// the room, allowed in that sub), the skill this repair job is for, and nobody better on it already.
        /// </summary>
        private static bool OverhaulTarget(AIObjectiveRepairItems loop, Item item)
        {
            var character = loop.character;
            if (item == null || character == null || !Upkeep.Overhauls(character, item)) { return false; }
            if (loop.objectiveManager == null || loop.objectiveManager.IsOrder(loop)) { return false; }
            if (character.AIController is not HumanAIController ai) { return false; }
            if (!AIObjectiveRepairItems.ViableForRepair(item, character, ai, loop.AllowInAnySub, loop.AllowInFriendlySubs)) { return false; }
            if (!loop.RelevantSkill.IsEmpty && !item.Repairables.Any(r => r.RequiredSkills.Any(s => s.Identifier == loop.RelevantSkill))) { return false; }
            return !AIObjectiveRepairItems.IsItemRepairedByAnother(character, item);
        }

        /// <summary>
        /// Last postfix of <see cref="AIObjective.CalculatePriority"/>: the autonomous repair job of a bot on an overhaul, whose
        /// targets are all overhauls (nothing below vanilla's threshold), ranks at &lt;Upkeep overhaulpriority&gt; (a little
        /// more while the bot is at it, so it doesn't drop the wrench for an equal chore), never above what it had.
        /// </summary>
        public static void OverhaulPriorityPostfix(AIObjective __instance, ref float __result)
        {
            if (__instance is not AIObjectiveRepairItems loop || __result <= 0f) { return; }
            try
            {
                if (!Config.Enabled || !Config.IsAuthority || !Upkeep.Overhauling(loop.character)) { return; }
                var manager = loop.objectiveManager;
                if (manager == null || manager.IsOrder(loop) || loop.Targets.Count == 0 || !loop.Targets.All(Upkeep.OnlyOverhaul)) { return; }
                bool atIt = loop.Targets.Any(t => AIObjectiveRepairItem.IsRepairing(loop.character, t));
                float band = Upkeep.Settings.OverhaulPriority + (atIt ? 2f : 0f);
                if (__result > band) { PriorityRules.Set(loop, ref __result, band); }
            }
            catch (Exception e) { ModLog.Error("RepairRules.OverhaulPriority", e); }
        }
    }
}
