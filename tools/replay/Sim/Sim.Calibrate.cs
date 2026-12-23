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
            "Docked it is far too idle: vanilla's own tidying (11 % of the bots' time on 12-22), hauling between boat and station (9 %) and standing by a",
            "  patient (7 %) aren't simulated. Say nothing about docked time from it.",
            "At sea on a calm evening it is about ten points too idle: tidying, hauling and escorts again (some 10 % of the bots' time on 12-22).",
            "Grants and hand-overs were higher in play: 2.22.6 and 2.23.0 passed jobs to and fro (mended in 2.23.1 to 2.25.0), and jobs failed after the way too.",
            "With an enemy vessel the played crew was busier (25 % idle): boarders, escorts and going outside are missing. Hands are found too easily: a hole got",
            "  its first hand after 17 s in play, here at once. Differences between parameters are therefore smaller here than in a real crisis.",
            "A flooding crisis is counted when the boat is too heavy or a big room full; the mod declares it earlier (245 s an hour on 12-18).",
            "A worn device waits too long in a fight here: vanilla's loop also takes hands the simulator leaves at their post.",
        };

        /// <summary>The played voyages and stays, simulated as they were: the same boat, crew size and minutes, the played version's failing jobs.</summary>
        private static int Calibrate(Dictionary<string, string> options)
        {
            int seeds = options.TryGetValue("seeds", out string v) ? int.Parse(v, CultureInfo.InvariantCulture) : 40;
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
                new Row("idle, % of the bots' time", 100 * facts.Places[place][2], Each(m => m.Share(SimDoing.Idle)), false),
                new Row("at a gun or the helm, %", 100 * facts.Places[place][4], Each(m => m.Share(SimDoing.Post)), false),
                new Row("tasks left for others, per hour", moves[0], Each(m => m.Parks / m.Hours), false),
                new Row("tasks handed over, per hour", moves[1], Each(m => m.Handovers / m.Hours), false),
                new Row("grants, per hour", moves[3], Each(m => m.Grants / m.Hours), false),
            };
            if (place != "sea") { return rows; }
            rows.Add(new Row("fights, per hour", facts.Fights, Each(m => m.Fights / m.Hours), true));
            rows.Add(new Row("at battle stations, % of the time", 100 * facts.FightShare, Each(m => 100.0 * m.Alarmed / m.Seconds), false));
            rows.Add(new Row("boat lost, % of evenings", 0, Each(m => m.BoatLost ? 100 : 0), false, "played: not lost, once each"));
            rows.Add(new Row("a flooding crisis, s per hour", facts.Crisis, Each(m => m.Crisis / m.Hours), false));
            rows.Add(new Row("patients with a clock, per hour", facts.Hurt, Each(m => m.Clocked / m.Hours), false));
            rows.Add(new Row("holes come up, per hour", facts.Breaches, Each(m => m.CameUp[(int)SimKind.Seal] / m.Hours), false, "played: breached rooms"));
            rows.Add(new Row("a hole: somebody sent, s (half)", facts.BreachHand, Each(m => Half(m.ToSent[(int)SimKind.Seal])), false, "3 s of it are put in"));
            rows.Add(new Row("a hole: shut, s (half)", facts.BreachShut, Each(m => Half(m.ToDone[(int)SimKind.Seal])), false));
            rows.Add(new Row("a worn device: whole, s (half)", facts.WearFixed.Middle, Each(m => Half(m.ToDone[(int)SimKind.Repair])), true, "the mending pace was set by it"));
            rows.Add(new Row("a worn device: whole, s (3 in 4)", facts.WearFixed.High, Each(m => At(m.ToDone[(int)SimKind.Repair], 0.75)), false));
            rows.Add(new Row("crew lost", 0, Each(m => m.CrewLost), false));
            return rows;
        }

        /// <summary>The figures side by side.</summary>
        private static void Table(string place, List<Row> rows)
        {
            Console.WriteLine($"\n  {place,-38} {"played",8} {"simulated (8 of 10)",24}");
            foreach (var r in rows)
            {
                if (r.Simulated.Count == 0) { Console.WriteLine($"  {r.Name,-38} {Number(r.Played, "0.#"),8} {"-",24}  {r.Note}"); continue; }
                bool outside = r.Played < At(r.Simulated, 0.01) - 1e-9 || r.Played > At(r.Simulated, 0.99) + 1e-9;
                Console.WriteLine($"  {r.Name,-38} {Number(r.Played, "0.#"),8} {Spread(r.Simulated, "0.#"),24}  {(r.Told ? "told" : outside ? "OUT" : "ok")}{(r.Note.Length > 0 ? "; " + r.Note : "")}");
            }
        }
    }
}
