// The crew simulator (2.26, inspect.ps1 sim): a whole evening of a boat, its crew and what goes wrong, with the mod's own Domain
// rules deciding. A tool for tuning: it says which way a parameter moves things and by how much more than chance; it is no check,
// no gate, and no proof of how the game behaves. `sim calibrate` holds it against a played evening and says where it is wrong.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace CrewWorkPriorities
{
    /// <summary>The simulator's commands.</summary>
    internal static partial class Sim
    {
        /// <summary>What decides for real, and what only stands in for it.</summary>
        private static readonly string[] StandIns =
        {
            "REAL (the mod's Domain code): the cost model and its weights, the layers and the assignment, tenure, stick, admission and worth of a lease,",
            "  the walk estimates, the stakes of patients and fires, how long a bleeding patient lasts, the split between guns and leaks under fire.",
            "STAND-INS (written after the code above Domain, or guessed): the board's solve gate and lease sweep, the stakes of holes, devices and posts, who",
            "  sits at which gun, the reserve's size, the watch, vanilla's repair loop, players; water, fire, wear and stores as simple rates.",
            "MISSING: minds (nobody declines), boarders, going outside, doors, oxygen, suits, stretchers, orders, surgery, a hand's thinking time.",
            "GUESSES: fires (neither played evening had one), how grave a wound is, how strong monsters are, what players do by themselves, how fast stores go.",
        };

        /// <summary>The commands' words.</summary>
        private const string Usage =
            "SIM usage: inspect.ps1 sim <command> [options]\n" +
            "  run                              one evening, told\n" +
            "  compare <set> [<set> ...]        sets against the present parameters over many seeds; a set is [name:]Key=value[,Key=value ...]\n" +
            "  sweep <Key=v1,v2,...>            the same for the values of one parameter\n" +
            "  calibrate                        the played evening beside the simulated one\n" +
            "  params [part of a name]          what can be set, with the present value\n" +
            "options: --boat small,played,large  --crew 4,10  --players 1  --evening 1222,1218,1218x3 (whose dangers: calm, an enemy vessel; x3: three times as many)\n" +
            "         --minutes 60  --seeds 24  --from 1  --seed 1  --lines 80  --kinds 1 (every kind of task under a comparison)";

        /// <summary>The command line; 0 when it ran, 2 on a usage error.</summary>
        internal static int Run(string[] args)
        {
            if (args.Length == 0) { Console.WriteLine(Usage); return 2; }
            // PowerShell takes an unquoted a,b for a list and hands it on as "a b".
            args = args.Select(a => a.Trim().Replace(' ', ',')).ToArray();
            try
            {
                var free = new List<string>();
                var options = new Dictionary<string, string>();
                for (int i = 1; i < args.Length; i++)
                {
                    if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length) { options[args[i].Substring(2)] = args[++i]; }
                    else { free.Add(args[i]); }
                }
                return args[0].ToLowerInvariant() switch
                {
                    "run" => Tell(options, free),
                    "compare" => Compare(options, free.Select(SimTuning.Parse).ToList()),
                    "sweep" => Compare(options, Values(free)),
                    "calibrate" => Calibrate(options),
                    "params" => Params(free.FirstOrDefault() ?? ""),
                    _ => Fail("no such command: " + args[0]),
                };
            }
            catch (Exception e) when (e is ArgumentException || e is FormatException || e is IOException || e is KeyNotFoundException) { return Fail(e.Message); }
        }

        private static int Fail(string why)
        {
            Console.WriteLine($"SIM {why}\n{Usage}");
            return 2;
        }

        /// <summary>The tools folder (the build lies in tools/work/replay).</summary>
        private static string Tools => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", ".."));

        /// <summary>"Key=1,2,3" as one set per value.</summary>
        private static List<SimTuning> Values(List<string> free)
        {
            var kv = (free.FirstOrDefault() ?? throw new ArgumentException("sweep what?")).Split('=');
            if (kv.Length != 2) { throw new ArgumentException("not Key=v1,v2,...: " + free[0]); }
            return kv[1].Split(',').Select(v => SimTuning.Parse($"{kv[0]}={v}")).ToList();
        }

        /// <summary>The evening the chores and the jobs are taken from (the newest log), and where the evenings lie.</summary>
        private const string Jobs = "1222";
        private static string Evening(string name) => Path.Combine(Tools, "samples", $"evening-{name}.tsv");

        /// <summary>The situations asked for: every boat with its crew in every evening's dangers.</summary>
        private static List<SimOptions> Situations(Dictionary<string, string> options, string boats, string crews, string evenings)
        {
            string Of(string key, string otherwise) => options.TryGetValue(key, out string v) ? v : otherwise;
            float F(string v) => float.Parse(v, CultureInfo.InvariantCulture);
            var facts = Of("evening", evenings).Split(',').Select(e => e.Split('x')).Select(e => (Name: e[0], Danger: e.Length > 1 ? F(e[1]) : 1f,
                Facts: e[0] == Jobs ? SimFacts.Load(Evening(Jobs)) : SimFacts.Load(Evening(Jobs), dangers: Evening(e[0])))).ToList();
            var boatNames = Of("boat", boats).Split(',');
            var crewSizes = Of("crew", crews).Split(',');
            var list = new List<SimOptions>();
            for (int b = 0; b < boatNames.Length; b++)
            {
                var boat = SimBoat.Load(Path.Combine(Tools, "replay", "boats", boatNames[b] + ".tsv"));
                // As many crews as boats: each boat has its own; else every crew on every boat.
                foreach (string crew in crewSizes.Length == boatNames.Length ? new[] { crewSizes[b] } : crewSizes)
                {
                    foreach (var evening in facts)
                    {
                        var s = new SimOptions { Boat = boat, Facts = evening.Facts, Evening = evening.Name, Crew = (int)F(crew), Players = (int)F(Of("players", "1")), Danger = evening.Danger, Fails = F(Of("fails", "0")) };
                        float scale = F(Of("minutes", "60")) / s.Legs.Sum(l => l.Minutes);
                        s.Legs = s.Legs.Select(l => (l.Dock, l.Minutes * scale)).ToList();
                        list.Add(s);
                    }
                }
            }
            return list;
        }

        /// <summary>One evening told: its timeline and its figures.</summary>
        private static int Tell(Dictionary<string, string> options, List<string> free)
        {
            var s = Situations(options, "played", "10", "1218")[0];
            s.Log = true;
            int seed = options.TryGetValue("seed", out string v) ? int.Parse(v, CultureInfo.InvariantCulture) : 1;
            int lines = options.TryGetValue("lines", out v) ? int.Parse(v, CultureInfo.InvariantCulture) : 80;
            var tuning = free.Count > 0 ? SimTuning.Parse(free[0]) : new SimTuning();
            var run = new SimRun(s, tuning, seed);
            var m = run.Play();
            Console.WriteLine($"SIM one evening, seed {seed}: {s.Words}, parameters \"{tuning.Name}\"");
            Console.WriteLine("  " + string.Join(", then ", s.Legs.Select(l => $"{l.Minutes:0} min {(l.Dock ? "docked" : "at sea")}")));
            foreach (var (at, text) in run.Story.Take(lines)) { Console.WriteLine($"  {(int)at / 60,3}:{(int)at % 60:00}  {text}"); }
            if (run.Story.Count > lines) { Console.WriteLine($"  ... {run.Story.Count - lines} lines more (--lines {run.Story.Count})"); }
            Console.WriteLine();
            foreach (var f in SimFigure.All) { Console.WriteLine($"  {f.Name,-38} {Number(f.Of(m), f.Format),8}"); }
            Console.WriteLine($"  the board: {m.Solves} solves, {m.Grants} grants, {m.Handovers} handed over, {m.Parks} left for something more urgent, {m.Resumed} taken up again, {m.PlayerTook} taken over by a player");
            Kinds(new[] { m });
            Foot();
            return 0;
        }

        /// <summary>Every kind of task: how many, how soon.</summary>
        private static void Kinds(IReadOnlyCollection<SimMeter> ms)
        {
            double hours = ms.Sum(m => m.Hours);
            Console.WriteLine($"\n  {"kind",-8} {"per hour",9} {"done",7} {"too late",9} {"sent s",9} {"first hand s (half, 9 in 10)",29} {"done s (half, 9 in 10)",25}");
            foreach (SimKind k in Enum.GetValues(typeof(SimKind)))
            {
                int came = ms.Sum(m => m.CameUp[(int)k]);
                if (came == 0) { continue; }
                var sent = ms.SelectMany(m => m.ToSent[(int)k]).ToList();
                var hand = ms.SelectMany(m => m.ToHand[(int)k]).ToList();
                var done = ms.SelectMany(m => m.ToDone[(int)k]).ToList();
                Console.WriteLine($"  {k.ToString().ToLowerInvariant(),-8} {Number(came / hours, "0.0"),9} {Number(100.0 * ms.Sum(m => m.Ended[(int)k]) / came, "0"),6}% {Number(100.0 * ms.Sum(m => m.Late[(int)k]) / came, "0"),8}% {Number(sent.Count == 0 ? double.NaN : sent.Average(), "0.0"),9} " +
                    $"{Number(At(hand, 0.5), "0") + ", " + Number(At(hand, 0.9), "0"),29} {Number(At(done, 0.5), "0") + ", " + Number(At(done, 0.9), "0"),25}");
            }
        }

        /// <summary>What was real and what was not, under every report.</summary>
        private static void Foot()
        {
            Console.WriteLine();
            foreach (string line in StandIns) { Console.WriteLine("  " + line); }
        }

        /// <summary>The parameters and their present values.</summary>
        private static int Params(string part)
        {
            var names = SimTuning.Keys.Concat(typeof(Weights).GetFields().Where(f => f.FieldType == typeof(float) && !f.IsStatic).Select(f => f.Name));
            foreach (string name in names.Where(n => n.Contains(part, StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine($"  {name,-24} {SimTuning.Now(name).ToString("0.####", CultureInfo.InvariantCulture)}{(name is "Stick" or "Tenure" ? "  (multiplies all of its kind)" : name == "Reserve" ? "  (below 0: the gunnery's own rule)" : "")}");
            }
            Console.WriteLine("  Out of reach (constants read inside the rules): ClearingHouse.ChurnCap, ClearingHouse.Horizon, LeaseRules.ClockLead and ClockWorth");
            return 0;
        }

        /// <summary>Every set in every situation with every seed; [set][situation][seed].</summary>
        private static SimMeter[][][] Play(IReadOnlyList<SimTuning> sets, IReadOnlyList<SimOptions> situations, int from, int seeds)
        {
            var all = sets.Select(_ => situations.Select(_ => new SimMeter[seeds]).ToArray()).ToArray();
            var jobs = Enumerable.Range(0, sets.Count * situations.Count * seeds);
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount * 2 / 3) }, i =>
            {
                int seed = i % seeds, situation = i / seeds % situations.Count, set = i / seeds / situations.Count;
                all[set][situation][seed] = new SimRun(situations[situation], sets[set], from + seed).Play();
            });
            return all;
        }

        /// <summary>A number, "-" when there is none.</summary>
        private static string Number(double v, string format) => double.IsNaN(v) || double.IsInfinity(v) ? "-" : v.ToString(format, CultureInfo.InvariantCulture);

        /// <summary>The value a share of the list is below (NaN: an empty list).</summary>
        private static double At(List<double> v, double share)
        {
            if (v.Count == 0) { return double.NaN; }
            var s = v.OrderBy(x => x).ToList();
            return s[Math.Min(s.Count - 1, (int)(share * s.Count))];
        }
    }
}
