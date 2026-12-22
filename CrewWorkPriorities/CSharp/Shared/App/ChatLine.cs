using Barotrauma;
using Barotrauma.Networking;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A chat line a player typed, from LuaCs's "chatMessage" (text, client, type, message), given to who may answer it: the
    /// language command, then the requests. On a server LuaCs raises it for what a client sends; in single player (2.25.1) for
    /// every line that enters the chat box, the bots' and CWP's own answers too, without a client: only the line of the
    /// character the player controls is read.
    /// </summary>
    internal static class ChatLine
    {
        /// <summary>What the hook returns: a Lua true swallows the line, null leaves it alone.</summary>
        internal static object Read(object[] args)
        {
            if (args == null || args.Length < 2 || args[0] is not string text) { return null; }
            if (args[1] is Client client) { return PlayerLanguages.Chat(text, client) ?? PlayerRequests.Chat(text, client.Character, client); }
            if (GameMain.NetworkMember != null || args.Length < 4 || args[3] is not ChatMessage message) { return null; }
            var me = Character.Controlled;
            if (me == null || message.SenderCharacter != me || (message.Type != ChatMessageType.Default && message.Type != ChatMessageType.Radio)) { return null; }
            if (PlayerLanguages.Chat(text, null) is object swallow) { return swallow; }
            // "Name; bring steel" is swallowed on a server, which would answer "player not found"; here vanilla shows it.
            PlayerRequests.Chat(Typed(text), me, null);
            return null;
        }

        /// <summary>
        /// The line as it was typed: vanilla's single-player chat box takes what stands before a ";" for a command and drops it
        /// ("Brady; bring steel" comes as "bring steel"). It keeps the typed line for the up key (ChatManager.Store, newest first).
        /// </summary>
        private static string Typed(string text)
        {
#if CLIENT
            var kept = GameMain.GameSession?.CrewManager?.ChatBox?.ChatManager?.messageList;
            if (kept != null && kept.Count > 1)
            {
                string command = ChatMessage.GetChatMessageCommand(kept[1], out string rest);
                if (rest == text && command.Length > 0 && command != "r" && command != "radio") { return kept[1]; }
            }
#endif
            return text;
        }
    }
}
