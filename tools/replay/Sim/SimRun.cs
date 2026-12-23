// The crew simulator: one evening, second by second. What decides is the mod's own code from Domain (the cost model and its
// weights, the layered clearing, the lease rules, the stakes of patients and fires, how long a patient lasts, the split between
// guns and leaks); what the game or a layer above Domain would do is a stand-in, listed in Sim.StandIns and printed with every report.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One simulated evening: the crew, its tasks and the clock.</summary>
    internal sealed partial class SimRun
    {
        private readonly SimOptions o;
        private readonly SimBoat boat;
        private readonly SimTuning tune;
        private readonly SimDice dice;
        private readonly SimFacts facts;
        private readonly List<SimHand> hands = new List<SimHand>();
        private readonly List<SimTask> tasks = new List<SimTask>();
        private HullGraph chart;
        private int chartVersion, nextTask;
        private double now, end;
        private bool docked;

        /// <summary>What was counted.</summary>
        public readonly SimMeter Meter;
        /// <summary>The timeline (with SimOptions.Log).</summary>
        public readonly List<(double At, string Text)> Story = new List<(double, string)>();

        /// <summary>An evening with these options, parameters and seed.</summary>
        public SimRun(SimOptions options, SimTuning tuning, int seed)
        {
            (o, boat, tune, facts, dice) = (options, options.Boat, tuning, options.Facts, new SimDice(seed));
            Meter = new SimMeter();
            nextTask = tuning.FirstNumber;
            cond = Enumerable.Repeat(1f, boat.Devices.Length).ToArray();
            water = new float[boat.Pools];
            fire = new float[boat.Rooms.Length];
            inflow = new float[boat.Pools];
            boxes = boat.Devices.Where(d => d.Kind == "junction").Select(d => d.Id).ToArray();
            reactor = Array.FindIndex(boat.Devices, d => d.Kind == "reactor");
            reported = new double[boat.Devices.Length];
            breached = new (double, bool)?[boat.Rooms.Length];
            Muster();
            Redraw();
        }

        /// <summary>The crew: a medic, a mechanic, an engineer, a security officer, then assistants; the first player is the captain.</summary>
        private void Muster()
        {
            int stream = 0;
            float Skill(float around) => Math.Clamp(around + 30f * (dice.Next(SimStream.Crew, stream++) - 0.5f), 5f, 95f);
            var dry = Enumerable.Range(0, boat.Rooms.Length).Where(r => !boat.Rooms[r].Tank).ToArray();
            for (int i = 0; i < o.Crew + o.Players; i++)
            {
                bool player = i >= o.Crew;
                int job = player ? (i == o.Crew ? 4 : 5) : Math.Min(i, 5) is int j && j == 4 ? 5 : Math.Min(i, 5);
                var h = new SimHand
                {
                    Id = i + 1, Player = player, Name = player ? (o.Players > 1 ? $"player {i - o.Crew + 1}" : "player") : $"hand {i + 1}{(job switch { 0 => " (medic)", 1 => " (mechanic)", 2 => " (engineer)", 3 => " (security)", _ => "" })}",
                    Medical = Skill(job == 0 ? 65f : 25f), Mechanical = Skill(job == 1 ? 60f : job == 5 ? 35f : 25f), Electrical = Skill(job == 2 ? 60f : job == 5 ? 30f : 25f),
                    Weapons = Skill(job == 3 ? 65f : 30f), Helm = Skill(job == 4 ? 60f : 20f), Room = dry[(int)(dice.Next(SimStream.Crew, 1000 + i) * dry.Length)],
                };
                (h.X, h.Y) = (boat.Rooms[h.Room].X, boat.Rooms[h.Room].Y);
                hands.Add(h);
            }
        }

        /// <summary>Plays the evening to its end or until the boat is lost.</summary>
        public SimMeter Play()
        {
            end = o.Legs.Sum(l => l.Minutes) * 60.0;
            Schedule();
            for (now = 1.0; now <= end && !Meter.BoatLost; now++)
            {
                docked = DockedAt(now);
                Skills();
                Arrive();
                Fight();
                Harm();
                Sweep();
                Seats();
                Solve();
                Players();
                foreach (var h in hands) { Act(h); }
                Count();
            }
            Meter.Seconds = Math.Min(now, end);
            foreach (var t in tasks) { if (!t.Over && !t.Standing) { Meter.Left(t, now); } }
            foreach (var b in breached) { if (b is { } room) { Meter.RoomShut.Add(now - room.Since); } }
            return Meter;
        }

        /// <summary>The leg of this second.</summary>
        private bool DockedAt(double t)
        {
            double at = 0;
            foreach (var (dock, minutes) in o.Legs)
            {
                at += minutes * 60.0;
                if (t <= at) { return dock; }
            }
            return o.Legs[^1].Dock;
        }

        /// <summary>A line of the timeline.</summary>
        private void Say(string text)
        {
            if (o.Log) { Story.Add((now, text)); }
        }

        private static bool Able(SimHand h, double at) => !h.Dead && at >= h.DownUntil;
        private bool Able(SimHand h) => Able(h, now);
        private int Aboard => hands.Count(h => !h.Dead);

        /// <summary>
        /// A new task at a place, on the list and in the count. What its dice are drawn by is <paramref name="what"/> (the device, the patient; its
        /// place, when none is given) and <paramref name="when"/> (now; for what the crew itself begins, a longer spell, so a second more or less doesn't deal anew).
        /// </summary>
        private SimTask Add(SimKind kind, int room, float x, float y, float left, float points = 0f, double deadline = double.PositiveInfinity, int what = -1, double when = double.NaN)
        {
            var t = new SimTask
            {
                Id = nextTask, Kind = kind, Room = room, X = x, Y = y, Born = now, Left = left, Whole = left, Points = points, Deadline = deadline,
                Luck = (((long)(double.IsNaN(when) ? now : when) * 32L + (int)kind) * 1000L + (what >= 0 ? what : room)) * 10000L + (what >= 0 ? 0 : (int)x & 8191),
                Urgent = kind is SimKind.Seal or SimKind.Fire or SimKind.Device or SimKind.Rods || (kind == SimKind.Care && !double.IsInfinity(deadline)),
            };
            nextTask += tune.NumberStep;
            tasks.Add(t);
            dirty = true;
            if (!t.Standing) { Meter.Came(kind); }
            return t;
        }

        /// <summary>A task is over: done, or gone (then nobody did it).</summary>
        private void Finish(SimTask t, bool done, SimHand by = null)
        {
            if (t.Over) { return; }
            t.Over = true;
            dirty = true;
            if (done)
            {
                t.Done = now;
                if (!t.Standing) { Meter.Finished(t); }
            }
            if (t.Kind == SimKind.Seal && breached[t.Room] is { } room && !tasks.Any(x => !x.Over && x.Kind == SimKind.Seal && x.Room == t.Room))
            {
                Meter.RoomShut.Add(now - room.Since);
                breached[t.Room] = null;
            }
            foreach (var l in leases.Where(l => l.Live && l.Task == t).ToList()) { End(l, done && (by == null || l.Hand == by || t.Kind == SimKind.Fire)); }
            if (by is { Player: true }) { (by.Doing, by.IdleSince) = (null, now); }
        }

        /// <summary>The chart anew when a room began or stopped to be wet or to burn.</summary>
        private void Redraw() => chart = boat.Chart(r => water[boat.Rooms[r].Pool] / Math.Max(1f, boat.PoolVolume[boat.Rooms[r].Pool]), r => fire[r] > 0f, ++chartVersion);

        /// <summary>The chart's seconds from a hand to a place (what a bid is told).</summary>
        private float Way(SimHand h, int room, float x, float y)
        {
            // A burning room is closed to walkers, but who fights the fire or fetches someone goes in: the way to its nearest neighbour.
            if (fire[room] <= 0f) { return chart.Seconds(h.Room, h.X, h.Y, room, x, y, false); }
            float best = h.Room == room ? HullGraph.Inside(x - h.X, y - h.Y) / HullGraph.DefaultSpeed : float.PositiveInfinity;
            foreach (var w in boat.Ways)
            {
                if (w.A != room && w.B != room) { continue; }
                int beside = w.A == room ? w.B : w.A;
                if (fire[beside] > 0f && beside != h.Room) { continue; }
                best = Math.Min(best, chart.Seconds(h.Room, h.X, h.Y, beside, w.X, w.Y, false) + (HullGraph.DoorCost + HullGraph.Inside(x - w.X, y - w.Y)) / HullGraph.DefaultSpeed);
            }
            return best;
        }

        /// <summary>One hand's second: it walks to what it holds, works on it, or has nothing to do.</summary>
        private void Act(SimHand h)
        {
            if (h.Dead) { return; }
            if (!Able(h))
            {
                if (h.Player && h.Doing != null) { Leave(h.Doing); }
                h.Doing = null;
                Meter.Second(h, SimDoing.Down);
                return;
            }
            var l = h.Player ? h.Doing : Current(h);
            // Somebody else was faster than the player.
            if (h.Player && l != null && l.Task.Over) { (l, h.IdleSince) = (null, now); }
            h.Doing = l;
            if (l == null || l.Task.Over)
            {
                Meter.Second(h, SimDoing.Idle);
                Stroll(h);
                return;
            }
            // A reserve has no place and no objective: whoever holds it wanders like an idle bot (let him stand still, and every hole looked
            // farther away the more hands were kept back), and its lease never "arrives" (Leases.Sweep needs a room for that).
            if (l.Task.Kind == SimKind.Reserve) { Meter.Second(h, SimDoing.Standby); Stroll(h); return; }
            h.IdleSince = now;
            if (l.State == LeaseState.Travelling)
            {
                l.WayLeft -= 1f;
                l.Walked += 1f;
                Meter.Second(h, SimDoing.Walking);
                if (!h.Player && l.Task.Standing) { Meter.ToPost++; }
                if (l.WayLeft > 0f) { return; }
                (h.Room, h.X, h.Y) = (l.Task.Room, l.Task.X, l.Task.Y);
                l.State = LeaseState.Working;
                if (double.IsNaN(l.Task.First)) { l.Task.First = now; Meter.Hand(l.Task); }
                return;
            }
            l.Worked += 1f;
            Meter.Second(h, l.Task.Standing ? SimDoing.Post : SimDoing.Working);
            Work(h, l);
        }

        /// <summary>Somebody with nothing to do for a while is somewhere else (idle bots wander); where, depends on the half minute and not on the second.</summary>
        private void Stroll(SimHand h)
        {
            if (now - h.IdleSince < 30.0) { return; }
            h.IdleSince = now;
            int r = (int)(dice.Next(SimStream.Stroll, (long)(now / 30.0), h.Id) * boat.Rooms.Length);
            if (boat.Rooms[r].Tank || fire[r] > 0f || float.IsInfinity(chart.Seconds(h.Room, h.X, h.Y, r, boat.Rooms[r].X, boat.Rooms[r].Y, false))) { return; }
            (h.Room, h.X, h.Y) = (r, boat.Rooms[r].X, boat.Rooms[r].Y);
        }

        /// <summary>One second of work.</summary>
        private void Work(SimHand h, SimLease l)
        {
            var t = l.Task;
            if (t.Standing) { if (t.Kind == SimKind.Watch) { h.Stood += 1f; } return; }
            float skill = t.Kind switch
            {
                SimKind.Seal => h.Mechanical,
                SimKind.Device or SimKind.Repair or SimKind.Rods => h.Engineering,
                _ => 50f,
            };
            float pace = 0.5f + skill / 100f;
            switch (t.Kind)
            {
                case SimKind.Seal:
                    bool fuel = Use(SimStore.WeldFuel, 1f / WeldPerTank);
                    t.Open -= pace * (fuel ? 1f : 0.25f) / (WeldSeconds * t.Size);
                    if (t.Open > 0f) { return; }
                    break;
                case SimKind.Fire:
                    fire[t.Room] = Math.Max(0f, fire[t.Room] - Extinguisher);
                    if (fire[t.Room] > 0f) { return; }
                    Redraw();
                    break;
                case SimKind.Device or SimKind.Repair:
                    cond[t.Device.Id] = Math.Min(1f, cond[t.Device.Id] + pace * RepairPace);
                    if (cond[t.Device.Id] < 1f) { return; }
                    break;
                default:
                    t.Left -= pace;
                    // The bleeding is stopped first (GUESS: 8 s, a bandage or a tourniquet); what is left of the treatment has no clock.
                    if (t.Kind == SimKind.Care && !t.Missed && t.Left <= tune.W.WorkTreat - StopBleeding) { t.Deadline = double.PositiveInfinity; }
                    if (t.Left > 0f) { return; }
                    break;
            }
            Done(t, h);
            Finish(t, done: true, by: h);
        }

        /// <summary>What the end of a task changes: a patient whole again, a store filled, a fresh rod.</summary>
        private void Done(SimTask t, SimHand by)
        {
            if (t.Kind is not (SimKind.Chore or SimKind.Stock or SimKind.Look or SimKind.Asked or SimKind.Repair)) { Say($"{by.Name}: {Label(t)} done, {now - t.Born:0} s after it came up"); }
            if (t.Kind == SimKind.Care && t.Patient != null)
            {
                Use(SimStore.Medicine, 1f);
                t.Patient.Wound = null;
                if (double.IsPositiveInfinity(t.Patient.DownUntil)) { t.Patient.DownUntil = now + RecoverSeconds; }
            }
            if (t.Device != null && t.Kind is SimKind.Device or SimKind.Repair) { Meter.Whole.Add(now - reported[t.Device.Id]); }
            if (t.Store >= 0) { store[t.Store] += tune.W.LedgerUnitsPerJob; }
            if (t.Kind == SimKind.Rods) { rodsUntil = now + RodSeconds; Use(SimStore.Rods, 1f); }
        }

        /// <summary>A task in words.</summary>
        private string Label(SimTask t) => t.Kind switch
        {
            SimKind.Seal => $"hole in {boat.Rooms[t.Room].Name}",
            SimKind.Fire => $"fire in {boat.Rooms[t.Room].Name}",
            SimKind.Care => $"treating {t.Patient?.Name}",
            SimKind.Device => $"broken {t.Device?.Kind} in {boat.Rooms[t.Room].Name}",
            SimKind.Rods => "fresh fuel rod",
            SimKind.Gun => $"gun {t.Device?.Id}",
            SimKind.Repair => $"worn {t.Device?.Kind}",
            _ => t.Kind.ToString().ToLowerInvariant(),
        };

        /// <summary>Counts the second: holes nobody is on, guns nobody is at while something attacks.</summary>
        private void Count()
        {
            Meter.Alarmed += fight != null ? 1 : 0;
            if (fight != null && !fight.Silent)
            {
                Meter.FightSeconds++;
                Meter.GunsWanted += Math.Min(reach.Count, Math.Max(0, hands.Count(Able) - 1));
                Meter.GunsManned += leases.Count(l => l.Live && l.Task.Kind == SimKind.Gun && l.State == LeaseState.Working);
            }
        }
    }
}
