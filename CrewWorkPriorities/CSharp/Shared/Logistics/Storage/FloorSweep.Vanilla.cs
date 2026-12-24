// 2.26.0 (play 12-23): the game's own tidying (AIObjectiveCleanupItems, and what an idle bot picks up in its room) knew none of the
// crew's rules: 38 of its 72 starts fell into a fight, the scooter the player had put down was in a bot's hands one second later, and
// what one bot was fetching others fetched too. <FloorSweep vanillawaits>: it pauses when our own chores do, and leaves alone what was
// just put down and what somebody else is putting away. A player's cleanup order goes by none of this.
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>The game's own tidying under the rules of the crew's chores (&lt;FloorSweep vanillawaits&gt;).</summary>
    internal static partial class FloorSweep
    {
        /// <summary>Who puts away what is read anew after this long (s): vanilla's filter asks for every loose thing and every bot.</summary>
        private const double CarriedFor = 1.0;

        /// <summary>When <see cref="FillCarried"/> last looked.</summary>
        private static ref double carriedAt => ref Mine.carriedAt;

        /// <summary>The switch, with the sweep on (without its floor scan nobody knows how long a thing has lain there).</summary>
        private static bool VanillaKeepsRules => Settings.Enabled && Settings.VanillaWaits && Config.Enabled && Config.IsAuthority;

        /// <summary>Vanilla's tidying pauses with the crew's own chores: a fight, boarders, damage control (PriorityRules).</summary>
        internal static bool VanillaPaused => VanillaKeepsRules && !ShipMode.Gate(ShipGate.Chores);

        /// <summary>
        /// Why vanilla's tidying leaves <paramref name="item"/> alone for this bot now, in words (null: it may take it). Not the whole
        /// due list of the sweep: some of it waits for minutes, and then nobody would take it. Loot the player drops for the crew is
        /// still taken, once his hold is over.
        /// </summary>
        private static string LeavesAlone(Item item, Character bot, double now)
        {
            if (!VanillaKeepsRules || !Config.IsManagedBot(bot) || ByOrder(item, bot)) { return null; }
            if (!ShipMode.Gate(ShipGate.Chores)) { return "現在不收東西"; }
            if (item.ParentInventory != null) { return null; }
            return JustPutDown(item, now) ? "剛放下的" : OthersCarry(item, bot, now) ? "別人在收了" : null;
        }

        /// <summary>
        /// A player's word: he told the bot to clean up, or marked the thing for the deconstructor. The order to deconstruct asks this
        /// same filter of vanilla's; its tidying refuses a marked thing earlier, so one that gets here is always that order's.
        /// </summary>
        private static bool ByOrder(Item item, Character bot) =>
            Item.DeconstructItems.Contains(item) || (bot.AIController as HumanAIController)?.ObjectiveManager.HasOrder<AIObjectiveCleanupItems>() == true;

        /// <summary>
        /// It has lain there for less than &lt;FloorSweep settle&gt;, or a player had it in hand within &lt;HomeFixes playerhold&gt;. What the floor scan (every
        /// 4 s) hasn't seen yet was put down since: when it is a thing the scan looks after, in a place it looks at.
        /// </summary>
        private static bool JustPutDown(Item item, double now)
        {
            if (Settings.Settle <= 0f) { return false; }
            if (Ownership.PlayerTouchedWithin(item, System.Math.Max(Settings.Settle, Fixes.PlayerHold.Value))) { return true; }
            if (looseSince.TryGetValue(item, out double since)) { return now - since < Settings.Settle; }
            return (WorldState.IsCrewSub(item.Submarine) || (HomeScope.Joined && item.Submarine == HomeScope.Station)) && Candidate(item, inBag: false);
        }

        /// <summary>Another bot is on its way with it or for it: a trip of its own, or the sweep's run.</summary>
        private static bool OthersCarry(Item item, Character bot, double now)
        {
            if (now - carriedAt >= CarriedFor) { FillCarried(); }
            return (carriedNow.TryGetValue(item, out var who) && who != bot) || (BoardJobs.Holder(KeyOf(item)) is Character sweeper && sweeper != bot);
        }

        /// <summary>
        /// Why an attempt of vanilla's under way should stop (null: it goes on). Its loop keeps a target it knows although the filter
        /// refuses it by now (Ref R166), so the filter alone doesn't hold for what lay there before. Only what vanilla started itself
        /// (its loop, or the idle bot's look around its room), and not when the attempt already looks for a second cabinet: the thing
        /// lies there because it put it down itself.
        /// </summary>
        private static string StopsFor(AIObjectiveManager manager, AIObjectiveCleanupItem attempt, Character bot, double now) =>
            manager.CurrentObjective is AIObjectiveCleanupItems or AIObjectiveIdle && attempt.ignoredContainers.Count == 0 ? LeavesAlone(attempt.item, bot, now) : null;
    }
}
