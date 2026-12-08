using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The station's work through vanilla's own repairs and leak sealing (2.20.6). Vanilla already takes targets in a
    /// same-team station joined to the sub, so revealing them decides nothing about the order: here, where vanilla asks
    /// whether a device or a leak is a managed bot's target (and ranks the one in hand), a target in our station is taken
    /// only through the station gate (<see cref="HomeScope.MayWorkAt"/>: the sub's open work of the same kind first, the
    /// cap and the sub watch, no recall), unless it is life-critical (a station room with people in it, life support for
    /// them). A bot under a player's order is never held back; nothing on the sub or away is asked.
    /// </summary>
    internal static partial class Dispatch
    {
        /// <summary>
        /// The bot may repair this device: not our station's, an order to repair, or the station gate allows it (life support
        /// for people in the station is life-critical). <paramref name="quiet"/>: a picker asking about every bot.
        /// </summary>
        internal static bool MayRepairAt(Character c, Item item, bool quiet = false) =>
            item?.Submarine == null || item.Submarine != HomeScope.Station || Ordered<AIObjectiveRepairItems>(c) ||
            HomeScope.WhyNotAt(c, item.Submarine, HomeWork.Repair, DamageControl.StationLifeSupport(item), quiet) == null;

        /// <summary>The bot may seal this leak: not our station's, an order to fix leaks, or the station gate allows it.</summary>
        internal static bool MaySealAt(Character c, Gap gap) =>
            gap?.Submarine == null || gap.Submarine != HomeScope.Station || Ordered<AIObjectiveFixLeaks>(c) ||
            HomeScope.MayWorkAt(c, gap.Submarine, HomeWork.Leak, DamageControl.StationCritical(gap));

        /// <summary>
        /// The repair or weld in hand is a station target the bot may no longer take (the sub needs hands, a recall, the sub's
        /// own work of the kind opened up): its priority drops to 0 and the bot moves on (vanilla's preempting).
        /// </summary>
        internal static bool StationDenied(AIObjective objective) => objective switch
        {
            AIObjectiveRepairItem repair => !MayRepairAt(objective.character, repair.Item),
            AIObjectiveFixLeak fix => !MaySealAt(objective.character, fix.Leak),
            _ => false
        };

        /// <summary>A player ordered the bot to do this kind of work.</summary>
        private static bool Ordered<T>(Character c) where T : AIObjective =>
            (c?.AIController as HumanAIController)?.ObjectiveManager?.HasOrder<T>() == true;
    }
}
