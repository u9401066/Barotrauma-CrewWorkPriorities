using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Routine reports can wait for their speaker to reach the listener. The board owns the walk.</summary>
    internal static partial class Speech
    {
        /// <summary>Allow an idle speaker to approach a player. Radio delivery still works without the board.</summary>
        internal static bool ApproachEnabled = true;
        internal static Func<Character, Character, Func<bool>, Action, bool> Approach;
        internal static Func<Character> Listener;
        internal static Action FollowTalk;

        /// <summary>A question meant for a single player. The caller can withdraw it while the speaker is walking.</summary>
        internal static bool TellPlayer(Character player, string id, string text, Func<bool> wanted = null)
        {
            if (!Players.Present(player) || !Enabled || !Allows(Talk.Report) || Policy.InCrisis) { return false; }
            var bot = VoiceFor(player);
            if (bot == null) { return false; }
            return SayLine(bot, Talk.Report, Topic.Tidy, text, $"{id}|{player.ID}", 0f, 0f, null,
                false, false, id, default, player, wanted);
        }

        /// <summary>
        /// Requests and handovers already address someone in their words. Walking to the default listener would delay
        /// a reply, take it outside the cancellable speech queue and often send the speaker to the wrong person.
        /// </summary>
        internal static bool Routine(Talk kind, Topic topic, bool fresh, bool addressed)
        {
            if (kind != Talk.Report && kind != Talk.Chatter) { return false; }
            if (fresh && !addressed) { return false; }
            return topic is not (Topic.Teamwork or Topic.Escort or Topic.SelfRescue or Topic.Buddy or Topic.Rescue
                or Topic.Medic or Topic.SelfAid or Topic.Damage or Topic.Foam or Topic.Contact or Topic.SubAlert
                or Topic.FriendlyFire or Topic.FireLine or Topic.Board);
        }

        /// <summary>Only routine lines may wait. A broadcast keeps its channel and a private question keeps its recipient.</summary>
        private static void Send(Line line, double now)
        {
            if (line.Wanted?.Invoke() == false) { Discard(line); return; }
            if (ApproachEnabled && Approach != null && Routine(line.Kind, line.Topic, line.Fresh, line.To != null)
                && CanSpeak(line.Bot) && !Policy.InCrisis)
            {
                Character listener = line.To ?? Listener?.Invoke();
                if (listener != null && TryWalk(line, listener)) { return; }
            }
            Deliver(line, now);
        }

        /// <summary>Only allocate callbacks after finding a listener for an eligible line.</summary>
        private static bool TryWalk(Line line, Character listener) =>
            Approach(line.Bot, listener, () => StillWanted(line), () => FinishTalk(line));

        /// <summary>Apply Flush's crisis rule during the walk too. A private Word.Other also needs calm at arrival.</summary>
        private static bool StillWanted(Line line)
        {
            bool wanted = Enabled && Config.Enabled && Config.IsAuthority && Allows(line.Kind) && !Muted.Contains(line.Topic)
                && !(line.To == null && line.Kind == Talk.Chatter && Policy.Caps && Policy.InCrisis)
                && !(line.To != null && line.Fresh && Policy.InCrisis)
                && (line.To == null || Players.Present(line.To)) && (line.Wanted?.Invoke() ?? true);
            if (!wanted) { Discard(line); }
            return wanted;
        }

        private static void FinishTalk(Line line)
        {
            if (!StillWanted(line)) { return; }
            if (!MaySay(line.Bot))
            {
                if (line.To != null)
                {
                    Compat.DirectMessage(Compat.ClientOf(line.To), line.Text);
                    FinishEvent(line, sent: true);
                }
                else { Discard(line); }
                return;
            }
            Deliver(line, GameClock.Now);
        }
    }
}
