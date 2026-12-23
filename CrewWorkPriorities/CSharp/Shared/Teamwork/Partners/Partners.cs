// 2.25.2 (the owner's principle of 2026-12-23): everyone aboard is part of one team, the captain and the players included. Bots are
// a player's second at a patient (Partners.Medic.cs) and his spotter at a gun (Partners.Spotter.cs), and the crew asks a player
// for what only he can do (Partners.Asks.cs). Limits for all of it: a player is asked, never assigned; nobody takes a patient, a
// post or a tool out of his hands; each thing is said once, to him alone (Speech.Tell: at most one line per <Partners gap>
// seconds, in a fight only a life or his gun) and his silence is an answer.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Bots as the players' teammates (2.25.2): the module, its switches and its second.</summary>
    internal static partial class Partners
    {
        /// <summary>The module: one look a second at what each player is doing.</summary>
        internal static Module Register() => new Module("玩家搭檔")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Partners", Settings.Load) },
        };

        /// <summary>&lt;Partners&gt;: one switch per behaviour.</summary>
        internal static class Settings
        {
            /// <summary>A second at the patient a player treats: brings what he lacks, says what saves the life, warns before it is too late.</summary>
            public static bool Medic = true;
            /// <summary>A player at a gun hears what that gun can hit, and who has what it can't.</summary>
            public static bool Spotter = true;
            /// <summary>A contact one player's sonar finds is called to the other players at the guns.</summary>
            public static bool Sonar = true;
            /// <summary>A player's gun: the runner tells him, a second runner when it is empty, a word when nothing is left aboard.</summary>
            public static bool Ammo = true;
            /// <summary>The crew asks players: the pilot for a better position or to hold still, a free player for an empty gun or work nobody can take.</summary>
            public static bool Asks = true;
            /// <summary>Escorts of one player split up when the group outside does.</summary>
            public static bool Split = true;
            /// <summary>"!status" also says who does what, the players too.</summary>
            public static bool Share = true;

            /// <summary>&lt;Partners&gt; in priorities.xml.</summary>
            public static void Load(SectionReader r)
            {
                Medic = r.Bool("medic", true);
                Spotter = r.Bool("spotter", true);
                Sonar = r.Bool("sonar", true);
                Ammo = r.Bool("ammo", true);
                Asks = r.Bool("asks", true);
                Split = r.Bool("split", true);
                Share = r.Bool("share", true);
                Speech.TellGap = r.Float("gap", 15f, 5f, 120f);
            }
        }

        private static ref double nextUpdate => ref Mine.nextUpdate;
        /// <summary>The crew's players who are there and up, this second (reused).</summary>
        private static List<Character> players => Mine.players;

        private static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpdate, now, 1.0)) { return; }
            players.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (Players.Present(c) && Sides.IsCrew(c) && !c.IsIncapacitated) { players.Add(c); }
            }
            Guarded("副手", SecondThe, now);
            Guarded("觀測手", SpotFor, now);
            Guarded("請求", AskPlayers, now);
        }

        /// <summary>One part's second, on its own: a fault in one never stops the others.</summary>
        private static void Guarded(string what, Action<double> part, double now)
        {
            try { part(now); }
            catch (Exception e) { ModLog.Error($"Partners.{what}", e); }
        }

        /// <summary>Round start.</summary>
        private static void Reset()
        {
            nextUpdate = 0.0;
            players.Clear();
            cases.Clear();
            scopes.Clear();
            ResetAsks();
        }
    }
}
