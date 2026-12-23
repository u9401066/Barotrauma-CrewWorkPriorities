// The crew simulator: what comes up. The rates are the played evenings' (SimFacts): 12-22 calm, 12-18 with an enemy vessel. Where
// the logs are silent (fires, how bad a wound is) it is a guess, marked GUESS here and named in Sim.StandIns.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The events of an evening: chores, noises, wounds, wear, fights.</summary>
    internal sealed partial class SimRun
    {
        /// <summary>Something attacks.</summary>
        private sealed class SimFight
        {
            /// <summary>When it is seen, when it is at the hull, when it gives up; silent since (the crew stays at battle stations a while).</summary>
            public double Seen, Contact, GiveUp, SilentAt = double.NaN;
            public bool Silent => !double.IsNaN(SilentAt);
            /// <summary>Gun-seconds left and at the start, what one gun-second really does.</summary>
            public float Work, Whole, Effect;
            /// <summary>An enemy vessel (else monsters); seconds between its blows; the chance that one lands elsewhere than the last, makes a hole, and hits somebody there.</summary>
            public bool Vessel;
            public int Pace;
            public float MoveChance, HoleChance, HitChance;
            /// <summary>The room it is at now.</summary>
            public int Room;
        }

        private readonly List<(double At, string What, int Number)> coming = new List<(double, string, int)>();
        private readonly List<SimDevice> reach = new List<SimDevice>();
        private SimFight fight;
        /// <summary>Seconds at battle stations after the attacker is silent.</summary>
        private const double Settles = 30.0;
        private int nextComing;
        private double lastBlow = double.NegativeInfinity;
        /// <summary>Inflow opened lately (a 30 s average, as the game measures it).</summary>
        private float opened;

        /// <summary>Draws what comes up this evening, the same for every parameter set of this seed.</summary>
        private void Schedule()
        {
            float Jobs(string place, string family) => facts.Of(place, family)?.PerHour ?? 0f;
            (string What, float Dock, float Sea)[] kinds =
            {
                ("chore", Jobs("dock", "chore"), Jobs("sea", "chore")), ("stock", Jobs("dock", "stock"), Jobs("sea", "stock")), ("look", Jobs("dock", "look"), Jobs("sea", "look")),
                ("upkeep", Jobs("dock", "upkeep"), Jobs("sea", "upkeep")), ("asked", Jobs("dock", "player"), Jobs("sea", "player")), ("care", Jobs("dock", "care"), Jobs("sea", "care")),
                ("wear", 0f, facts.Wear), ("fight", 0f, Math.Max(0f, facts.Fights - facts.Vessels) * o.Danger), ("vessel", 0f, facts.Vessels * o.Danger),
                // GUESS: a fire by accident every three hours at sea (neither evening had one); more start in devices a blow breaks.
                ("fire", 0f, 0.33f * o.Danger),
            };
            for (int k = 0; k < kinds.Length; k++)
            {
                double t = 0;
                for (int n = 0; ; n++)
                {
                    float rate = DockedAt(t) ? kinds[k].Dock : kinds[k].Sea;
                    // No rate here: on to the next leg, a minute at a time.
                    t += rate <= 0f ? 60.0 : -Math.Log(1.0 - dice.Next(SimStream.Arrive, k * 100000L + n)) * 3600.0 / rate;
                    if (t >= end) { break; }
                    if (rate > 0f && (DockedAt(t) ? kinds[k].Dock : kinds[k].Sea) > 0f) { coming.Add((t, kinds[k].What, k * 100000 + n)); }
                }
            }
            coming.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.Number.CompareTo(b.Number));
        }

        /// <summary>This second's arrivals.</summary>
        private void Arrive()
        {
            while (nextComing < coming.Count && coming[nextComing].At <= now)
            {
                var (_, what, n) = coming[nextComing++];
                switch (what)
                {
                    case "chore": Job(SimKind.Chore, "chore", n); break;
                    case "stock": Job(SimKind.Stock, "stock", n); break;
                    case "upkeep": Job(SimKind.Chore, "upkeep", n); break;
                    case "look": Job(SimKind.Look, "look", n); break;
                    case "asked": if (o.Players > 0) { Job(SimKind.Asked, "player", n); } break;
                    case "care": Wound(hands[(int)(dice.Next(SimStream.Pick, n) * hands.Count)], 0f); break;
                    case "wear": Wear(n); break;
                    case "fire": Ignite((int)(dice.Next(SimStream.Pick, n) * boat.Rooms.Length)); break;
                    case "fight": Attack(n, vessel: false); break;
                    case "vessel": Attack(n, vessel: true); break;
                }
            }
        }

        /// <summary>A job of a family somewhere aboard, as long and as worthwhile as the played ones.</summary>
        private void Job(SimKind kind, string family, int n)
        {
            var f = facts.Of(docked ? "dock" : "sea", family);
            int r = (int)(dice.Next(SimStream.Pick, n) * boat.Rooms.Length);
            float x = boat.Rooms[r].X + (dice.Next(SimStream.Pick, n, 1) - 0.5f) * boat.Rooms[r].W * 0.8f;
            // A family without a finished job in the log (what a player asked for): half a minute, a guess.
            var held = f.Held.High > 0f ? f.Held : new SimQuartiles(15f, 30f, 45f);
            Add(kind, r, x, boat.Rooms[r].Y, Math.Max(1f, dice.Quartiles(SimStream.Hold, n, held)), f.Points * (0.8f + 0.4f * dice.Next(SimStream.Points, n)));
        }

        /// <summary>A device has worn down to the share the crew reports.</summary>
        private void Wear(int n)
        {
            var d = Worn(dice.Next(SimStream.Pick, n));
            if (d == null || cond[d.Id] < 1f) { return; }
            cond[d.Id] = facts.WearShare;
            Broken(d);
        }

        /// <summary>One of the devices that can wear.</summary>
        private SimDevice Worn(float u)
        {
            var all = boat.Devices.Where(d => d.Kind is not ("store" or "gun")).ToArray();
            return all.Length == 0 ? null : all[(int)(u * all.Length)];
        }

        /// <summary>A fight begins (one at a time: more of the same make it longer, a vessel coming to a fight with monsters takes it over with what is left of them).</summary>
        private void Attack(int n, bool vessel)
        {
            float D(int i) => dice.Next(SimStream.Fight, n, i);
            // An enemy vessel: four to seven turrets of 60 gun-seconds (Gunnery.Balance's TurretWork). Monsters: GUESS, 12 to 57 of them.
            float work = vessel ? 240f + 180f * D(1) : 12f + 45f * D(1);
            if (fight != null && (fight.Vessel || !vessel))
            {
                fight.Work += work;
                fight.Whole += work;
                (fight.GiveUp, fight.SilentAt) = (Math.Max(fight.GiveUp, now) + 60.0, double.NaN);
                return;
            }
            work += fight?.Work ?? 0f;
            var guns = boat.Devices.Where(d => d.Kind == "gun").OrderBy(d => dice.Next(SimStream.Fight, n, 100 + d.Id)).ToList();
            reach.Clear();
            reach.AddRange(guns.Take(Math.Max(1, (int)Math.Ceiling(guns.Count * (0.3f + 0.4f * D(7))))));
            // What our rounds do is not logged, how long the fights took is: with a middling hand at every gun in reach the attacker lasts as long
            // as the played ones (the one vessel of 12-18: a third more or less, a guess), and it is gone after one and a half times that.
            float lasts = vessel ? facts.VesselSeconds * (0.67f + 0.67f * D(3)) : Math.Max(15f, dice.Quartiles(SimStream.Hold, n, facts.FightSeconds) - (float)Settles - 15f);
            fight = new SimFight
            {
                Vessel = vessel, Seen = now, Contact = now + 8.0 + 20.0 * D(2), Work = work, Whole = work, Effect = work / (lasts * 0.9f * Math.Max(1, reach.Count)),
                // As many breached rooms as the played vessel made (it shot at another room nearly every time; monsters stay where they gnaw).
                Pace = vessel ? 3 + (int)(4 * D(4)) : 6 + (int)(6 * D(4)), MoveChance = vessel ? 0.8f : 0.3f, HoleChance = vessel ? 1f : 0.3f, HitChance = vessel ? 0.4f : 0.02f,
                Room = (int)(D(6) * boat.Rooms.Length),
            };
            // Above the plain share (1.3, set by sim calibrate): some blows find the room open already, and fewer turrets shoot towards the end.
            if (vessel) { fight.HoleChance = 1.3f * fight.Pace * facts.VesselRooms / Math.Max(1f, facts.VesselSeconds); }
            Meter.Fights++;
            fight.GiveUp = fight.Contact + 1.5 * lasts;
            seats = default;
            (shown, spent) = (0f, 0f);
            Say($"{(vessel ? "enemy vessel" : "monsters")} seen, at the hull in {fight.Contact - now:0} s, {reach.Count} gun{(reach.Count == 1 ? "" : "s")} reach");
        }

        /// <summary>The fight's second: the guns' work, the enemy's blows, its end.</summary>
        private void Fight()
        {
            opened *= Fade;
            if (fight == null) { return; }
            if (fight.Silent)
            {
                // The ship's mode settles some seconds after the last shot (12-22: 43 s from engaged to calm, the shooting less).
                if (now - fight.SilentAt >= Settles) { if (!fight.Vessel) { Meter.FightLasted.Add(now - fight.Seen); } fight = null; reach.Clear(); }
                return;
            }
            foreach (var l in leases)
            {
                if (!l.Live || l.Task.Kind != SimKind.Gun || l.State != LeaseState.Working || Dark(l.Task.Device) || !reach.Contains(l.Task.Device)) { continue; }
                if (!Use(SimStore.Ammunition, 1f / GunSecondsPerBox)) { continue; }
                float did = Math.Min(fight.Work, fight.Effect * (0.6f + 0.8f * l.Hand.Weapons / 100f));
                fight.Work -= did;
                (shown, spent) = (shown + did, spent + 1f);
            }
            if (fight.Work <= 0f || now >= fight.GiveUp)
            {
                Say(fight.Work <= 0f ? $"the attacker is silent after {now - fight.Seen:0} s" : "the attacker leaves");
                fight.SilentAt = now;
                return;
            }
            if (now < fight.Contact || (long)now % fight.Pace != 0) { return; }
            float D(int i) => dice.Next(SimStream.Salvo, (long)now, i);
            lastBlow = now;
            if (D(0) < fight.MoveChance) { fight.Room = (int)(D(1) * boat.Rooms.Length); }
            var room = boat.Rooms[fight.Room];
            // Fewer turrets left, fewer blows that tell.
            float left = fight.Vessel ? 0.3f + 0.7f * fight.Work / fight.Whole : 1f;
            if (D(2) < fight.HoleChance * left)
            {
                if (breached[fight.Room] == null) { breached[fight.Room] = (now, false); Meter.Breached++; }
                // How many at once: of the 71 breaches of both evenings 43 were one hole, 21 two, 7 three to ten.
                int holes = D(10) < 0.6f ? 1 : D(10) < 0.9f ? 2 : 4;
                for (int i = 0; i < holes; i++)
                {
                    float E(int k) => D(20 + 10 * i + k);
                    var t = Add(SimKind.Seal, fight.Room, room.X + (E(3) - 0.5f) * room.W * 0.9f, room.Y, WeldSeconds);
                    t.Flow = HoleFlow(E(4));
                    // Most holes are small: on 12-22 a hand on the spot needed 2 to 4 s of the 8 a whole section takes.
                    t.Size = 0.2f + 0.8f * E(9) * E(9);
                    opened += t.Flow;
                    Say($"a hole in {room.Name}, {t.Flow:0}/s");
                }
            }
            if (D(5) < 0.25f * left)
            {
                var near = boat.Devices.Where(d => d.Room == fight.Room && d.Kind is not ("store" or "gun")).ToArray();
                if (near.Length > 0)
                {
                    var d = near[(int)(D(6) * near.Length)];
                    cond[d.Id] = Math.Max(0f, cond[d.Id] - 0.2f - 0.9f * D(7) * (fight.Vessel ? 1f : 0.5f));
                    Broken(d);
                    if (cond[d.Id] <= 0f && D(8) < 0.2f) { Ignite(d.Room); }
                }
            }
            foreach (var h in hands)
            {
                if (h.Dead || boat.Rooms[h.Room].Pool != room.Pool || dice.Next(SimStream.Hit, (long)now, h.Id) >= fight.HitChance) { continue; }
                Wound(h, dice.Next(SimStream.Wound, (long)now, h.Id) * (fight.Vessel ? 1f : 0.85f));
            }
        }

        /// <summary>What a new hole lets in: the played deciles, the last one up to six times its limit (16,000/s at the worst on 12-18).</summary>
        private float HoleFlow(float u)
        {
            float x = u * 10f, low = (int)x == 0 ? 0f : facts.Flow[(int)x - 1], high = (int)x > 8 ? facts.Flow[8] * 6f : facts.Flow[(int)x];
            return Math.Max(1f, low + (high - low) * (x - (int)x));
        }

        /// <summary>
        /// Somebody is hurt. GUESS: up to 0.7 a wound that can wait, up to 0.93 a bleeding one with a clock, beyond a torn vessel,
        /// down at once. How long there is comes from the mod's own run of Neurotrauma's numbers (Domain/Medical/LifeLine).
        /// </summary>
        private void Wound(SimHand h, float grave)
        {
            if (h.Dead || h.Wound != null) { return; }
            var signs = new LifeSigns { Oxygen = 100f, Pressure = 100f };
            bool clock = grave >= 0.7f, down = grave >= 0.93f;
            if (clock) { (signs.Bleeding, signs.Arteries) = (60f + 200f * (grave - 0.7f), 1); }
            if (down) { (signs.Loss, signs.Arteries) = (20f, 2); }
            double seconds = clock ? LifeLine.Seconds(signs) : double.PositiveInfinity;
            var t = Add(SimKind.Care, h.Room, h.X, h.Y, tune.W.WorkTreat, clock ? 400f : 40f, now + seconds, what: h.Id);
            t.Patient = h;
            h.Wound = t;
            Meter.Clocked += clock ? 1 : 0;
            if (down) { h.DownUntil = double.PositiveInfinity; dirty = true; }
            Say($"{h.Name} is {(down ? "down" : "hurt")}{(clock ? $", {seconds:0} s left" : "")}");
        }
    }
}
