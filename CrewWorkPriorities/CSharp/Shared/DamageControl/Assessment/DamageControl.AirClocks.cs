using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The power and air clocks (split from DamageControl.Clocks.cs, 2.20.6: it was at the length limit): how long the batteries last, what power
    /// keeps going after them, and how long until an occupied room of the sub runs out of air. Sub rooms only, as before:
    /// our station's air belongs to <see cref="Awareness"/>'s air data and its machine upkeep.
    /// </summary>
    internal static partial class DamageControl
    {
        /// <summary>Seconds until the air above the low line runs out for this many people breathing it (infinite: nobody breathes it).</summary>
        internal static float AirSeconds(float oxygenAboveLine, int breathers) =>
            breathers <= 0 ? float.PositiveInfinity : Math.Max(0f, oxygenAboveLine) / (breathers * Breath);

        private static void UpdatePower(double now, List<Pump> pumps)
        {
            if (!float.IsNaN(lastCharge) && now > lastChargeAt)
            {
                chargeRate = 0.7f * chargeRate + 0.3f * (float)((batteryCharge - lastCharge) / (now - lastChargeAt));
            }
            lastCharge = batteryCharge;
            lastChargeAt = now;
            PowerClock = ReactorOnline ? float.PositiveInfinity
                : Battery <= MinPowerCharge ? 0f
                : chargeRate < -0.001f ? batteryCharge / -chargeRate
                : float.PositiveInfinity;
            GuardedClock = float.PositiveInfinity;
            Guarded = "";
            if (ReactorOnline) { return; }
            void Guard(float seconds, string what)
            {
                if (seconds >= GuardedClock) { return; }
                GuardedClock = seconds;
                Guarded = what;
            }
            // Pools the pumps keep from filling up: once power is gone they fill at the full inflow.
            foreach (var pool in pools)
            {
                if (pool.Pumped > 0f && pool.Inflow > 0f) { Guard(PowerClock + pool.Unpowered, $"{PoolName(pool)}的泵浦"); }
            }
            // Too heavy and sinking: only the pumps (ballast too) get the water out.
            if (!float.IsInfinity(CrushClock) && pumps.Count > 0) { Guard(PowerClock + CrushClock, "排水（下沉中）"); }
            // Occupied rooms the oxygen generators keep breathable: the air of all rooms joined by open gaps (it flows
            // between them, Gap), for those who breathe it. A diving suit or mask with a tank doesn't use the room's air
            // (Character.UpdateOxygen: UseHullOxygen), and damage control puts everyone in one.
            foreach (var pool in pools)
            {
                int people = Character.CharacterList.Count(c => c.CurrentHull != null && pool.Hulls.Contains(c.CurrentHull) && !c.IsDead && c.IsHuman && c.NeedsOxygen &&
                    !HumanAIController.HasDivingGear(c));
                if (people == 0) { continue; }
                float left = pool.Hulls.Sum(h => Math.Max(0f, h.OxygenPercentage - AirLine) / 100f * h.Volume);
                Guard(PowerClock + AirSeconds(left, people), $"{PoolName(pool)}的空氣（{people} 人沒有潛水裝備）");
            }
        }

        private static void UpdateAir(List<Hull> all, double now)
        {
            AirClock = float.PositiveInfinity;
            airSeconds.Clear();
            foreach (var hull in all)
            {
                if (hull.IsWetRoom) { continue; }
                float oxygen = hull.OxygenPercentage;
                float rate = 0f;
                if (air.TryGetValue(hull, out var state) && now > state.At)
                {
                    rate = 0.5f * state.Rate + 0.5f * (float)((oxygen - state.Oxygen) / (now - state.At));
                }
                air[hull] = (oxygen, now, rate);
                if (!Character.CharacterList.Any(c => c.CurrentHull == hull && !c.IsDead && c.IsHuman)) { continue; }
                float seconds = oxygen <= AirLine ? 0f : rate < -0.05f ? (oxygen - AirLine) / -rate : float.PositiveInfinity;
                AirClock = Math.Min(AirClock, seconds);
                // 2.22.0 (M1): kept per room for the ship's ledger (DamageControl.Ledger.cs); nothing new is worked out.
                airSeconds.Add((hull, seconds));
            }
        }
    }
}
