// 2.21.0 minds (WP7): a player's order is obeyed at once and answered in character, never in silence.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The order acknowledgement (IMPL 4.7, rev 2). Vanilla's AIObjectiveManager.SetOrder says DialogAffirmative (or
    /// DialogNegative when the objective isn't allowed) without an id, so no line filter can catch it: the prefix turns
    /// vanilla's line off only when CWP's own can be said right now (Speech.CanAckNow), and the postfix says the trait's
    /// line instead (vanilla's negative line when the order can't be done; vanilla's own text if ours fails). Exactly one
    /// acknowledgement per order; the order and its objective are untouched.
    /// </summary>
    internal static partial class Minds
    {
        private static ref int acks => ref Mine.acks;

        /// <summary>Acknowledgements said through the minds this round (the smoke check counts them).</summary>
        internal static int Acks => acks;

        /// <summary>Before the order is set: our line will answer it (vanilla's is turned off) when it can be said now.</summary>
        internal static void SetOrderPrefix(AIObjectiveManager __instance, Character ___character, ref bool speak, out bool __state)
        {
            __state = false;
            try
            {
                if (!speak || !Config.Enabled || !Config.IsAuthority || !OrdersInCharacter || !Config.IsManagedBot(___character)) { return; }
                // A language CWP doesn't ship: vanilla's answer is in the player's language, ours would not be.
                if (!Lines.LanguageShipped) { return; }
                if (!Speech.CanAckNow(___character)) { return; }
                __state = true;
                speak = false;
            }
            catch (Exception e) { ModLog.Error("Minds.SetOrder", e); }
        }

        /// <summary>After the order is set: vanilla's condition for its line, then our line (or vanilla's when ours can't be said).</summary>
        internal static void SetOrderPostfix(AIObjectiveManager __instance, Character ___character, Order order, AIObjective __result, bool __state)
        {
            if (!__state) { return; }
            var bot = ___character;
            bool allowed = true;
            try
            {
                // dec:AIObjectiveManager.cs:417 — vanilla speaks only here.
                if (__result == null || bot == null || !Sides.IsCrew(bot) || !__instance.HasOrders()) { return; }
                allowed = __result.IsAllowed;
            }
            catch (Exception e) { ModLog.Error("Minds.SetOrder", e); return; }
            string text = null;
            bool feared = false;
            try { text = allowed ? AckLine(bot, order, out feared) : TextManager.Get("DialogNegative").Value; }
            catch (Exception e) { ModLog.Error("Minds.Ack", e); }
            bool said = !string.IsNullOrEmpty(text) && Speech.Ack(bot, text);
            if (!said)
            {
                // Never silent: vanilla's own line, exactly as vanilla would have said it.
                try { bot.Speak(TextManager.Get(allowed ? "DialogAffirmative" : "DialogNegative").Value, null, 1f); }
                catch (Exception e) { ModLog.Error("Minds.SetOrder", e); }
            }
            acks++;
            try
            {
                Feel(bot, MindEvent.Ordered);
                string what = order?.Name?.Value ?? "?";
                string how = !said ? "原版的回答" : !allowed ? "做不到（原版的回答）" : feared ? "目的地有敵人" : "命令照辦";
                Journal.Note(Journal.Mind, $"{bot.Name}（{TraitSource.NameOf(bot)}）：{ActWord(MindAct.AckOrder)}「{what}」（性格：{how}）{(said ? $"：{text}" : "")}");
            }
            catch (Exception e) { ModLog.Error("Minds.Ack", e); }
        }

        /// <summary>The trait's acknowledgement: "ack.feared" for a fearful bot sent into a room with a hostile it knows of, else "ack.yes".</summary>
        private static string AckLine(Character bot, Order order, out bool feared)
        {
            feared = false;
            var mind = Of(bot);
            if (mind == null) { return null; }
            var room = OrderRoom(order);
            feared = room != null && (GroupOf(mind) == "fearful" || mind.Vector.Risk >= 1.5f) && HostileKnownNear(bot, room);
            string id = feared ? "mind.ack.feared" : "mind.ack.yes";
            return LineFor(mind, id, order?.Identifier.GetHashCode() ?? 0, ("name", bot.Name), ("room", Awareness.RoomName(room ?? bot.CurrentHull)));
        }

        /// <summary>The room an order sends the bot to (its target's room, or the position's), null when it names none.</summary>
        private static Hull OrderRoom(Order order)
        {
            if (order == null) { return null; }
            switch (order.TargetEntity)
            {
                case Hull hull: return hull;
                case Item item: return item.CurrentHull;
                case Character c: return c.CurrentHull;
            }
            return order.TargetPosition?.Hull;
        }
    }
}
