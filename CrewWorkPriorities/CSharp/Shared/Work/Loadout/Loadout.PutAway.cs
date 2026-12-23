using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a bot put into the cabinets to have room outside (a miner, an escort who gathers; 2.26.1): "back again after the trip". The order
    /// over, the restock pass fetches what the profile lists, and the outfit rating picks the clothes. The first scan home starts them fresh
    /// (a wait left from an earlier trip kept a tool away for up to eight minutes), and one line says what is back and what isn't, and why.
    /// </summary>
    internal static partial class Loadout
    {
        /// <summary>Not back this long (s) after the order: said as it is.</summary>
        private const double BackWithin = 120.0;

        /// <summary>One bot's things in the cabinets, and since when it is home for good (NaN: still on the order).</summary>
        private sealed class PutAway
        {
            public readonly HashSet<Item> Items = new HashSet<Item>();
            public double Home = double.NaN;
        }

        private static Dictionary<Character, PutAway> putAway => Mine.putAway;

        /// <summary>The bot puts these away for a trip outside.</summary>
        internal static void NotePutAway(Character bot, IEnumerable<Item> items)
        {
            if (!putAway.TryGetValue(bot, out var away)) { putAway[bot] = away = new PutAway(); }
            away.Items.UnionWith(items);
            away.Home = double.NaN;
        }

        /// <summary>From the restock pass: the trip's order over, its things are due again.</summary>
        private static void AfterTrip(Character bot, Profile profile, TaskSpawner.BotState state, double now)
        {
            if (putAway.Count == 0 || !putAway.TryGetValue(bot, out var away) || Escort.Of(bot) != null || Haul.Of(bot) is { Resting: false }) { return; }
            if (double.IsNaN(away.Home))
            {
                away.Home = now;
                foreach (var pair in state.Gear)
                {
                    if (pair.Value.Objective != null || pair.Key.fill || !away.Items.Any(pair.Key.entry.Matches)) { continue; }
                    pair.Value.NextTry = now;
                    pair.Value.Failures = 0;
                }
            }
            var missing = away.Items.Where(i => i.GetRootInventoryOwner() != bot && !Replaced(bot, profile, i)).ToList();
            if (missing.Count > 0 && now - away.Home < BackWithin) { return; }
            putAway.Remove(bot);
            string back = string.Join("、", away.Items.Except(missing).Select(i => i.Name).Distinct());
            string rest = string.Join("、", missing.Select(i => $"{i.Name}（{WhyAway(bot, profile, i)}）"));
            Log.Detail(LogArea.Logistics, $"[CWP 裝備] {bot.Name} 出去前收起來的東西：{(back.Length > 0 ? $"補回 {back}" : "")}{(back.Length > 0 && rest.Length > 0 ? "；" : "")}{(rest.Length > 0 ? $"沒補回 {rest}" : "")}",
                missing.Any(i => EntryOf(bot, profile, i) != null) ? Color.Orange : Color.LightGreen);
        }

        /// <summary>The entry of the bot's carry list the item is for (null: it isn't on it).</summary>
        private static CarryEntry EntryOf(Character bot, Profile profile, Item item) => CarryFor(bot, profile).FirstOrDefault(e => WorldState.Holds(e.When) && e.Matches(item));

        /// <summary>Another one does its work: as many as the carry list asks for are on the bot, or its slot is dressed again.</summary>
        private static bool Replaced(Character bot, Profile profile, Item item)
        {
            if (EntryOf(bot, profile, item) is CarryEntry entry) { return CountCarried(bot, entry) >= entry.Count; }
            return Outfit.SlotOf(item) is InvSlotType slot && bot.Inventory?.GetItemInLimbSlot(slot) is Item on && !DivingGear.IsDivingGear(on);
        }

        private static string WhyAway(Character bot, Profile profile, Item item) =>
            item.Removed ? "已經不在了" :
            item.GetRootInventoryOwner() is Character holder ? $"在 {holder.Name} 身上" :
            EntryOf(bot, profile, item) is not CarryEntry entry ? (Outfit.SlotOf(item) != null ? "自動換裝還沒選它" : "平時不用帶") :
            !Tidy.HasRoom(bot, entry) ? "背包沒有空位" : "還沒去拿";
    }
}
