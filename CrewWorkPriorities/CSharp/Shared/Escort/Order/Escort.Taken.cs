// 2.25.1 (several players): a bot under one player's order takes another player's order (a player's order is always obeyed). The
// first player heard nothing and waited for a bot that was gone: now the bot tells him, by name, whom it goes with.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The player whose order gave way to another player's (2.25.1).</summary>
    internal static partial class Escort
    {
        /// <summary>The player whose order the bot follows now (null: none, or not a player's).</summary>
        private static Character OrderedBy(Character bot) =>
            bot?.GetCurrentOrderWithTopPriority() is Order order && !order.IsDismissal && Players.Is(order.OrderGiver) ? order.OrderGiver : null;

        /// <summary>After an order: the bot followed <paramref name="before"/>'s until now and follows another player's: said to him.</summary>
        private static void TellTaken(Character bot, Character before)
        {
            if (!Config.IsAuthority || !Config.Enabled || before == null || !Players.Present(before) || !Config.IsManagedBot(bot)) { return; }
            if (OrderedBy(bot) is not Character now || now == before) { return; }
            Speech.Say(bot, Talk.Report, Topic.Work, Lines.Get("order.taken", "[first]，[second]要我去忙別的，我先聽[second]的。", ("first", before.DisplayName), ("second", now.DisplayName)),
                $"cwptaken{bot.ID}", 20f, delay: 1.5f);
            CrewWorkPriorities.Log.Detail(LogArea.Board, $"[CWP 交班] {bot.Name} 本來照 {before.Name} 的命令做事，改聽 {now.Name} 的");
        }
    }
}
