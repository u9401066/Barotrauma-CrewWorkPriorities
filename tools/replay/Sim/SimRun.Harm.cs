// The crew simulator: water, fire, devices, stores and the wounded, a second at a time. Stand-ins for the game's physics, with
// their numbers' source beside each; a patient's time comes from Domain (LifeLine), a fire's from Domain (FireClock, FireStake).
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What the crew can run out of.</summary>
    internal enum SimStore { WeldFuel, Medicine, Ammunition, Rods }

    /// <summary>What goes wrong by itself.</summary>
    internal sealed partial class SimRun
    {
        /// <summary>Seconds to weld a hole (Dispatch.WeldSeconds); welding seconds a tank of fuel lasts (GUESS).</summary>
        private const float WeldSeconds = 8f, WeldPerTank = 60f;
        /// <summary>A flame grows this many pixels a second, an extinguisher takes this many (vanilla's 20 and 60, FireSafety.Model).</summary>
        private const float Growth = 20f, Extinguisher = 60f;
        /// <summary>Condition mended a second by a middling hand (a device at 80 % is whole about 9 s after the report, 12-22).</summary>
        private const float RepairPace = 0.04f;
        /// <summary>A pump's flow (samples/fight.tsv: 8,800 to 14,000 for a compartment's pumps).</summary>
        private const float PumpFlow = 4000f;
        /// <summary>What runs off to the pumps elsewhere from a compartment that has none, through hatches and grates (GUESS; without it small floods stayed for good).</summary>
        private const float RunsOff = 2000f;
        /// <summary>Too heavy from this share of the dry volume on, lost after this long (samples/fight.tsv: 150,000 and 300 to 400 s).</summary>
        private const float HeavyShare = 0.1f, SinkSeconds = 300f;
        /// <summary>Seconds a rod lasts (two swaps in 27 minutes, 12-22) and the notice the crew gets (75 s).</summary>
        private const double RodSeconds = 780.0, RodNotice = 75.0;
        /// <summary>Seconds from treated to at work again; gun-seconds from a box of ammunition (both GUESS); the 30 s average's fade.</summary>
        private const double RecoverSeconds = 45.0;
        private const float StopBleeding = 8f;
        private const float GunSecondsPerBox = 60f;
        private static readonly float Fade = MathF.Exp(-1f / 30f);
        /// <summary>What is aboard at the start, and when to make more (GUESS; welding fuel's is Weights.ReserveWeldFuelTanks).</summary>
        private static readonly float[] StoreStart = { 5f, 10f, 20f, 4f }, StoreLow = { 2f, 4f, 8f, 2f };

        private readonly int[] boxes;
        private readonly int reactor;
        private readonly float[] cond, water, fire, inflow, store = (float[])StoreStart.Clone();
        private double rodsUntil = RodSeconds;
        private int heavy, swaps;
        /// <summary>How often each store ran low; when each device was reported; each room's breach: since when, and whether somebody was sent (null: tight).</summary>
        private readonly int[] lows = new int[StoreStart.Length];
        private readonly double[] reported;
        private readonly (double Since, bool Sent)?[] breached;

        /// <summary>Takes from a store; false: not enough (then the work goes slowly or not at all).</summary>
        private bool Use(SimStore s, float amount)
        {
            if (store[(int)s] < amount) { Meter.WentWithout++; return false; }
            store[(int)s] -= amount;
            return true;
        }

        /// <summary>A gun without power: its junction box is broken, or the boat has none left.</summary>
        private bool Dark(SimDevice gun) => !Powered || (boxes.Length > 0 && cond[boxes[gun.Id % boxes.Length]] <= 0f);
        private bool Powered => now < rodsUntil + 120.0 && (reactor < 0 || cond[reactor] > 0f);

        /// <summary>A device is worn (a repair in passing) or broken (the board's work, some with a clock).</summary>
        private void Broken(SimDevice d)
        {
            bool dead = cond[d.Id] <= 0f;
            var open = tasks.FirstOrDefault(t => !t.Over && t.Device == d && t.Kind is SimKind.Repair or SimKind.Device && t.Device == d);
            if (open != null)
            {
                if (!dead || open.Kind == SimKind.Device) { return; }
                Finish(open, done: false);
            }
            else { reported[d.Id] = now; }
            // The clocks of a dead device: the air of the boat (about 1,000 s on 12-22), the batteries (GUESS: 300 s).
            double clock = !dead ? double.PositiveInfinity : d.Kind == "oxygen" ? 1000.0 : d.Kind is "reactor" or "junction" ? 300.0 : double.PositiveInfinity;
            var t = Add(dead ? SimKind.Device : SimKind.Repair, d.Room, d.X, d.Y, 0f, dead ? 300f : 53f, now + clock, what: d.Id);
            t.Device = d;
            if (dead) { Say($"the {d.Kind} in {boat.Rooms[d.Room].Name} is broken"); }
        }

        /// <summary>A fire starts in a room.</summary>
        private void Ignite(int r)
        {
            if (fire[r] > 0f || boat.Rooms[r].Tank) { return; }
            fire[r] = 60f;
            Redraw();
            var t = Add(SimKind.Fire, r, boat.Rooms[r].X, boat.Rooms[r].Y, 0f, 300f);
            t.Deadline = now + FireSecondsLeft(r);
            Say($"fire in {boat.Rooms[r].Name}");
        }

        /// <summary>Seconds until a fire reaches a device or a way without a door (Domain/Fire/FireClock, at full oxygen).</summary>
        private float FireSecondsLeft(int r)
        {
            float half = fire[r] / 2f, x = boat.Rooms[r].X, best = float.PositiveInfinity;
            foreach (var d in boat.Devices) { if (d.Room == r && d.Kind != "store") { best = Math.Min(best, FireClock.Seconds(FireClock.Apart(x - half, x + half, d.X, d.X), 1f)); } }
            foreach (var w in boat.Ways) { if (!w.Door && (w.A == r || w.B == r)) { best = Math.Min(best, FireClock.Seconds(FireClock.Apart(x - half, x + half, w.X, w.X), 1f)); } }
            return FireClock.Clamp(best, 60f);
        }

        /// <summary>One second of everything that runs out.</summary>
        private void Harm()
        {
            Flood();
            Burn();
            if (rodsUntil - now <= RodNotice && !tasks.Any(t => !t.Over && t.Kind == SimKind.Rods) && reactor >= 0 && store[(int)SimStore.Rods] >= 1f && !docked)
            {
                var d = boat.Devices[reactor];
                Add(SimKind.Rods, d.Room, d.X, d.Y, 8f, 300f, Math.Max(now + 1.0, rodsUntil), when: swaps++);
            }
            if (docked) { rodsUntil = Math.Max(rodsUntil, now + RodSeconds / 2); }
            foreach (var t in tasks)
            {
                if (t.Over || t.Missed || now < t.Deadline) { continue; }
                t.Missed = true;
                Meter.Miss(t.Kind);
                if (t.Kind == SimKind.Care) { Die(t); }
                else { Say($"too late: {Label(t)}"); }
            }
            tasks.RemoveAll(t => t.Over && now - t.Born > 5.0);
            for (int s = 0; s < store.Length; s++)
            {
                if (store[s] >= StoreLow[s] || tasks.Any(t => !t.Over && t.Store == s)) { continue; }
                int at = Array.FindIndex(boat.Devices, d => d.Kind == "fabricator") is int f && f >= 0 ? f : 0;
                var t2 = Add(SimKind.Stock, boat.Devices[at].Room, boat.Devices[at].X, boat.Devices[at].Y, 40f, 30f, what: s, when: lows[s]++);
                t2.Store = s;
                Say($"low on {((SimStore)s).ToString().ToLowerInvariant()}");
            }
        }

        /// <summary>A patient nobody reached.</summary>
        private void Die(SimTask t)
        {
            var h = t.Patient;
            (h.Dead, h.Wound) = (true, null);
            Meter.CrewLost++;
            Say($"{h.Name} dies");
            foreach (var l in leases.Where(l => l.Live && l.Hand == h).ToList()) { End(l, false); }
            Meter.Left(t, now);
            Finish(t, done: false);
        }

        /// <summary>The compartments: what comes in through the holes, what the pumps take out; too heavy too long, or full: lost.</summary>
        private void Flood()
        {
            float weight = 0f, left = 0f;
            bool redraw = false, full = false;
            Array.Clear(inflow, 0, inflow.Length);
            foreach (var t in tasks) { if (!t.Over && t.Kind == SimKind.Seal) { inflow[boat.Rooms[t.Room].Pool] += t.Flow * Math.Max(0f, t.Open); } }
            for (int p = 0; p < boat.Pools; p++)
            {
                float was = water[p] / boat.PoolVolume[p];
                if (was > 0f || inflow[p] > 0f)
                {
                    water[p] = Math.Clamp(water[p] + Inflow(p) - Pumps(p), 0f, boat.PoolVolume[p]);
                    float share = water[p] / boat.PoolVolume[p];
                    redraw |= share > HullGraph.Wet != was > HullGraph.Wet;
                    if (share >= 0.98f && was < 0.98f)
                    {
                        foreach (var t in tasks.Where(t => !t.Over && !t.Missed && t.Kind == SimKind.Seal && boat.Rooms[t.Room].Pool == p)) { t.Missed = true; Meter.Miss(SimKind.Seal); }
                        Say($"{boat.Rooms[boat.PoolRooms[p][0]].Name} is full");
                    }
                }
                weight += water[p];
                if (!boat.PoolTank[p])
                {
                    left += boat.PoolVolume[p] - water[p];
                    // A small compartment may be full without a crisis (FightRepair: under a twentieth of the dry volume).
                    full |= water[p] >= 0.98f * boat.PoolVolume[p] && boat.PoolVolume[p] >= 0.05f * boat.DryVolume;
                }
            }
            if (redraw) { Redraw(); }
            heavy = weight >= boat.DryVolume * HeavyShare ? heavy + 1 : Math.Max(0, heavy - 1);
            if (full || weight >= boat.DryVolume * HeavyShare) { Meter.Crisis++; }
            if (heavy < SinkSeconds && left > boat.DryVolume * 0.02f) { return; }
            Meter.BoatLost = true;
            Say(left <= boat.DryVolume * 0.02f ? "the boat is full of water: lost" : $"too heavy for {SinkSeconds:0} s: lost");
        }

        /// <summary>What a compartment's holes let in (as of this second), and what its pumps can take out.</summary>
        private float Inflow(int p) => inflow[p];
        private float Pumps(int p)
        {
            int own = 0, all = 0;
            foreach (var d in boat.Devices)
            {
                if (d.Kind != "pump" || cond[d.Id] <= 0f) { continue; }
                all++;
                if (boat.Rooms[d.Room].Pool == p) { own++; }
            }
            return (own > 0 ? own * PumpFlow : all > 0 ? RunsOff : 0f) * (Powered ? 1f : 0.3f);
        }

        /// <summary>The fires: they grow, spread through ways without a door as vanilla's do, eat at the devices, burn who stays, and burn out.</summary>
        private void Burn()
        {
            foreach (var t in tasks.Where(t => !t.Over && t.Kind == SimKind.Fire).ToList())
            {
                int r = t.Room;
                fire[r] = Math.Min(boat.Rooms[r].W, fire[r] + Growth);
                foreach (var d in boat.Devices.Where(d => d.Room == r && d.Kind is not ("store" or "gun") && cond[d.Id] > 0f && Math.Abs(d.X - boat.Rooms[r].X) < fire[r] / 2f))
                {
                    cond[d.Id] = Math.Max(0f, cond[d.Id] - 0.02f);
                    if (cond[d.Id] <= 0f) { Broken(d); }
                }
                if ((long)now % (long)FireStake.SpreadInterval == 0)
                {
                    foreach (var w in boat.Ways)
                    {
                        if (w.Door || (w.A != r && w.B != r) || Math.Abs(w.X - boat.Rooms[r].X) > fire[r] / 2f) { continue; }
                        if (dice.Next(SimStream.Fire, (long)now, r) < FireStake.SpreadTry) { Ignite(w.A == r ? w.B : w.A); }
                    }
                }
                foreach (var h in hands.Where(h => h.Room == r && !h.Dead))
                {
                    if (h.Doing?.Task != t && Able(h) && boat.Ways.FirstOrDefault(w => w.A == r || w.B == r) is { } way && way.A != way.B) { (h.Room, h.X, h.Y) = (way.A == r ? way.B : way.A, way.X, way.Y); }
                    if (dice.Next(SimStream.Hit, (long)now, 500 + h.Id) < 0.01f) { Wound(h, 0.5f + 0.4f * dice.Next(SimStream.Wound, (long)now, 500 + h.Id)); }
                }
                // Out of oxygen (GUESS: three minutes in a shut room).
                if (now - t.Born > 180.0) { fire[r] = 0f; Redraw(); Meter.Left(t, now); Finish(t, done: false); }
            }
        }
    }
}
