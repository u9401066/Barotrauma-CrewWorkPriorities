using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Holding on to the suit picked. Vanilla searches again from wherever the bot stands each time its trip is picked up
    /// again, and the cost goes with the walk: a chore pre-empted every few seconds ("cwp close door" under repairs) went
    /// for two suits in turns, six times in 20 s. The pick stays unless it is taken, out of reach, or another costs less
    /// than &lt;SuitChoice keep&gt; (0.6) of it.
    /// </summary>
    internal static partial class SuitChoice
    {
        /// <summary>A pick is held this long after it was last the target of a search (the trip may be pre-empted for a while).</summary>
        private const double HoldTime = 90.0;

        private static readonly Dictionary<Character, (Item Item, double At)> commits = new Dictionary<Character, (Item, double)>();

        /// <summary>The suit the bot holds on to (null: none, or no longer to be had). The smoke check reads it.</summary>
        internal static Item Committed(Character bot)
        {
            if (bot == null || !commits.TryGetValue(bot, out var c)) { return null; }
            if (Timing.TotalTime - c.At > HoldTime || !Available(bot, c.Item))
            {
                commits.Remove(bot);
                return null;
            }
            return c.Item;
        }

        /// <summary>Still to be had by this bot: there, not worn or carried by someone else, not claimed by another bot.</summary>
        internal static bool Available(Character bot, Item item) =>
            item != null && !item.Removed && item.Condition > 0f && !(item.GetRootInventoryOwner() is Character owner && owner != bot) && !bot.IsItemTakenBySomeoneElse(item);

        /// <summary>This is the bot's pick: it counts as nearer by &lt;SuitChoice keep&gt;.</summary>
        private static bool Kept(Character bot, Item item) => Settings.Keep < 1f && item != null && Committed(bot) == item;

        /// <summary>
        /// The search's target is the pick from now on; one vanilla gave up on (out of reach) is dropped, so the next search
        /// doesn't hold on to it.
        /// </summary>
        private static void Hold(Character bot, Item target, AIObjectiveFindDivingGear find)
        {
            double now = Timing.TotalTime;
            if (commits.TryGetValue(bot, out var c) && c.Item != target && find?.getDivingGear?.ignoredItems.Contains(c.Item) == true) { commits.Remove(bot); }
            if (commits.Count > 64) { commits.Clear(); }
            commits[bot] = (target, now);
        }

        /// <summary>"路程約 12 公尺、淹水 +30、沒氧氣 +15": the cost as worked out, in metres of walking (for the log).</summary>
        private static string CostText(Character bot, Item gear)
        {
            var parts = new List<string> { $"路程約 {Walk(bot, gear) / 100f:0} 公尺（上下樓算 {Vertical} 倍）" };
            var hull = (gear.RootContainer ?? gear).CurrentHull;
            if (hull != null && hull.WaterPercentage > 1f) { parts.Add(hull.WaterPercentage > 60f ? $"淹水 +{Flooded / 100f:0}" : $"積水 +{hull.WaterPercentage / 10f:0}"); }
            float air = Air(gear);
            if (air < 50f) { parts.Add(air < 10f ? $"沒氧氣 +{NoAir / 100f:0}" : $"氧氣少 +{LittleAir / 100f:0}"); }
            if (Outfit.IsReserved(gear, bot) || KeptForPlayers(gear)) { parts.Add($"別人要或留給玩家 +{Reserved / 100f:0}"); }
            return string.Join("、", parts);
        }

        /// <summary>Every bot's current pick (the smoke check reads them).</summary>
        internal static List<(Character Bot, Item Item)> Picks() => commits.Keys.ToList().Select(b => (b, Committed(b))).Where(p => p.Item2 != null).ToList();
    }
}
