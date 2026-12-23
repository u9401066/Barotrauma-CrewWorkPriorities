// 2.22.1 P2 (player requests): the answers (SPEC §5.3). A bot says the grant, delivery and failure lines (Lines, three
// languages; local chat in the same room, else the radio); parse and match errors, the help and the status go privately to
// the asker (a server message; single player: a line in the chat box). Every answer is journaled "[CWP 玩家要求]".
using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>The request book's answers.</summary>
    internal static partial class PlayerRequests
    {
        /// <summary>The journal's tag ("[CWP 玩家要求]").</summary>
        private const string Tag = "玩家要求";

        /// <summary>A bot's line about a request (<paramref name="bot"/> null: the nearest bot that can speak).</summary>
        private static void SayTo(Request r, Character bot, string id, string zhTw, params (string Key, string Value)[] vars) =>
            SayText(r, bot, Lines.Get(id, zhTw, vars));

        /// <summary>A bot says <paramref name="text"/> (local chat in the player's room, else the radio); privately when no bot can.</summary>
        private static void SayText(Request r, Character bot, string text)
        {
            if (string.IsNullOrEmpty(text)) { return; }
            var speaker = Voice(r.Player, r.Client, bot, $"cwp.request.{r.Serial}", text);
            Replied(r);
            Journal.Note(Tag, $"#{r.Serial} {(speaker != null ? speaker.Name : "（私訊）")} → {r.Player?.Name}：{text}");
        }

        /// <summary>
        /// Says it to the player: <paramref name="bot"/>, or the nearest bot that can speak. Who said it (null: it was sent to him
        /// privately). <paramref name="fresh"/>: only worth saying now, so it doesn't wait long for its turn.
        /// </summary>
        private static Character Voice(Character player, Client client, Character bot, string id, string text, bool fresh = false)
        {
            var speaker = bot != null && Speech.CanSpeak(bot) ? bot : Speaker(player);
            if (speaker != null && Speech.Say(speaker, Talk.Report, Topic.Teamwork, text, id, 0f, 0f,
                SameRoom(speaker, player) ? ChatMessageType.Default : ChatMessageType.Radio, fresh: fresh)) { return speaker; }
            Tell(client, text);
            return null;
        }

        /// <summary>A private answer about a request.</summary>
        private static void Tell(Request r, string text)
        {
            Tell(r.Client, text);
            Replied(r);
        }

        /// <summary>A private answer: a server message to the client, single player's own chat box; else (typed at a server) its console.</summary>
        private static void Tell(Client client, string text)
        {
            if (string.IsNullOrEmpty(text)) { return; }
            if (!Compat.DirectMessage(client, text)) { Journal.Note(Tag, text, always: true); }
        }

        /// <summary>The first answer's time (I11).</summary>
        private static void Replied(Request r)
        {
            if (double.IsNaN(r.RepliedAt)) { r.RepliedAt = GameClock.Now; }
        }

        /// <summary>The bot that answers for the crew: the nearest managed bot that can speak (same sub first); null: none.</summary>
        private static Character Speaker(Character player)
        {
            Character best = null;
            float bestScore = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !Speech.CanSpeak(c)) { continue; }
                float d = player == null ? 0f : Vector2.Distance(c.WorldPosition, player.WorldPosition) + (c.Submarine == player.Submarine ? 0f : 1e5f);
                if (d < bestScore) { best = c; bestScore = d; }
            }
            return best;
        }

        /// <summary>The bot and the player are in the same room (local chat reaches); else the radio.</summary>
        private static bool SameRoom(Character bot, Character player) =>
            bot != null && player != null && bot.CurrentHull != null && bot.CurrentHull == player.CurrentHull;

        /// <summary>The help, privately: the commands in both languages, the ways to name a bot.</summary>
        private static string HelpText() => Storage.Then(Lines.Get("request.help",
            "指令（前面加 ! 或 ！）：!拿 <東西> [數量]、!做 <東西> [數量]、!缺 [產品]（站在加工台前）、!取消、!狀態、!說明。" +
            "指名：!Brady 拿 鋼 5、!拿 鋼 5 @Brady、Brady; 拿 鋼。英文也可以：!bring steel 5、!craft、!need、!cancel、!status、!help。"),
            Fixes.CabinetAssign.On ? Lines.Get("request.help.cabinet", "櫃子：打開它，說 !櫃子 武器（!cabinet weapons）就只放武器；!櫃子 看它現在放什麼。") : "") + DecisionHelp() + " " + PlayerLanguages.HelpText();
    }
}
