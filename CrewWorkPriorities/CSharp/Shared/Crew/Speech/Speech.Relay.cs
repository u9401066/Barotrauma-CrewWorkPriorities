using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Track the individual vanilla message behind a spoken request for supplies.</summary>
    internal static partial class Speech
    {
        /// <summary>Only an available member of this crew can take part. A mod's existing reservation wins.</summary>
        internal static bool HandoffBot(Character bot) =>
            Config.IsManagedBot(bot) && bot.Enabled && WorldState.IsAvailable(bot) && !Facts.Reserved(bot);

        /// <summary>Conversation is local to this room and to speaking distance, even on a very large modded ship.</summary>
        internal static bool HandoffNear(Character a, Character b) => HandoffHears(a, b, ChatMessageType.Default);

        /// <summary>Before submission either route may work. After submission verify the actual channel.</summary>
        internal static bool HandoffHears(Character a, Character b, ChatMessageType? type = null)
        {
            if (a == b || !CanSpeak(a) || !Config.IsManagedBot(b) || a.TeamID != b.TeamID) { return false; }
            bool local = (type == null || type == ChatMessageType.Default) && a.CurrentHull != null && a.CurrentHull == b.CurrentHull &&
                Vector2.DistanceSquared(a.WorldPosition, b.WorldPosition) <= 300f * 300f &&
                Senses.Hears(b, a.WorldPosition, a.CurrentHull, a.Submarine,
                    ChatMessage.SpeakRange * (1f - a.SpeechImpediment / 100f));
            if (!local && ((type != null && type != ChatMessageType.Radio) || !ChatMessage.CanUseRadio(a, out var radio) ||
                !Awareness.Receives(b, radio))) { return false; }
            return HandoffBot(a) && HandoffBot(b);
        }

        /// <summary>A time-sensitive request for supplies. The receiver still needs to hear the actual transmission.</summary>
        internal static bool RequestSupply(Character speaker, string text, string id, bool local,
            Func<bool> wanted, Action<AIChatMessage> submitted, Topic topic = Topic.Ammo)
        {
            try
            {
                ChatMessageType? type = local ? ChatMessageType.Default : null;
                // Help with no delay is synchronous at the CWP gate. A rejection inside Send must reach the caller too.
                bool queued = false;
                return SayLine(speaker, Talk.Help, topic, text, id, 0f, 0f, type, false, true, id, default,
                    wanted: wanted, submitted: message => { queued = true; submitted(message); }) && queued;
            }
            catch (Exception e) { ModLog.Error("Speech.RequestSupply", e); return false; }
        }

        /// <summary>A delayed local reply is withdrawn if the people or the order have changed.</summary>
        internal static void AcknowledgeSupply(Character speaker, Character listener, string text, string id, Func<bool> wanted)
        {
            try
            {
                SayLine(speaker, Talk.Help, Topic.Ammo, text, id, 15f, 0.8f, ChatMessageType.Default, false, true, id, default,
                    wanted: () => Enabled && Allows(Talk.Help) && !Muted.Contains(Topic.Ammo) &&
                        HandoffNear(speaker, listener) && wanted());
            }
            catch (Exception e) { ModLog.Error("Speech.AcknowledgeSupply", e); }
        }

        /// <summary>A time-sensitive combat call. Only the transport that accepted it can identify listeners.</summary>
        internal static bool CombatCall(Character speaker, Topic topic, string words, string id, float cooldown, bool local,
            Func<bool> wanted, Action<AIChatMessage> submitted = null, Stake stake = default)
        {
            try
            {
                ChatMessageType type = local || !ChatMessage.CanUseRadio(speaker, out _) ? ChatMessageType.Default : ChatMessageType.Radio;
                return SayLine(speaker, Talk.Alert, topic, words, id, cooldown, 0f, type, true, true, id, stake,
                    wanted: wanted, submitted: submitted);
            }
            catch (Exception e) { ModLog.Error("Speech.CombatCall", e); return false; }
        }

        private static void Deliver(Line line, double now)
        {
            // Our own cooldown decides; vanilla gets the id (its own lines with that id wait) but no cooldown of its own.
            // 2.23.1: a line still written in Traditional Chinese at its call is said in the speech language (PhraseBook.Said).
            string text = line.Text;
            if (line.To != null && !Players.Present(line.To)) { Discard(line); return; }
            bool privateLine = line.To != null && GameMain.NetworkMember != null;
            if (privateLine)
            {
                if (!Compat.Voice(line.Bot, line.To, text) && !Compat.DirectMessage(Compat.ClientOf(line.To), text))
                {
                    Discard(line);
                    return;
                }
                // A direct private message has no vanilla AI queue entry. Signal only a successful submission.
                line.Submitted?.Invoke(null);
            }
            else
            {
                text = SpokenLines.Out(line.Bot, line.Text);
                if (!Submit(line, text)) { Discard(line); return; }
            }
            line.TransportAccepted = true;
            FinishEvent(line, sent: true);
            said[(int)line.Kind]++;
            topicSaid[(int)line.Topic]++;
            if (!LogLines) { return; }
            string late = now - line.Asked >= 0.5 ? $"（等了 {now - line.Asked:0} 秒）" : "";
            Log.Detail(LogArea.Comms, $"[CWP 對話] {line.Bot.Name}（{TalkNames[(int)line.Kind]}・{TopicNames[(int)line.Topic]}）{(line.To != null ? $"→ {line.To.Name}" : "")}{late}：{text}", Color.LightGray);
        }

        /// <summary>Speak can silently decline or merely queue a line. Only its own new entry can later confirm a send.</summary>
        private static bool Submit(Line line, string text)
        {
            var bot = line.Bot;
            int before = line.Submitted == null ? 0 : bot.aiChatMessageQueue.Count;
            sending = true;
            try { bot.Speak(text, line.Type, 0f, line.Key, 0f); }
            finally { sending = false; }
            if (line.Submitted == null) { return true; }
            for (int i = bot.aiChatMessageQueue.Count - 1; i >= before; i--)
            {
                var message = bot.aiChatMessageQueue[i];
                if (message.Identifier != line.Key || message.Message != text) { continue; }
                line.Submitted(message);
                return true;
            }
            return false;
        }
    }
}
