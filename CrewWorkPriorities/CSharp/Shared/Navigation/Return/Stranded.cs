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
    /// preferring a room with a door to the sea (the way in). 2.20.7: also a bot standing idle in a room of a site (a
    /// wreck, ruin, beacon station…): vanilla's idle never looks for a room outside its own sub and skips wrecks and ruins
    /// altogether, so an escort dismissed in a wreck stood there for 2 and 6 minutes, the second time at 20 % air.
    /// </summary>
    internal static class Stranded
    {
        internal static Module Register() => new Module("自動回船") { Tick = Update, Reset = Reset };

        private const double Grace = 4.0;
        private const double Retry = 10.0;

        private static readonly Dictionary<Character, double> outsideSince = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> idleSince = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> retry = new Dictionary<Character, double>();

        /// <summary>Forgets who was out or idle since when.</summary>
        public static void Reset()
        {
            outsideSince.Clear();
            idleSince.Clear();
            retry.Clear();
        }

        /// <summary>Called per bot from <see cref="Heartbeat.SortObjectivesPrefix"/>.</summary>
        public static void Update(AIObjectiveManager manager, Character bot)
        {
            if (!Config.IsAuthority || !Config.Enabled || !Config.IsManagedBot(bot) || bot.IsIncapacitated) { return; }
            double now = Timing.TotalTime;
            if (bot.CurrentHull != null && InSite(bot.Submarine))
            {
                outsideSince.Remove(bot);
                SiteIdle(manager, bot, now);
                return;
            }
            idleSince.Remove(bot);
            if (bot.CurrentHull != null || bot.Submarine != null || Submarine.MainSub == null)
            {
                outsideSince.Remove(bot);
                return;
            }
            if (!outsideSince.TryGetValue(bot, out double since))
            {
                outsideSince[bot] = now;
                return;
            }
            if (now - since < Grace || (retry.TryGetValue(bot, out double next) && now < next)) { return; }
            // Out there for a reason: an escort with its charge, a rescue, cutting its way in, a player order.
            if (Busy(manager, bot)) { return; }
            var findSafety = manager.GetObjective<AIObjectiveFindSafety>();
            // Vanilla doesn't want it inside (a fight, a rescue in the water), or has a room in mind and is on its way.
            if (findSafety == null || findSafety.Priority <= 0f) { return; }
            if (findSafety.currentSafeHull != null && !findSafety.cannotFindSafeHull && findSafety.SubObjectives.Any()) { return; }
            retry[bot] = now + Retry;
            // V1 reflex: a stranded bot comes aboard (self-safety, 2.22.10 C0 tag)
            manager.AddObjective(new AIObjectiveComeAboard(bot, manager));
            Log.Line($"[CWP 回船] {bot.Name} 在船外 {now - since:0} 秒、找不到「安全」的房間 → 直接回主艦（有水或有敵人的房間也比待在海裡好）", Color.LightBlue);
            Speech.Say(bot, Talk.Report, Topic.Return, "我在外面太久了，先回船上。", "cwpstranded", 120f);
        }

        /// <summary>
        /// A sub whose rooms count as a site for coming home: a wreck, ruin, beacon station, another or abandoned sub or
        /// outpost; never home (the sub, our station joined to it), a friendly outpost (vanilla's idle works there) nor our
        /// own shuttle or drone out on a trip (<see cref="Escort.IsOwnVessel"/>: its riders would swim off mid-trip).
        /// </summary>
        internal static bool InSite(Submarine sub) => Abroad(sub) && !Escort.IsOwnVessel(sub);

        /// <summary>
        /// A sub out there that isn't home nor a friendly outpost: a site (<see cref="InSite"/>) or our own shuttle or drone
        /// out on a trip. Its closed sea doors are opened from the water when following someone in (<see cref="Travel"/>).
        /// </summary>
        internal static bool Abroad(Submarine sub) => sub != null && WorldState.IsSite(sub) && !HomeScope.IsHome(sub);

        /// <summary>Out there or in a site for a reason: an escort with its charge, a rescue, a breach, an order (site work, hauling), a salvage trip, coming aboard already.</summary>
        private static bool Busy(AIObjectiveManager manager, Character bot) =>
            (Escort.Of(manager) is AIObjectiveEscort escort && !escort.OnStandby && !escort.Idle) ||
            OutsideRescue.IsRescuer(bot) || SelfRescue.IsBreaching(bot) || Escort.HasActiveOrders(manager) ||
            SiteWork.Of(bot) != null || Haul.Of(bot) != null || WreckSalvage.OnTrip(bot) || manager.Objectives.Any(o => o is AIObjectiveComeAboard);

        /// <summary>
        /// Doing nothing: vanilla's idle (which never leaves a wreck or ruin), or find safety, which in a site only ever looks
        /// at the site's own rooms (it flapped with idle six times in 30 s there). Anything else it does there (salvage, a
        /// fight, a mission's task, a repair) is work and keeps it.
        /// </summary>
        private static bool Idling(AIObjectiveManager manager) => manager.CurrentObjective is null or AIObjectiveIdle or AIObjectiveFindSafety;

        private static void SiteIdle(AIObjectiveManager manager, Character bot, double now)
        {
            float wait = Travel.Settings.SiteIdle;
            if (wait <= 0f || Busy(manager, bot) || !Idling(manager))
            {
                idleSince.Remove(bot);
                return;
            }
            if (!idleSince.TryGetValue(bot, out double since))
            {
                idleSince[bot] = now;
                return;
            }
            if (now - since < wait || (retry.TryGetValue(bot, out double next) && now < next)) { return; }
            idleSince.Remove(bot);
            SendHome(manager, bot, $"在{bot.Submarine?.Info?.Name ?? "這個地點"}裡沒事做 {now - since:0} 秒", "這裡沒我的事了，我先回船上。");
        }

        /// <summary>Idle in a site this long so far (the smoke check reads it); 0 if not idling there.</summary>
        internal static double IdleFor(Character bot) => idleSince.TryGetValue(bot, out double since) ? Timing.TotalTime - since : 0.0;

        /// <summary>
        /// Home now: adds the come-aboard (unless one runs already) and says why, "[CWP 回船] X 被解除陪同 → 回主艦". It gets
        /// out of the site on its own (<see cref="Travel"/>'s leave-first) and swims home along the recorded route.
        /// </summary>
        internal static bool SendHome(AIObjectiveManager manager, Character bot, string why, string say)
        {
            if (manager == null || bot == null || bot.IsDead || manager.Objectives.Any(o => o is AIObjectiveComeAboard)) { return false; }
            retry[bot] = Timing.TotalTime + Retry;
            // V1 reflex: the bot's own way back aboard (self-safety, stranded outside or sent home by a feature's safety rule)
            manager.AddObjective(new AIObjectiveComeAboard(bot, manager));
            Log.Line($"[CWP 回船] {bot.Name} {why} → 回主艦", Color.LightBlue);
            Speech.Say(bot, Talk.Report, Topic.Return, say, $"cwpsitehome{bot.ID}", 60f);
            return true;
        }
    }
}
