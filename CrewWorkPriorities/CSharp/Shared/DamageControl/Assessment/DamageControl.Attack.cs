// 2.25.2 (package F, <CombatFixes fightback>): what the attacker breaks per second against what the crew mends, measured on the
// known breaches (the same inflow the clocks use), and the water stocks of the clocks, for Gunnery.Balance's forecast
// (Domain/Ship/FightRepair). Read only: nothing here changes a clock or a threat.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Damage and repair rates, and the ship's water stocks for the balance under fire.</summary>
    internal static partial class DamageControl
    {
        /// <summary>The rates are averages over about this many seconds (APPROX A-25.21: a salvo opens holes in bursts, a longer look evens them out).</summary>
        private const float RateSeconds = 30f;
        /// <summary>A sub too heavy sinks about this fast before it is measured (m/s, APPROX A-25.21).</summary>
        private const float SinkSpeed = 3f;
        /// <summary>An average hole's inflow while none is known (APPROX A-25.21: the 12-18 fight's ran from 36 to 15,800 per hole).</summary>
        private const float UsualHole = 4000f;

        /// <summary>A hole that opened longer ago than this was only found now: it leaks, but nobody is hitting its room (s).</summary>
        private const double JustBroken = 5.0;
        /// <summary>The same for a hole the crew finds for the first time: on 12-18 one in nine was found later than 5 s after the hit (s).</summary>
        private const double FoundLate = 20.0;
        /// <summary>A hole that lets in less than this part of its compartment's biggest isn't counted as one (it closes nothing to weld it first).</summary>
        private const float CountedHole = 0.05f;
        /// <summary>Water rising beyond what the known holes explain by less than this per second is the measurement's noise (APPROX A-25.21).</summary>
        private const float SeepNoise = 1000f;

        /// <summary>Each known breach's inflow at the last look.</summary>
        private static Dictionary<Gap, float> holeFlow => Mine.holeFlow;
        /// <summary>Every breach of the sub, known or not: how far it is open and when it last opened further. Only its age is read, never told to anyone.</summary>
        private static Dictionary<Gap, (float Open, double At)> wallOpen => Mine.wallOpen;
        /// <summary>Scratch: breaches no longer known.</summary>
        private static readonly List<Gap> holeGone = new List<Gap>();
        /// <summary>Scratch: the breaches of the tanks that aren't full.</summary>
        private static List<Gap> tankGaps => Mine.tankGaps;
        /// <summary>When a breach of each room last opened further, and how much inflow was broken into it lately (fading as the rates).</summary>
        private static Dictionary<Hull, double> openedIn => Mine.openedIn;
        private static Dictionary<Hull, float> hitIn => Mine.hitIn;
        private static ref float openedSum => ref Mine.openedSum;
        private static ref float mendedSum => ref Mine.mendedSum;
        private static ref double attackAt => ref Mine.attackAt;
        /// <summary>What the sub still takes before it is too heavy, negative once it is (UpdateClocks; infinite: not read yet).</summary>
        private static ref float heavyBudget => ref Mine.heavyBudget;
        /// <summary>The breached tanks that aren't full, as one compartment that weighs but isn't a dry room lost (UpdateClocks).</summary>
        private static ref FightRoom fightTanks => ref Mine.fightTanks;

        /// <summary>Inflow broken into the hull per second, and mended per second (averages over <see cref="RateSeconds"/>).</summary>
        internal static float BrokenRate => openedSum / RateSeconds;
        /// <summary>See <see cref="BrokenRate"/>.</summary>
        internal static float MendedRate => mendedSum / RateSeconds;
        /// <summary>When a known breach last opened further (−∞: not this round).</summary>
        internal static double LastBroken { get => Mine.LastBroken; private set => Mine.LastBroken = value; }
        /// <summary>Breaches sealed this round (known ones that closed).</summary>
        internal static int HolesMended { get => Mine.HolesMended; private set => Mine.HolesMended = value; }

        /// <summary>A breach of this room opened further within <paramref name="seconds"/>: it is being shot at.</summary>
        internal static bool BrokenLately(Hull hull, double seconds) => hull != null && openedIn.TryGetValue(hull, out double at) && GameClock.Now - at < seconds;

        /// <summary>What a working, powered pump could take out per second: a dry one stands still, and starts with the water (0: broken, off its power, disabled).</summary>
        private static float PumpCapacity(Pump pump) => pump.Item.Condition <= 0f || pump.Disabled || !pump.HasPower ? 0f
            : Math.Max(PumpRate(pump), pump.MaxFlow * PumpScale * MathHelper.Lerp(0.5f, 1f, pump.Item.Condition / Math.Max(1f, pump.Item.MaxCondition)));

        /// <summary>Once a second after the clocks: what opened further and what closed since the last look.</summary>
        private static void TrackAttack(List<Gap> breaches, double now)
        {
            float dt = double.IsNaN(attackAt) || now < attackAt ? 0f : (float)(now - attackAt);
            attackAt = now;
            float keep = dt <= 0f ? 1f : (float)Math.Exp(-dt / RateSeconds), opened = 0f, mended = 0f;
            foreach (var room in hitIn.Keys.ToList()) { hitIn[room] *= keep; }
            foreach (var gap in Gap.GapList)
            {
                if (!ShipFacts.IsBreach(gap)) { continue; }
                bool seen = wallOpen.TryGetValue(gap, out var was);
                wallOpen[gap] = !seen || gap.Open > was.Open + 0.02f ? (gap.Open, now) : (gap.Open, was.At);
            }
            foreach (var gap in breaches)
            {
                bool known = holeFlow.TryGetValue(gap, out float w);
                float flow = Inflow(gap), was = known ? w : 0f;
                holeFlow[gap] = flow;
                if (flow <= was) { mended += was - flow; continue; }
                // Found only now: it leaks (the compartments count it), but it is no damage of this moment.
                if (!wallOpen.TryGetValue(gap, out var wall) || now - wall.At > (known ? JustBroken : FoundLate)) { continue; }
                opened += flow - was;
                LastBroken = Math.Max(LastBroken, wall.At);
                if (gap.linkedTo.OfType<Hull>().FirstOrDefault() is Hull hull)
                {
                    openedIn[hull] = openedIn.TryGetValue(hull, out double hitAt) ? Math.Max(hitAt, wall.At) : wall.At;
                    hitIn[hull] = (hitIn.TryGetValue(hull, out float hit) ? hit : 0f) + flow - was;
                }
            }
            holeGone.Clear();
            foreach (var gap in holeFlow.Keys) { if (!breaches.Contains(gap)) { holeGone.Add(gap); } }
            foreach (var gap in holeGone)
            {
                if (!gap.Removed && gap.Open <= 0f)
                {
                    mended += holeFlow[gap];
                    HolesMended++;
                }
                holeFlow.Remove(gap);
            }
            holeGone.Clear();
            foreach (var gap in wallOpen.Keys) { if (gap.Removed || gap.Open <= 0f) { holeGone.Add(gap); } }
            foreach (var gap in holeGone) { wallOpen.Remove(gap); }
            openedSum = openedSum * keep + opened;
            mendedSum = mendedSum * keep + mended;
        }

        /// <summary>
        /// The ship's side of the balance, compartment by compartment as the clocks see them (Pool, Pool.Net): water, room, holes and what
        /// they would let in, its own pumps. A full compartment keeps its holes' flow; the weight margin keeps its sign. False: the
        /// clocks haven't run yet this round, nothing is known.
        /// </summary>
        internal static bool FightFacts(ref FightRepairFacts f)
        {
            if (double.IsNaN(ClocksAt)) { return false; }
            var rooms = new List<FightRoom>(pools.Count + 1);
            float flows = 0f, holes = 0f;
            foreach (var pool in pools)
            {
                var room = new FightRoom
                {
                    Water = Math.Max(0f, pool.Water), Space = Math.Max(0f, pool.Volume - pool.Water), Pump = pool.Capacity,
                    Hit = pool.Hulls.Sum(h => hitIn.TryGetValue(h, out float hit) ? hit : 0f),
                };
                Count(pool.Breaches, ref room);
                float seen = pool.Full ? 0f : pool.Measured - Math.Max(0f, pool.Inflow - pool.Pumped);
                room.Seep = seen > SeepNoise ? seen : 0f;
                (flows, holes) = (flows + room.Flow, holes + room.Holes);
                rooms.Add(room);
            }
            if (tankGaps.Count > 0)
            {
                Count(tankGaps, ref fightTanks);
                (flows, holes) = (flows + fightTanks.Flow, holes + fightTanks.Holes);
                rooms.Add(fightTanks);
            }
            f.Rooms = rooms.ToArray();
            f.NewHole = holes > 0f && flows > 0f ? flows / holes : UsualHole;
            f.DamageRate = BrokenRate;
            f.ToHeavy = heavyBudget;
            f.SinkSeconds = SinkSeconds();
            return true;
        }

        /// <summary>The holes of one compartment that count (<see cref="CountedHole"/>), and what all of them would let in.</summary>
        private static void Count(List<Gap> gaps, ref FightRoom room)
        {
            float most = 0f;
            foreach (var gap in gaps) { most = Math.Max(most, Inflow(gap)); }
            (room.Holes, room.Flow) = (0f, 0f);
            foreach (var gap in gaps)
            {
                float flow = Inflow(gap);
                room.Flow += flow;
                if (flow > 0f && flow >= most * CountedHole) { room.Holes++; }
            }
        }

        /// <summary>
        /// Seconds from "too heavy" to the crush depth: measured while it sinks, else at <see cref="SinkSpeed"/>; infinite: docked, no level,
        /// or too heavy already and not going down (it rests on something). 0: at or below it.
        /// </summary>
        private static float SinkSeconds()
        {
            if (!float.IsInfinity(CrushClock)) { return CrushClock; }
            var sub = Submarine.MainSub;
            if (sub == null || Barotrauma.Level.Loaded == null || WorldState.Docked || heavyBudget <= 0f) { return float.PositiveInfinity; }
            return Math.Max(0f, sub.RealWorldCrushDepth - sub.RealWorldDepth) / SinkSpeed;
        }

        /// <summary>
        /// Hands something other than a hole needs within <paramref name="soon"/> seconds: a reactor about to melt, power running out, pumps
        /// nobody switched on, air, a device their loss hangs on; one each, at most <paramref name="most"/>. A player at it counts as there.
        /// </summary>
        internal static int UrgentElsewhere(float soon, int most)
        {
            int n = 0;
            foreach (var t in Threats)
            {
                if (t.Kind is ThreatKind.Pool or ThreatKind.Buoyancy or ThreatKind.Crush || !(t.Clock < soon)) { continue; }
                if (t.Item != null && (PlayerWatch.AtItem(t.Item) != null || PlayerWatch.Repairing(t.Item) != null)) { continue; }
                n++;
            }
            return Math.Min(n, most);
        }

        /// <summary>Round start: the rates and counts start over.</summary>
        private static void ResetAttack()
        {
            holeFlow.Clear();
            holeGone.Clear();
            openedIn.Clear();
            wallOpen.Clear();
            tankGaps.Clear();
            hitIn.Clear();
            fightTanks = default;
            openedSum = mendedSum = 0f;
            heavyBudget = float.PositiveInfinity;
            attackAt = double.NaN;
            LastBroken = double.NegativeInfinity;
            HolesMended = 0;
        }
    }
}
