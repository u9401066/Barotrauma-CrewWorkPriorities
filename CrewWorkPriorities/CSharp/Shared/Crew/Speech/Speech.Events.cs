// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §9.2). Owner after fan-out: K1 (the speech limits: one event, one line, one
// speaker; per-bot and ship-wide caps; Life, sinking and replies exempt). The signature is frozen; callers in every package
// may use it. An overload, not new optional parameters on Say, so the existing callers' calls stay as they are.
using Barotrauma;
using Barotrauma.Networking;

namespace CrewWorkPriorities
{
    /// <summary>Speech with an event and a stake (2.22.2 §9.2).</summary>
    internal static partial class Speech
    {
        /// <summary>
        /// <see cref="Say(Character, Talk, Topic, string, string, float, float, ChatMessageType?, bool, bool)"/> for one event
        /// (<paramref name="eventKey"/>: "fire:&lt;hull&gt;", "breach:&lt;gap&gt;"; null: the topic and text) with what is at stake
        /// (default: none stated). C0: the event and the stake are ignored; K1's speech limits read them.
        /// </summary>
        internal static bool Say(Character bot, Talk kind, Topic topic, string text, string id, string eventKey, Stake stake, float cooldown = 30f,
            float delay = 0f, ChatMessageType? type = ChatMessageType.Radio, bool crew = false, bool fresh = false) =>
            Say(bot, kind, topic, text, id, cooldown, delay, type, crew, fresh);
    }
}
