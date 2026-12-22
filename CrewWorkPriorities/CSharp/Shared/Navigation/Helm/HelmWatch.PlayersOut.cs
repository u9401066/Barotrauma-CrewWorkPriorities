// 2.25.1 (several players): every player who is out counts, not the first one in the character list. The one whose air ends first
// decides the helm's clock, the reason names them all, and a player at the helm who moves the sub hears who is still out there.
// 2.25.2: and how far from the hull each of them is, and of the bots who are out in the water (<Partners asks>): "hold her still".
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The players outside the sub, for the helm (2.25.1).</summary>
    internal static partial class HelmWatch
    {
        /// <summary>The pilot hears about the same player outside at most this often (s).</summary>
        private const double PilotEvery = 60.0;
        /// <summary>And about the same bot at most this often (s): they go in and out all the time.</summary>
        private const double PilotBots = 300.0;

        /// <summary>The crew's players away from the main sub this second, the most pressing first.</summary>
        private static readonly List<Character> playersOut = new List<Character>();
        /// <summary>When the pilot was last told about each player outside.</summary>
        private static readonly Dictionary<Character, double> pilotTold = new Dictionary<Character, double>();

        /// <summary>
        /// Reads who is out. The most pressing first: in the water before a wreck or another vessel, there whoever can't help
        /// himself, then whose air ends first.
        /// </summary>
        private static void ReadPlayersOut(Submarine mainSub)
        {
            playersOut.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (Players.Is(c) && Sides.IsCrew(c) && !WorldState.Unplaced(c) && !WorldState.IsAboard(c, mainSub)) { playersOut.Add(c); }
            }
            if (playersOut.Count < 2) { return; }
            var sorted = playersOut.OrderBy(c => (InWater(c) ? 0 : 2) + (Players.Helpless(c) ? 0 : 1)).ThenBy(c => InWater(c) ? Supplies.AirLeft(c) : float.PositiveInfinity).ToList();
            playersOut.Clear();
            playersOut.AddRange(sorted);
        }

        /// <summary>The names for the reason (the console's and the board's).</summary>
        private static string OutNames() => string.Join("、", playersOut.Select(c => c.Name));

        /// <summary>
        /// A player steers while others are out and the sub moves: he is told who, once a minute for each of them. The pilot
        /// himself never counts, so alone nothing is said.
        /// </summary>
        private static void TellPilot(Character pilot, Submarine mainSub, double now)
        {
            // The crew has just told him to pull away, with the names of who is out: no "don't leave" on top (Gunnery.WayOut).
            if (Gunnery.NamedOutside) { return; }
            if (!Settings.Outside || mainSub.Velocity.Length() <= Settings.Speed) { return; }
            ReadPlayersOut(mainSub);
            playersOut.Remove(pilot);
            if (Partners.Settings.Asks) { AddBotsOut(mainSub); }
            if (!playersOut.Any(c => !pilotTold.TryGetValue(c, out double at) || now - at >= (c.IsPlayer ? PilotEvery : PilotBots))) { return; }
            string list = Party.Names(playersOut, c => Lines.Get("helm.out.far", "[name]（離船 [m] 公尺）", ("name", c.DisplayName), ("m", $"{Gunnery.Gap(c.WorldPosition, mainSub) * Physics.DisplayToRealWorldRatio:0}")));
            // 2.25.2: for the pilot's ears; he counts it against his one line per gap like every other (Speech.Tell).
            if (Speech.VoiceFor(pilot, Character.CharacterList.FirstOrDefault(c => Speech.IsJob(c, "captain") && c != pilot)) is not Character voice ||
                !Speech.Tell(voice, pilot, Word.Life, Topic.Helm, Lines.Get("helm.playersout", "[pilot]，[list]還在船外，別開走！", ("pilot", pilot.DisplayName), ("list", list)), "cwphelmout", 10f)) { return; }
            foreach (var c in playersOut) { pilotTold[c] = now; }
            Log.Key(LogArea.Movement, $"[CWP 掌舵] {pilot.Name} 開船，還有人在外面：{OutNames()}", Microsoft.Xna.Framework.Color.Orange);
        }

        /// <summary>The managed bots out in the water near the sub, after the players: a sub that sails off leaves them behind as well.</summary>
        private static void AddBotsOut(Submarine mainSub)
        {
            foreach (var c in Character.CharacterList)
            {
                if (Config.IsManagedBot(c) && !c.IsDead && !c.Removed && InWater(c) && !WorldState.Unplaced(c) && Escort.DistanceToCrewSub(c.WorldPosition) <= Escort.Settings.ReinforceRange) { playersOut.Add(c); }
            }
        }

        /// <summary>Round start: nobody out, nobody told.</summary>
        private static void ResetPlayersOut()
        {
            playersOut.Clear();
            pilotTold.Clear();
        }
    }
}
