// 2.23.1 (L1): the overloads an interpolated string at the call binds to (Foundation/Languages/LineText.cs). They only note what
// the text is made of; everything else is the string overload's.
using Barotrauma;
using Barotrauma.Networking;

namespace CrewWorkPriorities
{
    /// <summary>Lines given as <c>$"…"</c>: their template and values are kept, so they can be said in another language.</summary>
    internal static partial class Speech
    {
        /// <inheritdoc cref="Say(Character, Talk, Topic, string, string, float, float, ChatMessageType?, bool, bool)"/>
        internal static bool Say(Character bot, Talk kind, Topic topic, LineText text, string id, float cooldown = 30f,
            float delay = 0f, ChatMessageType? type = ChatMessageType.Radio, bool crew = false, bool fresh = false) =>
            Say(bot, kind, topic, text.Noted(), id, cooldown, delay, type, crew, fresh);

        /// <inheritdoc cref="Say(Character, Talk, Topic, string, string, string, Stake, float, float, ChatMessageType?, bool, bool)"/>
        internal static bool Say(Character bot, Talk kind, Topic topic, LineText text, string id, string eventKey, Stake stake, float cooldown = 30f,
            float delay = 0f, ChatMessageType? type = ChatMessageType.Radio, bool crew = false, bool fresh = false) =>
            Say(bot, kind, topic, text.Noted(), id, eventKey, stake, cooldown, delay, type, crew, fresh);

        /// <inheritdoc cref="SayTo(Character, Character, Talk, Topic, string, string, float, bool, bool)"/>
        internal static bool SayTo(Character bot, Character to, Talk kind, Topic topic, LineText text, string id, float cooldown = 30f,
            bool crew = false, bool awayOk = false) =>
            SayTo(bot, to, kind, topic, text.Noted(), id, cooldown, crew, awayOk);

        /// <inheritdoc cref="SayTo(Character, Character, Talk, Topic, string, string, string, Stake, float)"/>
        internal static bool SayTo(Character bot, Character to, Talk kind, Topic topic, LineText text, string id, string eventKey, Stake stake,
            float cooldown = 30f) =>
            SayTo(bot, to, kind, topic, text.Noted(), id, eventKey, stake, cooldown);
    }
}
