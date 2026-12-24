// 2.27.0 (R9): what the bots' state machine (BotStates and BotMachine, 2.22.4: 8 states, 34 edges) added to the checks of an
// order, an escape and a wound: three times until when one that has just begun still holds.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The order, unfit and escape part of the free test: the signal now, or held. A signal that flickers would take a bot off its
    /// work and give it back every second; from the moment it begins it holds for a few seconds (<see cref="Hysteresis"/>), and
    /// who gets up again rests first. So the answer is never looser than the checks themselves.
    /// </summary>
    internal static partial class Roster
    {
        /// <summary>The checks of one bot at a refresh.</summary>
        [Flags]
        private enum Signals : byte
        {
            /// <summary>None of them.</summary>
            None = 0,
            /// <summary>Down or dead.</summary>
            Down = 1,
            /// <summary>Unfit for work (<see cref="Unfit"/>).</summary>
            Unfit = 2,
            /// <summary>Under a player's order (<see cref="Ordered"/>).</summary>
            Ordered = 4,
            /// <summary>In a reflex (<see cref="InReflex"/>).</summary>
            Reflex = 8,
        }

        /// <summary>One bot's: until when (game seconds) an order, a reflex and the rest still hold, and its checks at the last refresh.</summary>
        private sealed class Held
        {
            public double Order, Reflex, Rest;
            public Signals Last;
        }

        /// <summary>Each managed bot's holds.</summary>
        private static Dictionary<Character, Held> held => Mine.held;

        /// <summary>From <see cref="Refresh"/>, once a second: a signal that begins holds from now on; who goes down keeps no order and no reflex.</summary>
        private static void Hold(Character bot, Signals now, double time)
        {
            if (!held.TryGetValue(bot, out var h)) { held[bot] = h = new Held(); }
            var begun = now & ~h.Last;
            if ((begun & Signals.Reflex) != 0) { h.Reflex = time + Hysteresis.BotReflexHold; }
            if ((begun & Signals.Ordered) != 0) { h.Order = time + Hysteresis.BotOrderedHold; }
            if ((begun & Signals.Unfit) != 0 || (h.Last & ~now & Signals.Down) != 0) { h.Rest = time + Hysteresis.BotRestHold; }
            if ((now & Signals.Down) != 0) { h.Reflex = h.Order = 0; }
            h.Last = now;
        }

        /// <summary>
        /// Why an order, being unfit or a reflex keeps the bot from work with this need, in words (null: nothing does): the checks
        /// now first, then what still holds. Only what the need asks (its AllowOrdered flag, its Unfit and Escape claims). No allocation.
        /// </summary>
        private static string Kept(Character bot, AIObjectiveManager manager, in FreeNeed need)
        {
            bool order = (need.Flags & FreeFlags.AllowOrdered) == 0;
            bool fit = (need.Claims & FreeClaims.Unfit) != 0, escape = (need.Claims & FreeClaims.Escape) != 0;
            if (order && Ordered(manager)) { return "玩家命令"; }
            if (fit && Unfit(bot)) { return "受傷或不適合值勤"; }
            if (escape && InReflex(bot)) { return "正在逃生"; }
            if (!held.TryGetValue(bot, out var h)) { return null; }
            double now = GameClock.Now;
            if (escape && now < h.Reflex) { return "剛逃生完，還在等候"; }
            if (order && now < h.Order) { return "剛照完玩家命令，還在等候"; }
            return fit && now < h.Rest ? "還在休養" : null;
        }
    }
}
