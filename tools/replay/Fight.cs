// 2.25.2 (package F): replay fight <facts.tsv>: the balance between the guns and the leaks (Domain/Ship/FightRepair, the mod's own
// code) on written-down situations: the 12-18 fight's seconds and made-up ones (tools/samples/fight.tsv). A row states what a
// player would expect (the least and most hands at guns); the runner prints what the rule does with every split's forecast.
// Then the opposite mistake is looked for on 20,000 mixed situations: a split that keeps more hands at the guns although fewer
// would have ended better for the ship ("shoots while the ship floods"); one is a failure.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The fight mode of the replay runner.</summary>
    internal static class Fight
    {
        /// <summary>Mixed situations looked at for the opposite mistake.</summary>
        private const int Mixed = 20000;

        /// <summary>Runs the file's rows and the mixed situations; 0 fine, 1 a row outside its range or a flooding crew at the guns, 2 usage.</summary>
        internal static int Run(string file)
        {
            if (file == null || !File.Exists(file))
            {
                Console.WriteLine("FIGHT usage: inspect.ps1 fight [facts.tsv]");
                return 2;
            }
            string[] head = null;
            int rows = 0, bad = 0;
            foreach (string line in File.ReadLines(file))
            {
                if (line.Length == 0 || line[0] == '#') { continue; }
                var cells = line.Split('\t');
                if (head == null) { head = cells; continue; }
                var row = head.Zip(cells, (h, c) => (h, c)).ToDictionary(p => p.h, p => p.c);
                float N(string key) => row[key] == "inf" ? float.PositiveInfinity : float.Parse(row[key], CultureInfo.InvariantCulture);
                var f = new FightRepairFacts
                {
                    Hands = (int)N("hands"), GunsReach = (int)N("reach"), GunsHeld = (int)N("held"), GunsFixed = (int)N("players"), Runners = (int)N("runners"),
                    GunWalk = N("walk"), Attack = N("attack"), GunRate = N("rate"), DamageRate = N("damage"), Inflow = N("inflow"), Pumped = N("pumped"),
                    HoleFlow = N("hole"), MendSeconds = N("mend"), Water = N("water"), ToHeavy = N("toheavy"), ToFull = N("tofull"), SinkSeconds = N("sink"),
                };
                var c = FightRepair.Choose(f);
                bool fine = c.Guns >= N("min") && c.Guns <= N("max");
                rows++;
                if (!fine) { bad++; }
                var splits = new List<string>();
                for (int g = 0; g <= FightRepair.MostGuns(f); g++) { splits.Add(Words(FightRepair.Play(f, g))); }
                int runners = c.Guns + f.GunsFixed > 0 ? f.Runners : 0;
                Console.WriteLine($"FIGHT {(fine ? "ok " : "BAD")} {row["name"]}: guns {c.Guns}{(f.GunsFixed > 0 ? $"+{f.GunsFixed}" : "")}, ammunition {runners}, leaks {Math.Max(0, f.Hands - c.Guns - runners)} | {string.Join("; ", splits)}");
            }
            int flooding = Flooding();
            Console.WriteLine($"FIGHT rows={rows} bad={bad} mixed={Mixed} flooding-at-the-guns={flooding}");
            return bad > 0 || flooding > 0 ? 1 : 0;
        }

        /// <summary>"2 afloat, over in 64 s" / "0 lost at 29 s".</summary>
        private static string Words(in FightForecast p) =>
            $"{p.Guns} {p.Outcome.ToString().ToLowerInvariant()}{(p.Outcome == FightOutcome.Lost ? $" at {p.Lasts:0} s" : "")}, {(p.FightEnds >= FightRepair.FightMost ? "never over" : $"over in {p.FightEnds:0} s")}";

        /// <summary>Mixed situations (the same every run) where the chosen split ends worse for the ship than one with fewer hands at the guns.</summary>
        private static int Flooding()
        {
            uint seed = 20261218;
            float Next(float low, float high)
            {
                seed = unchecked(seed * 1664525u + 1013904223u);
                return low + (high - low) * ((seed >> 8) / 16777216f);
            }
            int found = 0;
            for (int i = 0; i < Mixed; i++)
            {
                int hands = (int)Next(0f, 13f), reach = (int)Next(0f, 8f);
                var f = new FightRepairFacts
                {
                    Hands = hands, GunsReach = reach, GunsHeld = (int)Next(0f, reach + 1f), GunsFixed = (int)Next(0f, 1.3f), Runners = (int)Next(0f, 2f), VitalHands = (int)Next(0f, 3f),
                    GunWalk = Next(1f, 30f), Attack = Next(0f, 1f) < 0.1f ? 0f : Next(5f, 500f), GunRate = Next(0.05f, 1.2f), DamageRate = Next(0f, 3500f),
                    Inflow = Next(0f, 1f) < 0.2f ? 0f : Next(100f, 90000f), Pumped = Next(0f, 20000f), HoleFlow = Next(500f, 16000f), MendSeconds = Next(8f, 25f),
                    Water = Next(0f, 200000f), ToHeavy = Next(0f, 400000f), ToFull = Next(100000f, 2000000f), SinkSeconds = Next(30f, 3000f),
                };
                var chosen = FightRepair.Choose(f);
                for (int g = 0; g < chosen.Guns; g++)
                {
                    if (FightRepair.Play(f, g).Outcome > chosen.Outcome) { found++; break; }
                }
            }
            return found;
        }
    }
}
