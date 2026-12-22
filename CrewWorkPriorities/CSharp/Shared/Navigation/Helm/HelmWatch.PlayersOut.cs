// 2.25.1 (several players): every player who is out counts, not the first one in the character list. The one whose air ends first
// decides the helm's clock, the reason names them all, and a player at the helm who moves the sub hears who is still out there.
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
            if (!Settings.Outside || mainSub.Velocity.Length() <= Settings.Speed) { return; }
            ReadPlayersOut(mainSub);
            playersOut.Remove(pilot);
            if (!playersOut.Any(c => !pilotTold.TryGetValue(c, out double at) || now - at >= PilotEvery)) { return; }
            var stake = playersOut.Any(c => InWater(c) || Players.Helpless(c)) ? Speech.LifeWarning : default;
            if (!Speech.Say(Speech.Anyone(c => Speech.IsJob(c, "captain")), Talk.Alert, Topic.Helm,
                Lines.Get("helm.playersout", "[pilot]，[list]還在船外，別開走！", ("pilot", pilot.DisplayName), ("list", Party.Names(playersOut))),
                "cwphelmout", null, stake, 10f)) { return; }
            foreach (var c in playersOut) { pilotTold[c] = now; }
            Log.Key(LogArea.Movement, $"[CWP 掌舵] {pilot.Name} 開船，還有玩家在外面：{OutNames()}", Microsoft.Xna.Framework.Color.Orange);
        }

        /// <summary>Round start: nobody out, nobody told.</summary>
        private static void ResetPlayersOut()
        {
            playersOut.Clear();
            pilotTold.Clear();
        }
    }
}
