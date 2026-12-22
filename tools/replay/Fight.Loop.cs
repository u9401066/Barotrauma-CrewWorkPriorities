// 2.25.2 (package F; final review F5): the closed loop of replay fight. A made-up ship is shot at for 240 s by salvos of uneven size
// and pace, and what the crew does changes what it is told two seconds later. Two ships: one with every door open (one
// compartment, one set of pumps) and one with four closed compartments the salvos wander through. The game's own rule and seat
// clock decide (FightRepair, FightSeats), told as the game tells them: rates as 30 s averages, the guns' effect measured. Counted
// per run: changes of the seats at the guns, gunners called off, ships lost; and the ships the fixed shares of 2.25.1 lose in the
// same fights (roughly: 60 % off the guns in a crisis, 40 % with three holes). The pace and size of the salvos are chosen where the
// split tips. Per 240 s, guns that work / half work / do nothing:
//   the rule as reviewed (one tank, no seat clock): seat changes 4.9 / 7.5 / 8.7, call-offs 1.7 / 2.8 / 3.4, ships lost 82 / 278 / 280 of 768;
//   with compartments, proof and the seat clock:    seat changes 2.2 / 2.6 / 2.2, call-offs 0.5 / 0.9 / 0.8, ships lost 85 / 264 / 251;
//   the effect counted in whole turrets, as the game does, and no hand without a hole called off its gun: seat changes 2.3 / 2.6 / 2.1, call-offs 0.5 / 1.0 / 0.8, ships lost 112 / 255 / 250.
// Tried and dropped: no second gun on a ship too heavy already (187 to 228 ships lost with guns that work: the fight never ends).
using System;

namespace CrewWorkPriorities
{
    /// <summary>The closed loop with irregular salvos.</summary>
    internal static partial class Fight
    {
        /// <summary>Seat changes and call-offs per run: at most, on average over all runs, and in the worst group (one crew, one salvo).</summary>
        private const float MostChanges = 3f, MostCallOffs = 1f, GroupChanges = 8f, GroupCallOffs = 4f;
        /// <summary>Ships lost: at most this many times what the fixed shares lose.</summary>
        private const float LossesToShares = 1.05f;
        private const int Seeds = 6;
        /// <summary>Gun-seconds per enemy turret (Gunnery.Balance's TurretWork).</summary>
        private const float Turret = 60f;

        /// <summary>Every crew against every pace and size of salvo on both ships, with guns that work, half work and do nothing; how many times a limit is passed.</summary>
        private static int Loops()
        {
            int bad = 0;
            foreach (float effect in new[] { 0.7f, 0.3f, 0.1f }) { bad += Loops(effect); }
            return bad;
        }

        /// <summary>The same with guns of this much <paramref name="effect"/> (1: as expected of them; at 0.1 they do next to nothing).</summary>
        private static int Loops(float effect)
        {
            int runs = 0, changes = 0, calls = 0, lost = 0, worstRun = 0, shares = 0;
            float worstChanges = 0f, worstCalls = 0f;
            string where = "";
            foreach (bool open in new[] { true, false })
            {
                int shipRuns = 0, shipChanges = 0, shipCalls = 0, shipLost = 0;
                foreach (int pace in new[] { 4, 6, 9, 13 })
                {
                    foreach (float salvo in new[] { 3000f, 6000f, 12000f, 24000f })
                    {
                        foreach (var (hands, reach) in new[] { (3, 2), (4, 3), (6, 4), (8, 5) })
                        {
                            int c = 0, o = 0;
                            for (int seed = 1; seed <= Seeds; seed++)
                            {
                                var (moved, off, sunk) = Loop(seed, effect, open, hands, reach, salvo, pace, fixedShares: false);
                                c += moved; o += off; worstRun = Math.Max(worstRun, moved);
                                if (sunk) { shipLost++; }
                                if (Loop(seed, effect, open, hands, reach, salvo, pace, fixedShares: true).Lost) { shares++; }
                                shipRuns++;
                            }
                            shipChanges += c; shipCalls += o;
                            if (c > worstChanges * Seeds) { (worstChanges, where) = (c / (float)Seeds, $"{(open ? "open" : "closed")}, {hands} hands, {reach} guns, {salvo:0} every {pace} s"); }
                            worstCalls = Math.Max(worstCalls, o / (float)Seeds);
                        }
                    }
                }
                runs += shipRuns; changes += shipChanges; calls += shipCalls; lost += shipLost;
            }
            bool fine = changes <= MostChanges * runs && calls <= MostCallOffs * runs && worstChanges <= GroupChanges && worstCalls <= GroupCallOffs && lost <= LossesToShares * shares;
            Console.WriteLine($"FIGHT loops effect={effect:0.0} runs={runs} seat changes {changes / (float)runs:0.00} (worst group {worstChanges:0.0}: {where}; worst run {worstRun}) call-offs {calls / (float)runs:0.00} (worst group {worstCalls:0.0}) per 240 s, ships lost {lost} (fixed shares {shares}): {(fine ? "ok" : "BAD")}");
            return fine ? 0 : 1;
        }

