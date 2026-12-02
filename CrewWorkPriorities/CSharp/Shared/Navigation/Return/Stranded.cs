using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A bot left out in the water with nothing to do there (an escort dismissed outside, a fight that carried it out)
    /// relies on vanilla's find safety, which only heads for a room it rates safe. With the sub boarded or flooding no
    /// room is, so the bot floats outside for minutes. Here such a bot (suited or not) heads for the nearest room of our
    /// sub anyway — inside, even a wet room or one with an intruder is better than the open sea with monsters around —
    /// preferring a room with a door to the sea (the way in).
    /// </summary>
    internal static class Stranded
    {
        internal static Module Register() => new Module("自動回船") { Tick = Update, Reset = Reset };

        private const double Grace = 4.0;
        private const double Retry = 10.0;

        private static readonly Dictionary<Character, double> outsideSince = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> retry = new Dictionary<Character, double>();

        public static void Reset()
        {
            outsideSince.Clear();
            retry.Clear();
        }

        /// <summary>Called per bot from <see cref="Heartbeat.SortObjectivesPrefix"/>.</summary>
        public static void Update(AIObjectiveManager manager, Character bot)
        {
            if (!Config.IsAuthority || !Config.Enabled || !Config.IsManagedBot(bot) || bot.IsIncapacitated) { return; }
            if (bot.CurrentHull != null || bot.Submarine != null || Submarine.MainSub == null)
            {
                outsideSince.Remove(bot);
                return;
            }
            double now = Timing.TotalTime;
            if (!outsideSince.TryGetValue(bot, out double since))
            {
                outsideSince[bot] = now;
                return;
            }
            if (now - since < Grace || (retry.TryGetValue(bot, out double next) && now < next)) { return; }
            // Out there for a reason: an escort with its charge, a rescue, cutting its way in, a player order.
            if (Escort.Of(manager) is AIObjectiveEscort escort && !escort.OnStandby && !escort.Idle) { return; }
            if (OutsideRescue.IsRescuer(bot) || SelfRescue.IsBreaching(bot) || Escort.HasActiveOrders(manager)) { return; }
            if (manager.Objectives.Any(o => o is AIObjectiveComeAboard)) { return; }
            var findSafety = manager.GetObjective<AIObjectiveFindSafety>();
            // Vanilla doesn't want it inside (a fight, a rescue in the water), or has a room in mind and is on its way.
            if (findSafety == null || findSafety.Priority <= 0f) { return; }
            if (findSafety.currentSafeHull != null && !findSafety.cannotFindSafeHull && findSafety.SubObjectives.Any()) { return; }
            retry[bot] = now + Retry;
            manager.AddObjective(new AIObjectiveComeAboard(bot, manager));
            DebugConsole.NewMessage($"[CWP 回船] {bot.Name} 在船外 {now - since:0} 秒、找不到「安全」的房間 → 直接回主艦（有水或有敵人的房間也比待在海裡好）", Color.LightBlue);
            Speech.Say(bot, Talk.Report, Topic.Return, "我在外面太久了，先回船上。", "cwpstranded", 120f);
        }
    }
}
