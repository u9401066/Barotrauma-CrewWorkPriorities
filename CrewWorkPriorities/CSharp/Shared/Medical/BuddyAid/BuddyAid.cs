using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Crewmates looking out for each other. Vanilla rescue drags the downed to a safe room (often there is none in a
    /// flood) and only refills a worn suit's tank: nobody puts a mask on a drowning crewmate or hands one to a player.
    /// Here the nearest free bot brings a mask (a suit under lethal pressure, a fresh tank for empty gear) and puts it
    /// on the downed, or hands it to a player without one. A bot radioing that a door won't open gets a crewmate on
    /// the other side to press its button and, if that does nothing, to cut it open (never letting water into a drier
    /// room). A helper pulled away by something more urgent is replaced.
    /// </summary>
    internal static partial class BuddyAid
    {
        internal static Module Register() => new Module("同伴互助")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("BuddyAid", Settings.Load) },
            // After the treatment bed's prefix: a patient on the way to a bed already goes where there is air. 2.22.6 K2
            // (SPEC-2.22.6 §3.9): ToAirPrefix is called last from the merged Act patch (Medical/Patches/RescuePatches).
        };

        /// <summary>&lt;BuddyAid&gt;: crewmates bring air to the downed (and to players), and open or cut doors for a bot radioing for help.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Players = true;
            public static bool Doors = true;
            /// <summary>The downed in a room without air are dragged where they can breathe before first aid (2.20.5).</summary>
            public static bool ToAir = true;
            /// <summary>A room with at least this much oxygen (%) is one to take them to.</summary>
            public static float Breathe = 60f;
            /// <summary>Farther than this (m, straight line) a mask is brought instead of dragging.</summary>
            public static float Far = 30f;
            /// <summary>
            /// 2.20.7: a passenger or dweller still on their feet but out of breath gets a mask put on before they collapse
            /// (their own AI doesn't fetch one); false: only once they are down, as before.
            /// </summary>
            public static bool Awake = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Players = r.Bool("players", true);
                Doors = r.Bool("doors", true);
                ToAir = r.Bool("toair", true);
                Breathe = r.Float("breathe", 60f, 31f, 100f);
                Far = r.Float("far", 30f, 1f, 200f);
                Awake = r.Bool("awake", true);
            }
        }

        public enum Need { None, Mask, Suit, Tank }

        private const float MaxDistance = 3000f;
        internal const float HandRange = 130f;
        private const float LowAir = 30f;
        private const float EmptyTank = 5f;
        private const float FullTank = 50f;
        /// <summary>A player only gets gear once they start running out of breath (not for a quick dip).</summary>
        private const float PlayerBreath = 80f;
        private const double FailCooldown = 30.0;
        private const double GivenCooldown = 60.0;
        private const double NoneAboardCooldown = 120.0;

        private sealed class Job
        {
            public Character Helper;
            public AIObjective Objective;
            public double LastCurrent;
        }

        private static readonly Dictionary<Character, Job> airJobs = new Dictionary<Character, Job>();
        private static readonly Dictionary<Character, double> airCooldown = new Dictionary<Character, double>();

        /// <summary>Above dragging the downed (top + 0.75): without air nothing else helps. Below player orders.</summary>
        public static float Priority => Math.Min(Config.TopPriority + 0.8f, AIObjectiveManager.LowestOrderPriority - 0.1f);

        public static void Reset()
        {
            airJobs.Clear();
            doorJobs.Clear();
            requests.Clear();
            airCooldown.Clear();
            doorCooldown.Clear();
            ResetAir();
            ResetBoard();
        }

        public static bool IsHelping(Character c) =>
            airJobs.Values.Any(j => j.Helper == c) || doorJobs.Values.Any(j => j.Helper == c);

        /// <summary>
        /// Called once per second from <see cref="DamageControl.Refresh"/>: a conscious player without air is told where to go.
        /// 2.22.9 (D1, &lt;CareFixes rescueboard&gt; retired): the helpers come only from the board's job sources (Publish in
        /// BuddyAid.Board.cs and BuddyAid.BoardDoors.cs); with the board's jobs off or the Job kind handed to vanilla nobody is sent
        /// by CWP (vanilla's own rescue loop acts). The 2.22.5 own pick, its prune and its RosterSweep claim are deleted.
        /// </summary>
        public static void Update()
        {
            if (!Config.IsAuthority || !Config.Enabled || !Settings.Enabled || !Settings.ToAir) { return; }
            TellPlayers(Timing.TotalTime);
        }
    }
}