        /// <summary>The guns the fixed shares of 2.25.1 man: a crisis (dry rooms full within 60 s, or two holes a hand; held 30 s) keeps 60 % off them, three holes 40 %, else one hand.</summary>
        private static int Shares(FightRoom[] rooms, int hands, int reach, double now, ref double crisis)
        {
            float space = 0f, rate = 0f, holes = 0f;
            foreach (var r in rooms) { space += r.Space; rate += Math.Max(0f, r.Flow - r.Pump); holes += r.Holes; }
            if ((rate > 0f && space / rate < 60f) || holes >= Math.Max(3, 2 * hands)) { crisis = now; }
            int off = now - crisis < 30.0 ? (int)Math.Round(hands * 0.6f) : holes >= 3f ? (int)Math.Round(hands * 0.4f) : hands >= 3 ? 1 : 0;
            return Math.Min(reach, Math.Max(1, hands - off));
        }

        /// <summary>One run: seat changes, call-offs, and whether the ship was lost.</summary>
        private static (int Changes, int CallOffs, bool Lost) Loop(int seed, float effect, bool open, int hands, int reach, float salvo, int pace, bool fixedShares)
        {
            var random = new Random(seed);
            float[] volume = open ? new[] { 600000f } : new[] { 200000f, 120000f, 200000f, 80000f }, pumps = open ? new[] { 9000f } : new[] { 6000f, 5000f, 7000f, 0f };
            int n = volume.Length;
            float[] water = new float[n], holes = new float[n], flow = new float[n], hit = new float[n];
            float work = 300f, spent = 0f, opened = 0f, budget = 150000f, hole = 6000f, fade = MathF.Exp(-1f / 30f);
            int guns = 0, seated = 0, changes = 0, off = 0, target = random.Next(n), heavy = 0;
            double sitsAt = 0, crisis = double.NegativeInfinity;
            var seats = new FightSeats();
            for (int t = 1; t <= 240 && work > 0f; t++)
            {
                opened *= fade;
                for (int i = 0; i < n; i++) { hit[i] *= fade; }
                if (t % pace == random.Next(3))
                {
                    float size = salvo * (0.3f + 1.4f * (float)random.NextDouble());
                    flow[target] += size; holes[target] += size / hole; hit[target] += size; opened += size;
                    if (random.NextDouble() < 0.3) { target = random.Next(n); }
                }
                seated = guns < seated ? guns : t >= sitsAt ? guns : seated;
                work = Math.Max(0f, work - seated * effect);
                spent += seated;
                int menders = hands - guns;
                float weight = 0f, noise = 0.5f + (float)random.NextDouble();
                for (int i = 0; i < n; i++)
                {
                    int here = Math.Min(menders, (int)MathF.Ceiling(holes[i]));
                    menders -= here;
                    float shut = Math.Min(holes[i], here / 12f * noise);
                    if (holes[i] > 0f) { flow[i] *= 1f - shut / holes[i]; holes[i] -= shut; }
                    if (holes[i] < 0.02f) { holes[i] = flow[i] = 0f; }
                    water[i] = Math.Clamp(water[i] + flow[i] - pumps[i], 0f, volume[i]);
                    weight += water[i];
                }
                heavy = weight >= budget ? heavy + 1 : 0;
                if (heavy >= 200) { return (changes, off, true); }
                if (t % 2 != 0) { continue; }
                var rooms = new FightRoom[n];
                for (int i = 0; i < n; i++) { rooms[i] = new FightRoom { Water = water[i], Space = volume[i] - water[i], Holes = MathF.Ceiling(holes[i]), Flow = flow[i], Pump = pumps[i], Hit = hit[i] }; }
                // As the game sees it: whole turrets, nothing of the one being shot at.
                float left = MathF.Ceiling(work / Turret) * Turret;
                var f = new FightRepairFacts
                {
                    Hands = hands, GunsReach = reach, GunsHeld = guns, GunWalk = 8f, Attacker = FightAttacker.Known, Attack = left, GunRate = FightRepair.GunRateFrom(300f - left, spent, 90f), GunProven = FightRepair.ProvenFrom(300f - left, spent, 90f),
                    DamageRate = opened / 30f, NewHole = hole, MendSeconds = 12f, Rooms = rooms, ToHeavy = budget - weight, SinkSeconds = 200f - heavy,
                };
                int want = fixedShares ? Shares(rooms, hands, reach, t, ref crisis) : seats.Step(ref f, t);
                if (want == guns) { continue; }
                changes++;
                if (want < guns) { off++; } else { sitsAt = t + 8; }
                guns = want;
            }
            return (changes, off, false);
        }
    }
}
