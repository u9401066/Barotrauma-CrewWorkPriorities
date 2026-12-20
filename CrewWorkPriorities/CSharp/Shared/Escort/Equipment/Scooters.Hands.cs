using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What each bot's hands did with its scooter and when: the hold time of the rule, the hatch delay, and a record of
    /// every change (whoever made it: CWP, vanilla's combat, anything) for cwp_status and the smoke check.
    /// </summary>
    internal static partial class Scooters
    {
        private sealed class HandState
        {
            public bool Held;
            public double Changed = double.NegativeInfinity;
            public string LastVeto;
            public double Inside = double.NegativeInfinity;
            public double NextLook;
            public double Said = double.NegativeInfinity;
        }

        /// <summary>A change of the scooter in a bot's hands: when, out or in, and the veto that forced it (null: the rule, or someone else).</summary>
        internal readonly struct Change
        {
            public readonly Character Bot;
            public readonly double Time;
            public readonly bool Held;
            public readonly string Veto;

            public Change(Character bot, double time, bool held, string veto)
            {
                Bot = bot;
                Time = time;
                Held = held;
                Veto = veto;
            }
        }

        /// <summary>Out and back in (or in and out) within this long counts as a flip.</summary>
        internal const double QuickFlip = 2.0;
        private const double Keep = 900.0;
        private static readonly Dictionary<Character, HandState> hands = new Dictionary<Character, HandState>();
        private static readonly List<Change> flips = new List<Change>();
        private static int quick;

        private static HandState Hand(Character bot)
        {
            if (!hands.TryGetValue(bot, out var hand))
            {
                if (hands.Count > 64) { hands.Clear(); }
                hands[bot] = hand = new HandState();
            }
            return hand;
        }

        /// <summary>Notes a change someone else made (vanilla's combat drawing the gun, a player's hand-over) since the last look.</summary>
        private static HandState Track(Character bot, Item held)
        {
            var hand = Hand(bot);
            if (hand.Held != (held != null)) { Changed(bot, held != null, null); }
            return hand;
        }

        private static void Changed(Character bot, bool held, string veto)
        {
            var hand = Hand(bot);
            if (hand.Held == held) { return; }
            double now = Timing.TotalTime;
            bool flip = now - hand.Changed < QuickFlip && veto == null && hand.LastVeto == null;
            hand.Held = held;
            hand.Changed = now;
            hand.LastVeto = veto;
            flips.Add(new Change(bot, now, held, veto));
            if (flips.Count > 400 || (flips.Count > 0 && now - flips[0].Time > Keep)) { flips.RemoveAll(c => now - c.Time > Keep || c.Bot.Removed); }
            if (!flip) { return; }
            quick++;
            // R20 instance: one bot's hand, said at most once a minute
            if (now - hand.Said < 60.0) { return; }
            hand.Said = now;
            Log.Line($"[CWP 助推器] {bot.Name}：助推器不到 {QuickFlip:0} 秒就{(held ? "收起又拿出來" : "拿出又收起來")}（不該發生：有別的地方在搶著拿）", Color.Orange);
        }

        /// <summary>Changes recorded within the last <paramref name="window"/> seconds, oldest first (the smoke check reads them).</summary>
        internal static List<Change> RecentChanges(double window)
        {
            double now = Timing.TotalTime;
            return flips.Where(c => now - c.Time <= window && !c.Bot.Removed).ToList();
        }
    }
}
