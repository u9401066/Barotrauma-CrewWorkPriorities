// 2.25.1 (several players): while a player holds the helm in port, he is told who would be left behind: a crew member who is down
// out there (someone may still go to him: HomeScope.StationGate lets a crew life through until the sub undocks), and every
// other player outside. Each name once per departure; the missing and left lines (Departure.Missing.cs) follow as before.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What the pilot hears before he undocks (2.25.1).</summary>
    internal static partial class Departure
    {
        /// <summary>Whom the pilot heard about in this departure (true: that he is down).</summary>
        private static HashSet<(Character Who, bool Down)> pilotHeard => Mine.pilotHeard;

        /// <summary>Once a second while a departure runs and a player is at the helm: the names he hasn't heard yet.</summary>
        private static void TellPilot(Character pilot, DepartureState state)
        {
            if (pilot == null || state == DepartureState.Idle) { return; }
            var down = outside.Where(c => c != pilot && Players.Helpless(c) && Contact(c)).ToList();
            TellPilot(pilot, down, true);
            TellPilot(pilot, outside.Where(c => c != pilot && Players.Is(c) && !down.Contains(c)).ToList(), false);
        }

        /// <summary>One line with all the names of this kind when one of them is new.</summary>
        private static void TellPilot(Character pilot, List<Character> who, bool down)
        {
            if (who.All(c => pilotHeard.Contains((c, down)))) { return; }
            string list = Party.Names(who);
            string line = down
                ? Lines.Get("departure.pilot.down", "[pilot]，[list]倒在外面，還沒上船，先別開走！", ("pilot", pilot.DisplayName), ("list", list))
                : Lines.Get("departure.pilot.players", "[pilot]，[list]還在外面，等一下再開船。", ("pilot", pilot.DisplayName), ("list", list));
            if (!Speech.Say(Speaker(), Talk.Alert, Topic.Readiness, line, down ? "cwppilotdown" : "cwppilotplayers", null, down ? Speech.LifeWarning : default, 5f)) { return; }
            foreach (var c in who) { pilotHeard.Add((c, down)); }
            Log.Key(LogArea.Home, $"[CWP 出港] 告訴 {pilot.Name}：{(down ? "倒在外面" : "玩家還在外面")} {string.Join("、", who.Select(c => c.Name))}");
        }

        /// <summary>For an isolated crew member the roll establishes absence only. Do not invent a sighting.</summary>
        private static bool Contact(Character c) => CanWalkBack(c) || OutsideRescue.CrewKnows(c);

        /// <summary>A player outside who is not in the port: where he is instead, for the names of the missing and left lines ("" : in the port).</summary>
        private static Worded Elsewhere(Character c)
        {
            if (!Players.Is(c) || !Contact(c)) { return ""; }
            var sub = (c.CurrentHull ?? c.AnimController?.CurrentHull)?.Submarine;
            if (sub == null) { return Worded.Line("departure.inwater", "在水裡"); }
            return port != null && sub != port && !sub.IsConnectedTo(port) ? Worded.Line("departure.elsewhere", "在別的地方") : "";
        }
    }
}
