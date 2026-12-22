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

        /// <summary>Each known breach's inflow at the last look.</summary>
        private static readonly Dictionary<Gap, float> holeFlow = new Dictionary<Gap, float>();
        /// <summary>Scratch: breaches no longer known.</summary>
        private static readonly List<Gap> holeGone = new List<Gap>();
        /// <summary>When a breach of each room last opened further.</summary>
        private static readonly Dictionary<Hull, double> openedIn = new Dictionary<Hull, double>();
        private static float openedSum, mendedSum;
        private static double attackAt = double.NaN;
        /// <summary>Water per second the ballast breaches add, and what the sub still takes before it is too heavy (UpdateClocks).</summary>
        private static float tankInflow, heavyBudget = float.PositiveInfinity;

        /// <summary>Inflow broken into the hull per second, and mended per second (averages over <see cref="RateSeconds"/>).</summary>
        internal static float BrokenRate => openedSum / RateSeconds;
        /// <summary>See <see cref="BrokenRate"/>.</summary>
        internal static float MendedRate => mendedSum / RateSeconds;
        /// <summary>When a known breach last opened further (−∞: not this round).</summary>
        internal static double LastBroken { get; private set; } = double.NegativeInfinity;
        /// <summary>Breaches sealed this round (known ones that closed).</summary>
        internal static int HolesMended { get; private set; }

        /// <summary>A breach of this room opened further within <paramref name="seconds"/>: it is being shot at.</summary>
        internal static bool BrokenLately(Hull hull, double seconds) => hull != null && openedIn.TryGetValue(hull, out double at) && Timing.TotalTime - at < seconds;

        /// <summary>Once a second after the clocks: what opened further and what closed since the last look.</summary>
        private static void TrackAttack(List<Gap> breaches, double now)
        {
            float dt = double.IsNaN(attackAt) || now < attackAt ? 0f : (float)(now - attackAt);
            attackAt = now;
            float keep = dt <= 0f ? 1f : (float)Math.Exp(-dt / RateSeconds), opened = 0f, mended = 0f;
            foreach (var gap in breaches)
            {
                float flow = Inflow(gap), was = holeFlow.TryGetValue(gap, out float w) ? w : 0f;
                holeFlow[gap] = flow;
                if (flow > was)
                {
                    opened += flow - was;
                    LastBroken = now;
                    if (gap.linkedTo.OfType<Hull>().FirstOrDefault() is Hull hull) { openedIn[hull] = now; }
                }
                else { mended += was - flow; }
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
            openedSum = openedSum * keep + opened;
            mendedSum = mendedSum * keep + mended;
        }

        /// <summary>The ship's side of the balance: inflow, pumps, holes, how much water it still takes and how long it has once too heavy.</summary>
        internal static void FightFacts(ref FightRepairFacts f)
        {
            float inflow = tankInflow, pumped = 0f, water = 0f;
            foreach (var pool in pools)
            {
                water += pool.Water;
                if (pool.Full) { continue; }
                inflow += pool.Inflow;
            }
            // What the dry rooms' pumps can take out, not what they do this second: one without water stands still, and starts with it.
            foreach (var item in loads)
            {
                if (item.Removed || item.Condition <= 0f || item.GetComponent<Pump>() is not Pump pump || pump.Disabled || !pump.HasPower || !MeantDry(item.CurrentHull)) { continue; }
                pumped += Math.Max(PumpRate(pump), pump.MaxFlow * PumpScale * MathHelper.Lerp(0.5f, 1f, item.Condition / Math.Max(1f, item.MaxCondition)));
            }
            int holes = DryBreaches + WetBreaches;
            f.Inflow = inflow;
            f.Pumped = pumped;
            f.Water = water;
            f.HoleFlow = holes > 0 && inflow > 0f ? inflow / holes : UsualHole;
            f.DamageRate = BrokenRate;
            f.ToHeavy = Math.Max(0f, heavyBudget);
            f.ToFull = floodSpace > 0f ? floodSpace : float.PositiveInfinity;
            f.SinkSeconds = SinkSeconds();
        }

        /// <summary>Seconds from "too heavy" to the crush depth: measured while it sinks, else at <see cref="SinkSpeed"/>; no level: it rests.</summary>
        private static float SinkSeconds()
        {
            if (!float.IsInfinity(CrushClock)) { return CrushClock; }
            var sub = Submarine.MainSub;
            if (sub == null || Barotrauma.Level.Loaded == null) { return float.PositiveInfinity; }
            return Math.Max(0f, sub.RealWorldCrushDepth - sub.RealWorldDepth) / SinkSpeed;
        }

        /// <summary>Round start: the rates and counts start over.</summary>
        private static void ResetAttack()
        {
            holeFlow.Clear();
            holeGone.Clear();
            openedIn.Clear();
            openedSum = mendedSum = tankInflow = 0f;
            heavyBudget = float.PositiveInfinity;
            attackAt = double.NaN;
            LastBroken = double.NegativeInfinity;
            HolesMended = 0;
        }
    }
}
