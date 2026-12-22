// 2.25.2 (package F): replay fight <facts.tsv>: the balance between the guns and the leaks (Domain/Ship/FightRepair, the mod's own
// code). Three parts, exit 1 when one fails:
// 1. written-down situations (tools/samples/fight.tsv): seconds of the 12-18 fight and made-up ones, each with the least and most
//    hands at guns a player would expect and, where it matters, what the forecast may not say;
// 2. 20,000 mixed situations, a third of them with a full compartment, a ship too heavy already, an attacker nobody sees or one
//    that is silent: a split that keeps more hands at the guns although fewer would have ended better for the ship ("shoots while
//    the ship floods"), a flooded or overweight ship called afloat, a ship with holes and nobody on them although hands are there;
// 3. the closed loop (Fight.Loop.cs): seat changes and call-offs when salvos are irregular.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The fight mode of the replay runner.</summary>
    internal static partial class Fight
    {
        /// <summary>Mixed situations looked at for the opposite mistake.</summary>
        private const int Mixed = 20000;

        /// <summary>Runs the three parts; 0 fine, 1 something failed, 2 usage.</summary>
        internal static int Run(string file)
        {
            if (file == null || !File.Exists(file))
            {
                Console.WriteLine("FIGHT usage: inspect.ps1 fight [facts.tsv]");
                return 2;
            }
            int bad = Rows(file), wrong = Search();
            return bad + wrong + Loops() > 0 ? 1 : 0;
        }

        /// <summary>The written-down situations; the rows outside their range.</summary>
        private static int Rows(string file)
        {
            string[] head = null;
            int rows = 0, bad = 0;
            foreach (string line in File.ReadLines(file))
            {
                if (line.Length == 0 || line[0] == '#') { continue; }
                var cells = line.Split('\t');
                if (head == null) { head = cells; continue; }
                var row = head.Zip(cells, (h, c) => (h, c)).ToDictionary(p => p.h, p => p.c);
                float N(string key) => Number(row[key]);
                var f = new FightRepairFacts
                {
                    Hands = (int)N("hands"), OtherHands = (int)N("other"), GunsReach = (int)N("reach"), GunsHeld = (int)N("held"), GunsFixed = (int)N("fixed"), Runners = (int)N("runners"),
                    GunWalk = 8f, MendSeconds = 12f, NewHole = 4000f, GunRate = N("rate"), GunProven = N("shown"), DamageRate = N("damage"), ToHeavy = N("toheavy"), SinkSeconds = N("sink"),
                    Attacker = row["attack"] switch { "unknown" => FightAttacker.Unknown, "silent" => FightAttacker.Silent, _ => FightAttacker.Known },
                    Attack = row["attack"] is "unknown" or "silent" ? 0f : N("attack"),
                    Rooms = row["rooms"] == "-" ? null : row["rooms"].Split(';').Select(Room).ToArray(),
                };
                var c = FightRepair.Choose(f);
                bool fine = c.Guns >= N("min") && c.Guns <= N("max") && !row["not"].Split(',').Contains(c.Outcome.ToString().ToLowerInvariant());
                rows++;
                if (!fine) { bad++; }
                var splits = new List<string>();
                for (int g = 0; g <= FightRepair.MostGuns(f); g++) { splits.Add(Words(FightRepair.Play(f, g))); }
                int runners = c.Guns + f.GunsFixed > 0 ? f.Runners : 0;
                Console.WriteLine($"FIGHT {(fine ? "ok " : "BAD")} {row["name"]}: guns {c.Guns}{(f.GunsFixed > 0 ? $"+{f.GunsFixed}" : "")}, ammunition {runners}, leaks {Math.Max(0, f.Hands - f.OtherHands - c.Guns - runners)}, {c.Outcome.ToString().ToLowerInvariant()} | {string.Join("; ", splits)}");
            }
            Console.WriteLine($"FIGHT rows={rows} bad={bad}");
            return bad;
        }

        private static float Number(string text) => text == "inf" ? float.PositiveInfinity : float.Parse(text, CultureInfo.InvariantCulture);

        /// <summary>One compartment: water/space/holes/flow/pump/hit, then optionally the seep and "tank".</summary>
        private static FightRoom Room(string text)
        {
            var p = text.Trim().Split('/');
            return new FightRoom
            {
                Water = Number(p[0]), Space = Number(p[1]), Holes = Number(p[2]), Flow = Number(p[3]), Pump = Number(p[4]), Hit = Number(p[5]),
                Seep = p.Length > 6 && p[6] != "tank" ? Number(p[6]) : 0f, Tank = p[^1] == "tank",
            };
        }

        /// <summary>"2 afloat, over in 64 s" / "0 lost at 29 s".</summary>
        private static string Words(in FightForecast p) =>
            $"{p.Guns} {p.Outcome.ToString().ToLowerInvariant()}{(p.Outcome == FightOutcome.Lost ? $" at {p.Lasts:0} s" : "")}, {(p.FightEnds >= FightRepair.FightMost ? "never over" : $"over in {p.FightEnds:0} s")}";

        /// <summary>The mixed situations; how many show one of the mistakes.</summary>
        private static int Search()
        {
            uint seed = 20261218;
            float Next(float low, float high)
            {
                seed = unchecked(seed * 1664525u + 1013904223u);
                return low + (high - low) * ((seed >> 8) / 16777216f);
            }
            bool Chance(float p) => Next(0f, 1f) < p;
            int flooding = 0, afloat = 0, deserted = 0, full = 0, overweight = 0, unseen = 0, silent = 0;
            for (int i = 0; i < Mixed; i++)
            {
                int hands = (int)Next(0f, 13f), reach = (int)Next(0f, 8f), n = (int)Next(0f, 6f);
                var rooms = new FightRoom[n];
                bool drowned = false;
                float dry = 0f;
                for (int r = 0; r < n; r++)
                {
                    float volume = Next(30000f, 900000f);
                    bool tank = r > 0 && Chance(0.15f), wet = Chance(0.5f), filled = Chance(0.12f);
                    float water = filled ? volume : wet ? Next(0f, volume) : 0f;
                    float holes = Chance(0.5f) ? (float)Math.Floor(Next(1f, 8f)) : 0f;
                    rooms[r] = new FightRoom
                    {
                        Water = tank ? 0f : water, Space = tank ? volume : volume - water, Holes = holes, Flow = holes * Next(30f, 16000f), Pump = Chance(0.5f) ? Next(1000f, 20000f) : 0f,
                        Hit = Chance(0.5f) ? Next(1f, 10f) : 0f, Seep = Chance(0.1f) ? Next(100f, 5000f) : 0f, Tank = tank,
                    };
                    if (!tank) { dry += volume; }
                }
                foreach (var r in rooms) { drowned |= !r.Tank && r.Space <= 0f && r.Water >= dry * 0.05f; }
                var attacker = Chance(0.12f) ? FightAttacker.Unknown : Chance(0.12f) ? FightAttacker.Silent : FightAttacker.Known;
                float toHeavy = Chance(0.05f) ? float.PositiveInfinity : Chance(0.2f) ? -Next(0f, 300000f) : Next(1f, 400000f);
                var f = new FightRepairFacts
                {
                    Hands = hands, OtherHands = Chance(0.2f) ? (int)Next(1f, 4f) : 0, GunsReach = reach, GunsHeld = (int)Next(0f, reach + 1f), GunsFixed = (int)Next(0f, 1.3f),
                    Runners = (int)Next(0f, 2f), VitalHands = (int)Next(0f, 3f), GunWalk = Next(1f, 30f), Attacker = attacker, Attack = attacker == FightAttacker.Known ? Next(5f, 500f) : 0f,
                    GunRate = Next(0.05f, 1.2f), GunProven = Chance(0.4f) ? 0f : Next(0f, 1f), DamageRate = Next(0f, 3500f), NewHole = Next(500f, 16000f), MendSeconds = Next(8f, 25f), Rooms = rooms, ToHeavy = toHeavy,
                    SinkSeconds = Chance(0.2f) ? float.PositiveInfinity : Chance(0.05f) ? 0f : Next(30f, 3000f), WasAfloat = Chance(0.5f),
                };
                if (drowned) { full++; }
                if (toHeavy <= 0f) { overweight++; }
                if (attacker == FightAttacker.Unknown) { unseen++; }
                if (attacker == FightAttacker.Silent) { silent++; }
                var chosen = FightRepair.Choose(f);
                for (int g = 0; g < chosen.Guns; g++)
                {
                    if (FightRepair.Play(f, g).Outcome > chosen.Outcome) { flooding++; break; }
                }
                if (chosen.Outcome == FightOutcome.Afloat && (drowned || toHeavy <= 0f)) { afloat++; }
                // Two hands free of anything else and a hole: one of them is on it. The attacker silent: no gun beyond the last.
                int free = hands - f.OtherHands, welders = free - chosen.Guns;
                if (f.Holes > 0 && free >= 2 && welders < 1) { deserted++; }
                else if (f.Holes > 0 && chosen.Guns > 1 && attacker == FightAttacker.Silent) { deserted++; }
            }
            Console.WriteLine($"FIGHT mixed={Mixed} (with a full compartment {full}, too heavy {overweight}, attacker unseen {unseen}, silent {silent}): flooding-at-the-guns={flooding} flooded-called-afloat={afloat} holes-deserted={deserted}");
            return flooding + afloat + deserted;
        }
    }
}
