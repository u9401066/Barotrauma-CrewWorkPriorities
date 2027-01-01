// 2.21.1 (Q1, 1f): orders not followed and work a bot duplicates with a player (P-01), once a second and read-only.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 【命令】 10 s after a player's order reached a bot, its current objective still isn't that order (one look per order).
    /// 【重複】 a bot and a player on the same breach or the same patient for more than 5 s (the bot's current work aims at
    /// what PlayerWatch sees the player welding or tending). Each names what explains the bot's choice: a lease's owner,
    /// else vanilla.
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>Seconds after an order before it is checked.</summary>
        private const double OrderGrace = 10.0;
        /// <summary>Seconds a bot and a player may share a breach or patient before it is a duplicate.</summary>
        private const double DuplicateAfter = 5.0;

        /// <summary>Each bot's current order objective, since when, and whether it was looked at.</summary>
        private static Dictionary<Character, (AIObjective Order, double Since, bool Checked)> orders => Mine.orders;
        /// <summary>Since when each (bot, player, target) shared a breach or patient.</summary>
        private static Dictionary<(Character Bot, Character Player, Entity Target), double> shared => Mine.shared;
        /// <summary>The pairs seen this second (scratch).</summary>
        private static readonly HashSet<(Character, Character, Entity)> sharedNow = new HashSet<(Character, Character, Entity)>();

        /// <summary>
        /// The order monitor: a new order starts its clock; 10 s later the bot's current objective is compared once. An order at
        /// priority 0 or less (a standing repair, leak, fire, rescue or pump order with no target) is not counted: its clock
        /// starts over until it has a target, so only an order with p &gt; 0 taken over by something ranked higher is noted.
        /// </summary>
        private static void WatchOrders(double now)
        {
            int looked = 0;
            foreach (var bot in bots)
            {
                looked++;
                var m = Manager(bot);
                var order = m?.CurrentOrder;
                if (order == null || bot.IsIncapacitated || bot.IsUnconscious) { orders.Remove(bot); continue; }
                if (!orders.TryGetValue(bot, out var o) || o.Order != order) { orders[bot] = (order, now, false); continue; }
                // A standing loop order with nothing to do (vanilla's AIObjectiveLoop gives itself 0 without a target) can't be
                // chosen and isn't disobeyed: its 10 s start over once it has a target (p > 0).
                if (order.Priority <= 0f) { orders[bot] = (order, now, false); continue; }
                if (o.Checked || now - o.Since < OrderGrace) { continue; }
                orders[bot] = (order, o.Since, true);
                var current = m.CurrentObjective;
                if (current == order) { continue; }
                string doing = current == null ? "沒有工作" : Journal.Describe(current);
                Audit.Note(Audit.Category.Order, MechanismOf(bot), $"命令:{bot.ID}:{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(order)}",
                    $"{bot.Name} 收到命令「{Journal.Describe(order)}」{now - o.Since:0} 秒後還在做「{doing}」（命令 p={order.Priority:0.#}，目前 p={current?.Priority ?? 0f:0.#}）");
            }
            foreach (var gone in orders.Keys.Where(b => !bots.Contains(b)).ToList()) { orders.Remove(gone); }
            // The input before any filter (AI-driven humans alive on the main sub): no managed bot read with bots aboard is miswiring.
            Audit.Watched(Monitor, "命令監看", looked, rawBots);
        }

        /// <summary>The duplicate monitor: each player welding a breach or tending a patient, against the bots' current aims.</summary>
        private static void WatchDuplicates(double now)
        {
            sharedNow.Clear();
            foreach (var p in players)
            {
                Entity target = PlayerWatch.Doing(p) switch
                {
                    PlayerDoing.Welding => PlayerWatch.WeldingGap(p),
                    PlayerDoing.Patient => Entity.FindEntityByID((ushort)PlayerWatch.DoingTarget(p)) as Character,
                    _ => null,
                };
                if (target == null) { continue; }
                Character bot = null;
                if (target is Character patient)
                {
                    // Looking at a health window is not treatment. Urgency and CPR deliberately leave room for
                    // another rescuer. Look past a runner who happens to be the first bot targeting this patient.
                    if (!Patients.PlayerHolds(patient, out var treating) || treating != p) { continue; }
                    foreach (var candidate in bots)
                    {
                        if (Aboard(candidate) && Patients.CompetingRescue(candidate, patient)) { bot = candidate; break; }
                    }
                    if (bot == null) { continue; }
                }
                else if (!aims.TryGetValue(target, out bot)) { continue; }
                var key = (bot, p, target);
                sharedNow.Add(key);
                if (!shared.TryGetValue(key, out double since)) { shared[key] = since = now; }
                if (now - since <= DuplicateAfter) { continue; }
                string what = target is Gap gap ? $"焊 {PlayerWatch.RoomName(gap.linkedTo.OfType<Hull>().FirstOrDefault())} 的破洞" : $"照顧 {(target as Character)?.Name}";
                Audit.Note(Audit.Category.Duplicate, MechanismOf(bot), $"重複:{bot.ID}:{target.ID}", $"{bot.Name} 和玩家 {p.Name} 同時在{what}（{now - since:0} 秒）");
            }
            foreach (var key in shared.Keys.Where(k => !sharedNow.Contains(k)).ToList()) { shared.Remove(key); }
            // One case per player (its weld or patient against the bots' aims); the input: every player alive, before the team filter.
            Audit.Watched(Monitor, "重複監看", players.Count, rawPlayers);
        }
    }
}
