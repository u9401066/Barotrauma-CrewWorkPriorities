// 2.22.4 K2 (SPEC-2.22.4 §5 K2 task 8, §9 S12, switch <MachineFixes orderask>): a Life or Ship task with a clock is about to
// be a dead letter and the only bots that would pass the free test are under a player's order: the first of them asks the
// player who gave it ("[player]，[room]的[what]需要人，只有我走得開，但我還在照你的命令做。要我去嗎？"). It only asks: the
// order is never changed or cleared (the player's order always wins). Once per (bot, task) per round, a task at most once a
// minute, with the offer's stake (the D7 crisis caps read it). Vanilla: AIObjectiveManager.CurrentOrders (List<Order>) and
// Order.OrderGiver (readonly Character), official source v1.15.40.0 AIObjectiveManager.cs :79, Order.cs :534 (R34).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The board: a bot under a player's order asks him when it is the only hand for a dead letter (2.22.4 K2, bot.ordered.needed).</summary>
    internal static partial class WorkBoard
    {
        /// <summary>A task is asked about at most this often (seconds), whoever asks.</summary>
        private const double OrderAskRepeat = 60;

        /// <summary>The (bot, task) pairs already asked this round.</summary>
        private static readonly HashSet<(int, WorkKey)> orderAsked = new HashSet<(int, WorkKey)>();
        /// <summary>
        /// 2.22.4 recheck (r2a-3): the (bot, task) pairs whose ask was tried (said, or dropped by the D7 caps or the out-of-place gate):
        /// the next ask of the task goes to the next ordered bot; once every one was tried they start again.
        /// </summary>
        private static readonly HashSet<(int, WorkKey)> orderTried = new HashSet<(int, WorkKey)>();
        /// <summary>When each task was last asked about.</summary>
        private static readonly Dictionary<WorkKey, double> orderAskedAt = new Dictionary<WorkKey, double>();

        /// <summary>Questions asked this round (the round line).</summary>
        internal static int OrderAsks { get; private set; }

        /// <summary>
        /// A dead letter of <paramref name="offer"/> was just found: if no managed bot passes its free test but one would
        /// without its player's order, that bot asks the player who gave the order (deferred to its next Apply). Nothing else
        /// changes. Allocates only when it asks.
        /// </summary>
        private static void AskOrdered(in WorkOffer offer, double now)
        {
            if (!Fixes.MachineOrderAsk.On || !Roster.Fresh) { return; }
            if (offer.Class != WorkClass.Life && offer.Class != WorkClass.Ship) { return; }
            var key = offer.Key;
            if (orderAskedAt.TryGetValue(key, out double at) && now - at < OrderAskRepeat) { return; }
            var need = FreeNeed.For(offer);
            var ordered = need.With(FreeFlags.AllowOrdered);
            Character asker = null, player = null, again = null, againPlayer = null;
            var bots = Roster.Bots;
            for (int i = 0; i < bots.Count; i++)
            {
                var bot = bots[i];
                if (bot == null || bot.Removed) { continue; }
                if (Roster.WhyNot(bot, need) == null) { return; }
                if (asker != null || orderAsked.Contains((bot.ID, key)) || Roster.WhyNot(bot, ordered) != null) { continue; }
                if (OrderGiverOf(bot) is Character giver)
                {
                    // 2.22.4 recheck (r2a-3): a bot whose ask was dropped waits until every other ordered bot was tried.
                    if (orderTried.Contains((bot.ID, key))) { if (again == null) { again = bot; againPlayer = giver; } continue; }
                    asker = bot;
                    player = giver;
                }
            }
            if (asker == null && again != null)
            {
                for (int i = 0; i < bots.Count; i++)
                {
                    if (bots[i] != null) { orderTried.Remove((bots[i].ID, key)); }
                }
                asker = again;
                player = againPlayer;
            }
            if (asker == null) { return; }
            // 2.22.4 review (experience-6): counted and journalled only when the line was really said (the D7 caps or the
            // out-of-place gate may drop it). 2.22.4 recheck (r2a-3): the task is asked at most once a minute either way (the
            // dead-letter line that calls this is once a minute too); a dropped ask moves on to the next ordered bot.
            orderAskedAt[key] = now;
            orderTried.Add((asker.ID, key));
            string room = HullChart.RoomName(Leases.HullOf(offer.SiteHull));
            string what = Lines.Get("board.kind." + WorkKinds.Id(key.Kind), WorkKinds.Label(key.Kind));
            string text = Lines.Get("bot.ordered.needed", "[player]，[room]的[what]需要人，只有我走得開，但我還在照你的命令做。要我去嗎？",
                ("player", player.DisplayName), ("room", room), ("what", what));
            var stake = StakeOf(offer);
            string eventKey = $"orderask:{key}";
            string label = offer.Label;
            var speaker = asker;
            var to = player;
            Defer(speaker, () =>
            {
                if (!Speech.SayTo(speaker, to, Talk.Help, Topic.Board, text, "cwporderask", eventKey, stake, (float)OrderAskRepeat)) { return; }
                orderAsked.Add((speaker.ID, key));
                OrderAsks++;
                Journal.Note(Journal.Hands, $"{speaker.Name} 問 {to.Name}：{label} 只有他走得開，但他在照玩家命令（只問，不改命令）");
            });
        }

        /// <summary>The player who gave the bot one of its current orders (alive, on our team; null: none, or not a player's).</summary>
        private static Character OrderGiverOf(Character bot)
        {
            var orders = (bot.AIController as HumanAIController)?.ObjectiveManager?.CurrentOrders;
            if (orders == null) { return null; }
            for (int i = 0; i < orders.Count; i++)
            {
                var giver = orders[i]?.OrderGiver;
                if (giver != null && !giver.Removed && !giver.IsDead && giver.IsPlayer && Sides.IsCrew(giver)) { return giver; }
            }
            return null;
        }

        /// <summary>Forgets the round's questions (with the dead letters).</summary>
        private static void ResetOrderAsk()
        {
            orderAsked.Clear();
            orderTried.Clear();
            orderAskedAt.Clear();
            OrderAsks = 0;
        }
    }
}
