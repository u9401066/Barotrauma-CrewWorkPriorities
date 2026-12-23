// The crew simulator: held against the two played evenings whose rates it draws. Rates that were put in come out again and prove
// nothing; the figures marked "told" are those. The others were not put in: there the simulator can be wrong, and says where.
// The played crews ran older versions (2.23.0 calm, 2.22.6 with the enemy vessel), the simulator the rules as they are now.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The calibration.</summary>
    internal static partial class Sim
    {
        /// <summary>One figure of the log beside the simulated one; <paramref name="Told"/>: the log's figure went into the simulator.</summary>
        private readonly record struct Row(string Name, double Played, List<double> Simulated, bool Told, string Note = "");

        /// <summary>What the comparison of 2026-12-23 showed; look again when a newer evening is added.</summary>
        private static readonly string[] Wrong =
        {
            "Docked it is far too idle, by 23 points: vanilla's own tidying (8 % of the bots' time docked on 12-22), hauling between boat and station (5 %)",
            "  and standing by a patient (4 %) aren't simulated. Say nothing about docked time from it.",
            "At sea on a calm evening it is about 15 points too idle: tidying, hauling, escorts and standing by again (some 10 % of the bots' time on 12-22).",
            "Grants and hand-overs were higher in play: 2.22.6 and 2.23.0 passed jobs to and fro (mended in 2.23.1 to 2.25.0), and jobs failed after the way too.",
            "With an enemy vessel the played crew was busier (25 % without a job, here nearly twice that): boarders, escorts and going outside are missing. Hands are found",
            "  too easily: a breached room got its first hand after 17 s in play, here at once. Differences between parameters are therefore smaller here than in a real crisis.",
            "A flooding crisis is counted when the boat is too heavy or a big room full; the mod declares it earlier (245 s an hour on 12-18, here about half).",
            "A worn device waits too long in a fight here (3 in 4 whole after three minutes, played 17 s): vanilla's loop also takes hands the simulator leaves at their post.",
        };

        /// <summary>The played voyages and stays, simulated as they were: the same boat, crew size and minutes, the played version's failing jobs.</summary>
        private static int Calibrate(Dictionary<string, string> options)
        {
            int seeds = Whole(options, "seeds", 40);
            options.TryAdd("fails", "1");
            Console.WriteLine($"SIM calibrate: the two played evenings, each simulated {seeds} times with the boat, the crew and the minutes it had");
            foreach (var s in Situations(options, "played", "10", "1222,1218"))
            {
                var facts = s.Facts;
                foreach (string place in new[] { "sea", "dock" })
                {
                    bool dock = place == "dock";
                    if (dock && s.Evening != Jobs) { continue; }
                    int crew = (int)Math.Round(facts.Places[place][1]);
                    float minutes = facts.Places[place][0];
                    var leg = new SimOptions { Boat = s.Boat, Facts = facts, Evening = s.Evening, Crew = crew, Players = s.Players, Danger = s.Danger, Fails = s.Fails, Legs = new List<(bool, float)> { (dock, minutes) } };
                    var ms = Play(new[] { new SimTuning() }, new[] { leg }, 1, seeds)[0][0];
                    Table($"{s.Evening} {(dock ? "docked" : "at sea")}, {minutes:0} min, {crew} bots", Rows(place, facts, ms));
                    if (!dock) { Kinds(ms); }
                }
            }
            Console.WriteLine("\n  An evening is one draw: 8 of 10 simulated evenings lie in the brackets. OUT: the played figure lies outside of 98 of 100.");
            Console.WriteLine("  Where it is wrong, and why as far as the logs show:");
            foreach (string line in Wrong) { Console.WriteLine("  - " + line); }
            Foot();
            return 0;
        }

        /// <summary>The figures both have.</summary>
        private static List<Row> Rows(string place, SimFacts facts, SimMeter[] ms)
        {
            List<double> Each(Func<SimMeter, double> of) => ms.Select(of).Where(x => !double.IsNaN(x)).ToList();
            double Half(List<double> v) => At(v, 0.5);
            var moves = facts.Moves[place];
            var rows = new List<Row>
            {
                // The trace names what the game has a hand do: "idle" for a reserve hand without a job too, "operateweapons" from the first step of the way.
                new Row("no job of its own, % of the bots' time", 100 * facts.Places[place][2], Each(m => m.Percent(m.Time[(int)SimDoing.Idle] + m.Time[(int)SimDoing.Standby])), false, "idle, or kept in reserve and idle"),
                new Row("at a gun or the helm, or on the way, %", 100 * facts.Places[place][4], Each(m => m.Percent(m.Time[(int)SimDoing.Post] + m.ToPost)), false),
                new Row("tasks left for others, per hour", moves[0], Each(m => m.Parks / m.Hours), false),
                new Row("tasks handed over, per hour", moves[1], Each(m => m.Handovers / m.Hours), false),
                new Row("grants, per hour", moves[3], Each(m => (m.Grants - m.Passing) / m.Hours), false),
            };
            if (place != "sea") { return rows; }
            rows.Add(new Row("fights, per hour", facts.Fights, Each(m => m.Fights / m.Hours), true));
            rows.Add(new Row("a fight without a vessel, s (half)", facts.FightSeconds.Middle, Each(m => Half(m.FightLasted)), true, "the attackers' strength was set by it"));
            rows.Add(new Row("at battle stations, % of the time", 100 * facts.FightShare, Each(m => 100.0 * m.Alarmed / m.Seconds), false));
            rows.Add(new Row("boat lost, % of evenings", 0, Each(m => m.BoatLost ? 100 : 0), false, "played: not lost, once each"));
            rows.Add(new Row("a flooding crisis, s per hour", facts.Crisis, Each(m => m.Crisis / m.Hours), false));
            rows.Add(new Row("patients with a clock, per hour", facts.Hurt, Each(m => m.Clocked / m.Hours), false));
            rows.Add(new Row("rooms breached, per hour", facts.Breaches, Each(m => m.Breached / m.Hours), facts.Vessels > 0f, facts.Vessels > 0f ? "a vessel's blows were set by it" : ""));
            rows.Add(new Row("a breached room: somebody sent, s (half)", facts.BreachHand, Each(m => Half(m.RoomSent)), false, "3 s of it are put in"));
            rows.Add(new Row("a breached room: tight, s (half)", facts.BreachShut, Each(m => Half(m.RoomShut)), false));
            rows.Add(new Row("a worn device: whole, s (half)", facts.WearFixed.Middle, Each(m => Half(m.Whole)), true, "the mending pace was set by it"));
            rows.Add(new Row("a worn device: whole, s (3 in 4)", facts.WearFixed.High, Each(m => At(m.Whole, 0.75)), false));
            rows.Add(new Row("crew lost", 0, Each(m => m.CrewLost), false));
            return rows;
        }

        /// <summary>The figures side by side.</summary>
        private static void Table(string place, List<Row> rows)
        {
            Console.WriteLine($"\n  {place,-42} {"played",8} {"simulated (8 of 10)",24}");
            foreach (var r in rows)
            {
                if (r.Simulated.Count == 0) { Console.WriteLine($"  {r.Name,-42} {Number(r.Played, "0.#"),8} {"-",24}  {r.Note}"); continue; }
                bool outside = r.Played < At(r.Simulated, 0.01) - 1e-9 || r.Played > At(r.Simulated, 0.99) + 1e-9;
                Console.WriteLine($"  {r.Name,-42} {Number(r.Played, "0.#"),8} {Spread(r.Simulated, "0.#"),24}  {(r.Told ? "told" : outside ? "OUT" : "ok")}{(r.Note.Length > 0 ? "; " + r.Note : "")}");
            }
        }
    }
}
