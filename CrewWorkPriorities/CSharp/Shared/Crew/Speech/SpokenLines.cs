// 2.24.0 (L1): each player is sent the crew's lines in his own language. Vanilla decides everything else: GameServer.SendChatMessage
// goes through the connected clients, leaves out who can't hear, garbles by distance (ChatMessage.ApplyDistanceEffect; not for
// the dead and spectators, who hear everything) and hands every client his message through SendDirectChatMessage(ChatMessage,
// Client). There the text is swapped, and garbled again by vanilla's own rule when it was. Anything that fails, and any line that
// is not CWP's, goes out as vanilla made it. Ref R25 (GameServer.cs SendChatMessage, SendDirectChatMessage; ChatMessage.cs).
using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The crew's lines on their way to the players: what each is made of until vanilla has sent it, and the swap per receiver.</summary>
    internal static partial class SpokenLines
    {
        /// <summary>A line given to vanilla: who says it, the text vanilla has, the text as built and what it is made of.</summary>
        private sealed class Sent
        {
            public Character Speaker;
            public string Message;
            public string Built;
            public Phrase Phrase;
            /// <summary>The text in each language it was already sent in.</summary>
            public readonly Dictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>At most this many lines wait for vanilla (a line waits a second at most).</summary>
        private const int Kept = 64;

        private static List<Sent> waiting => Mine.waiting;
        /// <summary>The line vanilla is sending to the clients now.</summary>
        private static ref Sent current => ref Mine.current;

        internal static Module Register() => new Module("各自的語言")
        {
            Reset = Reset,
#if SERVER
            Patches = p =>
            {
                p.Patch(typeof(GameServer), nameof(GameServer.SendChatMessage), typeof(SpokenLines), prefix: nameof(BroadcastPrefix), finalizer: nameof(BroadcastFinalizer));
                p.Patch(typeof(GameServer), nameof(GameServer.SendDirectChatMessage), typeof(SpokenLines), prefix: nameof(DirectPrefix), args: new[] { typeof(ChatMessage), typeof(Client) });
            },
#endif
        };

        private static void Reset()
        {
            waiting.Clear();
            current = null;
            PhraseBook.Forget();
            PlayerLanguages.Forget();
        }

        /// <summary>
        /// A line about to be handed to vanilla (<paramref name="speaker"/> null: a server message to everyone): the text in the
        /// language lines are made in, and what it is made of kept for the players who read another one.
        /// </summary>
        internal static string Out(Character speaker, string text)
        {
            if (string.IsNullOrEmpty(text) || !Languages.Wanted) { return text; }
            string message = PhraseBook.Said(text);
            try
            {
                if (!PlayerLanguages.Others()) { return message; }
                if (waiting.Count >= Kept) { waiting.RemoveAt(0); }
                waiting.Add(new Sent { Speaker = speaker, Message = message, Built = text, Phrase = PhraseBook.Of(text) });
            }
            catch (Exception e) { ModLog.Error("SpokenLines.Out", e); }
            return message;
        }

#if SERVER
        /// <summary>Vanilla sends a message to everyone: is it one of ours (the same speaker and text)?</summary>
        public static void BroadcastPrefix(string message, Client senderClient, Character senderCharacter)
        {
            current = null;
            if (senderClient != null || waiting.Count == 0) { return; }
            int at = waiting.FindIndex(s => ReferenceEquals(s.Speaker, senderCharacter) && s.Message == message);
            if (at < 0) { return; }
            current = waiting[at];
            waiting.RemoveAt(at);
        }

        /// <summary>It is sent (or failed): nothing else belongs to this line.</summary>
        public static void BroadcastFinalizer() => current = null;

        /// <summary>One client's message: in his language when it is ours and he reads another one.</summary>
        public static void DirectPrefix(ref ChatMessage msg, Client recipient)
        {
            var line = current;
            // A wired radio that hears the line sends its own message from inside vanilla's loop: that one isn't ours.
            if (line == null || msg == null || recipient == null || !ReferenceEquals(msg.Sender, line.Speaker)) { return; }
            try
            {
                string language = PlayerLanguages.Of(recipient);
                if (string.Equals(language, Languages.Speech, StringComparison.OrdinalIgnoreCase)) { return; }
                if (!line.Texts.TryGetValue(language, out string text))
                {
                    text = PhraseBook.As(line.Phrase, line.Built, language);
                    line.Texts[language] = text;
                }
                if (string.IsNullOrEmpty(text) || text == line.Message) { return; }
                // Vanilla garbled it for this listener: the same rule on his own text.
                if (msg.Text != line.Message) { text = ChatMessage.ApplyDistanceEffect(text, msg.Type, line.Speaker, recipient.Character); }
                if (string.IsNullOrWhiteSpace(text)) { return; }
                msg = new ChatMessage(msg.SenderName, text, msg.Type, msg.Sender, msg.SenderClient, msg.ChangeType) { ChatMode = msg.ChatMode, IconStyle = msg.IconStyle };
            }
            catch (Exception e) { ModLog.Error("SpokenLines.DirectPrefix", e); }
        }
#endif
    }
}
