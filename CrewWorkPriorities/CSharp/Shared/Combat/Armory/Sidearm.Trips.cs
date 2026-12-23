// 2.22.9 (K4, SPEC-2.22.9 §3.11, D-7.2): the sidearm trip table (2.21's Dictionary<Character, Job> jobs) is folded into the
// wants' BoardJob.State: a bot's own trip lives in its own want's job, a hand-over in the recipient's hand-over want's job.
// jobswave2's old pick (kept to 2.22.10) has no published wants: its trips get a want of their own (not Live, so never
// published) as the carrier, made once per bot like the board's. A bot has one trip at most: setting one clears the other.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.9 (K4): the sidearm trips as their wants' board job state.</summary>
    internal static partial class Sidearm
    {
        /// <summary>The trip under way for <paramref name="bot"/> (its own or a hand-over to it; null: none).</summary>
        private static Job TripOf(Character bot)
        {
            if (bot == null) { return null; }
            if (ownWants.TryGetValue(bot, out var own) && own.Job?.State is Job mine) { return mine; }
            return handWants.TryGetValue(bot, out var hand) && hand.Job?.State is Job given ? given : null;
        }

        /// <summary>A trip is under way for <paramref name="bot"/>.</summary>
        private static bool HasTrip(Character bot) => TripOf(bot) != null;

        /// <summary>Records <paramref name="job"/> as the trip under way for <paramref name="bot"/> (a hand-over: in its hand-over want).</summary>
        private static void SetTrip(Character bot, bool handover, Job job)
        {
            ClearTrip(bot);
            var table = handover ? handWants : ownWants;
            if (!table.TryGetValue(bot, out var w))
            {
                w = new Want { Bot = bot, Handover = handover };
                table[bot] = w;
            }
            (w.Job ??= Made(w)).State = job;
        }

        /// <summary>No trip under way for <paramref name="bot"/> any more.</summary>
        private static void ClearTrip(Character bot)
        {
            if (bot == null) { return; }
            if (ownWants.TryGetValue(bot, out var own) && own.Job != null) { own.Job.State = null; }
            if (handWants.TryGetValue(bot, out var hand) && hand.Job != null) { hand.Job.State = null; }
        }

        /// <summary>Another trip under way fetches this weapon (not one for <paramref name="but"/>).</summary>
        internal static bool Reserved(Item item, Character but = null) => Reserved(ownWants, item, but) || Reserved(handWants, item, but);

        /// <summary><see cref="Reserved(Item, Character)"/> in one wants table.</summary>
        private static bool Reserved(Dictionary<Character, Want> table, Item item, Character but)
        {
            foreach (var w in table.Values)
            {
                if (w.Bot != but && w.Job?.State is Job j && j.Gun == item) { return true; }
            }
            return false;
        }

        /// <summary>The bot is the keyholder of a hand-over under way.</summary>
        private static bool Bringing(Character c)
        {
            foreach (var w in handWants.Values)
            {
                if (w.Job?.State is Job j && j.Keyholder == c) { return true; }
            }
            return false;
        }

        /// <summary>The bots with a trip under way, into <paramref name="into"/> (cleared first).</summary>
        private static void TripBots(List<Character> into)
        {
            into.Clear();
            foreach (var w in ownWants.Values)
            {
                if (w.Job?.State is Job) { into.Add(w.Bot); }
            }
            foreach (var w in handWants.Values)
            {
                if (w.Job?.State is Job && !into.Contains(w.Bot)) { into.Add(w.Bot); }
            }
        }

        /// <summary>The status line's trips under way: "｜去拿中：A→手槍、B→彈藥" ("" when none).</summary>
        private static string TripsText()
        {
            var bots = new List<Character>();
            TripBots(bots);
            if (bots.Count == 0) { return ""; }
            var parts = new List<string>(bots.Count);
            foreach (var bot in bots) { parts.Add($"{bot.Name}→{TripOf(bot)?.Gun?.Name ?? "彈藥"}"); }
            return $"｜去拿中：{string.Join("、", parts)}";
        }
    }
}
