// 2.25.2 (bots as the players' teammates): a crew line for one player's ears. The spotter's call for his gun, what his patient
// lacks, what the crew asks of him: it goes to him alone, in the bot's name and in his language, so the radio stays free for
// the others. It takes nothing from the others' radio either: the crisis caps and the radio's gaps neither count it nor hold it
// back (SayLine). Level, mutes and cooldowns hold, and two rules more: in a fight only a life or his gun, and at most one line
// for him per <Partners gap> seconds; a life waits for no gap.
using Barotrauma;
using Barotrauma.Networking;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What a line for one player is about (2.25.2): what may still be said to him in a fight.</summary>
    internal enum Word
    {
        /// <summary>Someone's life hangs on it.</summary>
        Life,
        /// <summary>His gun: a target, its ammunition.</summary>
        Gun,
        /// <summary>Anything else: only in calm.</summary>
        Other,
    }

    /// <summary>Lines for one player (2.25.2).</summary>
    internal static partial class Speech
    {
        /// <summary>Seconds between two lines for the same player in a fight (&lt;Partners gap&gt;), and in calm (APPROX A-25.30).</summary>
        internal static float TellGap = 15f;
        private const float CalmTellGap = 8f;

        /// <summary>When each player was last told something.</summary>
        private static Dictionary<Character, double> toldAt => Mine.toldAt;
        /// <summary>Lines said to single players this round by what they are about, those the gap or a fight held back, and the most in one minute.</summary>
        private static int[] told => Mine.told;
        private static Queue<double> toldTimes => Mine.toldTimes;
        private static ref int toldMost => ref Mine.toldMost;

        /// <summary>
        /// Says <paramref name="text"/> (with his name in it) to <paramref name="player"/> alone. True: said; false: it may not
        /// be now (a fight, his last line too short ago, no radio between them, this line on its cooldown), and the caller asks
        /// again while it is still true.
        /// </summary>
        internal static bool Tell(Character bot, Character player, Word word, Topic topic, string text, string id, float cooldown = 30f) =>
            TellCore(bot, player, word, topic, text, id, cooldown, false);

        /// <summary>A verified post-action report. Keep the combat gap, the report level and the board mute.</summary>
        internal static bool TellBoarding(Character bot, Character player, string text, bool afterAction) =>
            TellCore(bot, player, Word.Other, Topic.Board, text, "cwpassault", 30f, afterAction);

        /// <summary>Only a normal private question waits for its own immediate transport receipt.</summary>
        internal static bool TellQuestion(Character bot, Character player, string text, string id, System.Action<AIChatMessage> submitted)
        {
            if (!QuestionRoute(bot, player, null)) { return false; }
            ChatMessageType? channel = QuestionRoute(bot, player, ChatMessageType.Default) ? ChatMessageType.Default : null;
            return TellCore(bot, player, Word.Other, Topic.Teamwork, text, id, 0f, false, submitted, channel);
        }

        /// <summary>Check the route actually used by the queued line. Large rooms alone do not confer hearing.</summary>
        internal static bool QuestionRoute(Character bot, Character player, ChatMessageType? channel)
        {
            if (!MaySay(bot) || !Players.Present(player)) { return false; }
            if ((channel == null || channel == ChatMessageType.Default) && bot.CurrentHull != null &&
                bot.CurrentHull == player.CurrentHull && Senses.Hears(player, bot.WorldPosition, bot.CurrentHull, bot.Submarine,
                    ChatMessage.SpeakRange * (1f - bot.SpeechImpediment / 100f))) { return true; }
            return (channel == null || channel == ChatMessageType.Radio) && ChatMessage.CanUseRadio(bot, out var radio) &&
                Awareness.Receives(player, radio);
        }

        private static bool TellCore(Character bot, Character player, Word word, Topic topic, string text, string id, float cooldown, bool afterAction,
            System.Action<AIChatMessage> submitted = null, ChatMessageType? channel = null)
        {
            double now = GameClock.Now;
            if (!MayTell(player, word, now, afterAction) || !Hears(bot, player)) { return false; }
            var stake = word == Word.Life ? LifeWarning : default;
            bool said;
            // The event and the cooldown are this player's own: another player's line of the same words is no repetition.
            string own = $"{id}|{player.ID}";
            try { said = SayLine(bot, word == Word.Other ? Talk.Report : Talk.Alert, topic, text, own, cooldown, 0f, channel, false, true, own, stake, player, submitted: submitted); }
            catch (System.Exception e) { ModLog.Error("Speech.Tell", e); return false; }
            if (!said) { return false; }
            toldAt[player] = now;
            told[(int)word]++;
            toldTimes.Enqueue(now);
            toldMost = System.Math.Max(toldMost, Trim(toldTimes, now));
            return true;
        }

        /// <summary>A line about this may go to the player now: a life always; his gun, or in calm anything, after the gap since his last one.</summary>
        internal static bool MayTell(Character player, Word word, double now, bool afterAction = false)
        {
            if (!Players.Present(player)) { return false; }
            if (word == Word.Life) { return true; }
            bool fight = Policy.InCrisis;
            if (fight && word == Word.Other && !afterAction) { return false; }
            return !toldAt.TryGetValue(player, out double at) || now - at >= (fight || word == Word.Gun ? TellGap : CalmTellGap);
        }

        /// <summary>Check privacy and the report switch before arranging a visit for a private briefing.</summary>
        internal static bool PrivateReportOn(Topic topic) => Enabled && Allows(Talk.Report) && !Muted.Contains(topic);

        /// <summary>The player hears this bot: near him in the same place, or a radio at both ends.</summary>
        internal static bool Hears(Character bot, Character player)
        {
            if (!MaySay(bot) || player == null) { return false; }
            if (bot.CurrentHull != null && bot.CurrentHull == player.CurrentHull) { return true; }
            return ChatMessage.CanUseRadio(bot, out var radio) && Awareness.Receives(player, radio);
        }

        /// <summary>2.26.2: whose lines go out: the crew's bots, and the manager of our own station.</summary>
        private static bool MaySay(Character c) => CanSpeak(c) || HomeScope.IsManager(c);

        /// <summary>2.26.2: a player hears him over the radio (a headset at both ends, one team, in range).</summary>
        internal static bool OnRadio(Character c)
        {
            if (!ChatMessage.CanUseRadio(c, out var radio)) { return false; }
            foreach (var player in Character.CharacterList) { if (Players.Present(player) && Awareness.Receives(player, radio)) { return true; } }
            return false;
        }

        /// <summary>2.26.2: who says something about our station on the radio: its manager when a player hears him there, else as <see cref="Anyone"/>.</summary>
        internal static Character ForStation(System.Func<Character, bool> prefer, System.Func<Character, bool> eligible) =>
            HomeScope.Manager is Character he && OnRadio(he) ? he : Anyone(prefer, eligible);

        /// <summary>
        /// Who tells the player: <paramref name="prefer"/> (the one who saw it, the one who goes) if he can hear it, else the
        /// nearest bot of ours he hears, those at home first. Null: nobody.
        /// </summary>
        internal static Character VoiceFor(Character player, Character prefer = null)
        {
            if (prefer != null && prefer.IsBot && Hears(prefer, player)) { return prefer; }
            Character best = null;
            float bestAt = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !Hears(c, player)) { continue; }
                float d = Microsoft.Xna.Framework.Vector2.Distance(c.WorldPosition, player.WorldPosition) + (WorldState.IsAvailable(c) ? 0f : 1e5f);
                if (d < bestAt) { (best, bestAt) = (c, d); }
            }
            return best;
        }

        /// <summary>The round line ("" when no player was told anything): lines for single players, and the most in one minute.</summary>
        internal static string TellRoundLine()
        {
            int all = told[0] + told[1] + told[2];
            return all == 0 ? "" : $"搭檔：對單一玩家說 {all} 句（人命 {told[(int)Word.Life]}、他的砲 {told[(int)Word.Gun]}、其他 {told[(int)Word.Other]}），最忙的一分鐘 {toldMost} 句";
        }
    }
}
