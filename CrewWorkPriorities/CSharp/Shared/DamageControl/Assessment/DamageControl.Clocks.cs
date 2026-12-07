using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// How long until what is lost (seconds), from the game's own rules: each pool of connected dry rooms fills up
    /// (Gap: 500 × size × open² per breach, whatever the depth, minus what its pumps take out), the sub stops holding
    /// its depth (SubmarineBody: water in the dry rooms above 7 % of the whole volume) and reaches its crush depth, the
    /// batteries run flat, a reactor melts down, a room runs out of air. Worked out every second, before damage control
    /// decides whether to start, from what the crew knows. <see cref="Dispatch"/> puts the crew on the shortest clocks.
    /// </summary>
    internal static partial class DamageControl
    {
        internal enum ThreatKind { Pool, Buoyancy, Crush, Power, Meltdown, Pumps, Air, Device }

        /// <summary>One thing that will be lost, how soon, and how many hands it takes.</summary>
        internal sealed class Threat
        {
            public ThreatKind Kind;
            public float Clock = float.PositiveInfinity;
            public int Hands = 1;
            public Item Item;
            public Hull Hull;
            /// <summary>Water per second the biggest breach lets in (sealing it gains the most).</summary>
            public float Gain;
            /// <summary>The breaches to seal for it (a pool's, or the ballast and airlock ones); null for the others.</summary>
            public List<Gap> Gaps;
            public string Text = "";
        }

        private sealed class Pool
        {
            public readonly List<Hull> Hulls = new List<Hull>();
            public readonly List<Gap> Breaches = new List<Gap>();
            public float Volume, Water, Inflow, Pumped, Measured, Seconds = float.PositiveInfinity, Unpowered = float.PositiveInfinity;
            /// <summary>A pump here (not run by signals) that vanilla's pumping out would still turn to full (AIObjectivePumpWater.IsReady).</summary>
            public bool HasPump, DarkPump, IdlePump;
            public bool Full => Water >= Volume * 0.98f;
            public float Net => Math.Max(Inflow - Pumped, Measured);
        }

        /// <summary>Pumps work 60 times their flow per second (Pump.Update).</summary>
        private const float PumpScale = 60f;
        /// <summary>Vanilla's breath: each person takes this much oxygen per second (Hull.OxygenConsumptionSpeed).</summary>
        private const float Breath = 700f;
        private const float AirLine = 30f;
        private static readonly FieldInfo OverlapField = AccessTools.Field(typeof(Gap), "overlappingGapFlowRateReduction");
        private static readonly Identifier BallastTag = "ballast".ToIdentifier();

        private static readonly List<Pool> pools = new List<Pool>();
        private static readonly Dictionary<Hull, Pool> poolOf = new Dictionary<Hull, Pool>();
        /// <summary>Rooms meant to hold water: a pump in them is wired to fill it (<see cref="FillsByWire"/>) or tagged ballast (kept for the round).</summary>
        private static readonly HashSet<Hull> ballast = new HashSet<Hull>();
        /// <summary>Why a room counts as ballast, for the self-test; and how often its pump was seen run by signals.</summary>
        private static readonly Dictionary<Hull, string> ballastWhy = new Dictionary<Hull, string>();
        private static readonly Dictionary<Hull, int> signalSeen = new Dictionary<Hull, int>();
        /// <summary>
        /// Pump.IsAutoControlled is only a 0.1 s lock after each signal: a pump wired to fill its room is seen doing so at
        /// every check, a pump behind a button almost never. This many sightings make it ballast.
        /// </summary>
        private const int SignalSightings = 3;
        private static readonly Dictionary<Hull, (float Oxygen, double At, float Rate)> air = new Dictionary<Hull, (float, double, float)>();
        internal static readonly List<Threat> Threats = new List<Threat>();
        private static float batteryCharge, chargeRate, lastCharge = float.NaN;
        private static double lastChargeAt;

        /// <summary>All dry rooms full at the known inflow (seconds).</summary>
        public static float FloodClock { get; private set; } = float.PositiveInfinity;
        /// <summary>F2: the sub can't hold its depth any more (0: already too heavy).</summary>
        public static float BuoyancyClock { get; private set; } = float.PositiveInfinity;
        /// <summary>
        /// What the hull itself is losing: F2, or once already too heavy F3 (infinite unless it is sinking, design §2.2:
        /// too heavy but resting, or in the editor without a level, loses nothing more by more water).
        /// </summary>
        public static float HullClock => BuoyancyClock > 0f ? Math.Min(BuoyancyClock, CrushClock) : CrushClock;
        /// <summary>F3: too heavy and sinking: at its crush depth.</summary>
        public static float CrushClock { get; private set; } = float.PositiveInfinity;
        /// <summary>B: the batteries run flat (infinite with reactor power).</summary>
        public static float PowerClock { get; private set; } = float.PositiveInfinity;
        /// <summary>P′: the first thing power keeps going is lost after the batteries (infinite: power keeps nothing going).</summary>
        public static float GuardedClock { get; private set; } = float.PositiveInfinity;
        /// <summary>A: an occupied room runs out of air.</summary>
        public static float AirClock { get; private set; } = float.PositiveInfinity;
        public static string Guarded { get; private set; } = "";
        /// <summary>Known breaches into dry rooms, and into ballast/airlocks.</summary>
        public static int DryBreaches { get; private set; }
        public static int WetBreaches { get; private set; }

        internal static float FillSeconds(float volume, float water, float netInflow) =>
            netInflow <= 0f ? float.PositiveInfinity : Math.Max(0f, volume - water) / netInflow;

        internal static float BreachInflow(float size, float open) => 500f * size * open * open;

        internal static float SinkBudget(float volumeAll, float waterDry) => 0.07f * volumeAll - waterDry;

        /// <summary>
        /// What breached ballast tanks and airlocks add to the sinking: their inflow, unless nothing comes into the dry rooms
        /// and the tanks have less room left than the budget (they are full before the sub is too heavy; 2.20.0: a tank
        /// filling up for a few seconds read "loses its buoyancy in 7 s"). Checked by cwp:selftest.
        /// </summary>
        internal static float TankSinkRate(float dryRate, float tankRate, float tankRoom, float budget) => dryRate <= 0f && tankRoom < budget ? 0f : tankRate;

        /// <summary>
        /// Water a pump takes out per second: 60 × its flow (Pump.Update) while it is on, powered, working and set to
        /// pump out. Pump.CurrFlow is the absolute flow (0 when off), so the direction comes from FlowPercentage.
        /// </summary>
        internal static float PumpRate(bool active, bool disabled, bool powered, float condition, float flowPercentage, float currFlow) =>
            active && !disabled && powered && condition > 0f && flowPercentage < 0f && currFlow > 0f ? currFlow * PumpScale : 0f;

        internal static float PumpRate(Pump pump) =>
            PumpRate(pump.IsActive, pump.Disabled, pump.HasPower, pump.Item.Condition, pump.FlowPercentage, pump.CurrFlow);

        /// <summary>Seconds until the air above the low line runs out for this many people breathing it (infinite: nobody breathes it).</summary>
        internal static float AirSeconds(float oxygenAboveLine, int breathers) =>
            breathers <= 0 ? float.PositiveInfinity : Math.Max(0f, oxygenAboveLine) / (breathers * Breath);

        /// <summary>For the self-test: why a room isn't counted as dry ("" when it is).</summary>
        internal static string WetReason(Hull hull) =>
            hull == null ? "" : hull.IsWetRoom ? "濕艙" : ballastWhy.TryGetValue(hull, out string why) ? why : "";

        /// <summary>For the self-test: what the pumps take out of this room's pool per second.</summary>
        internal static float PoolPumped(Hull hull) => hull != null && poolOf.TryGetValue(hull, out var pool) ? pool.Pumped : 0f;

        /// <summary>A room meant to stay dry: not a wet room, no pump wired to fill it or tagged ballast in it.</summary>
        internal static bool MeantDry(Hull hull) => hull != null && !hull.IsWetRoom && !ballast.Contains(hull);

        /// <summary>Seconds until this room's pool of dry rooms is full at the known inflow (infinite: not filling, full, or not a dry room).</summary>
        internal static float PoolSeconds(Hull hull) => hull != null && poolOf.TryGetValue(hull, out var pool) && !pool.Full ? pool.Seconds : float.PositiveInfinity;

        /// <summary>No known breach lets water into this room's pool.</summary>
        internal static bool PoolSealed(Hull hull) => hull == null || !poolOf.TryGetValue(hull, out var pool) || pool.Breaches.Count == 0;

        /// <summary>
        /// Seconds until this room (with the dry rooms linked to it in the editor) is full from its own known breaches, as if
        /// none of the water ran on, minus what its pumps take out (infinite: no known breach, or not a dry room). Live run
        /// 128: two holes in 槍炮庫 drained through the hatch into 醫療艙 below, the room itself never reached 5 % and the
        /// crew-wide alarm never came, so the bot in it treated its cuts before getting a suit.
        /// </summary>
        internal static float OwnBreachSeconds(Hull hull)
        {
            if (!MeantDry(hull)) { return float.PositiveInfinity; }
            float volume = 0f, water = 0f, net = 0f;
            foreach (var room in hull.linkedTo.OfType<Hull>().Where(MeantDry).Prepend(hull))
            {
                volume += room.Volume;
                water += Awareness.WaterVolume(room);
                foreach (var gap in room.ConnectedGaps)
                {
                    if (gap != null && ShipFacts.IsBreach(gap) && Awareness.Known(Awareness.Kind.Breach, gap)) { net += Inflow(gap); }
                }
                foreach (var item in loads)
                {
                    if (item.CurrentHull == room && item.GetComponent<Pump>() is Pump pump) { net -= PumpRate(pump); }
                }
            }
            return FillSeconds(volume, water, net);
        }

        /// <summary>The bot's room fills from its own breaches, or its pool of dry rooms fills, within <paramref name="soon"/> seconds. Checked by cwp:selftest.</summary>
        internal static bool FloodsSoon(float ownSeconds, float poolSeconds, float soon) => ownSeconds < soon || poolSeconds < soon;

        /// <summary>This room (<see cref="OwnBreachSeconds"/>) or its pool (<see cref="PoolSeconds"/>) is full within <paramref name="soon"/> seconds.</summary>
        internal static bool FloodsSoon(Hull hull, float soon) => hull != null && FloodsSoon(OwnBreachSeconds(hull), PoolSeconds(hull), soon);

        private static float Inflow(Gap gap)
        {
            float overlap = OverlapField?.GetValue(gap) is float o ? o : 0f;
            return BreachInflow(gap.Size, gap.Open) * (1f - overlap);
        }

        private static void ResetClocks()
        {
            pools.Clear();
            poolOf.Clear();
            ballast.Clear();
            ballastWhy.Clear();
            signalSeen.Clear();
            air.Clear();
            Threats.Clear();
            leakWeights.Clear();
            breachClocks.Clear();
            lastCharge = float.NaN;
            chargeRate = 0f;
            FloodClock = BuoyancyClock = CrushClock = PowerClock = GuardedClock = AirClock = float.PositiveInfinity;
            Guarded = "";
            DryBreaches = WetBreaches = 0;
        }

        private static void UpdateClocks(List<Gap> breaches, double now)
        {
            var all = Hull.HullList.Where(h => WorldState.IsCrewSub(h.Submarine)).ToList();
            var pumps = loads.Select(i => i.GetComponent<Pump>()).Where(p => p != null && p.Item.CurrentHull != null).ToList();
            foreach (var pump in pumps)
            {
                var room = pump.Item.CurrentHull;
                if (ballast.Contains(room)) { continue; }
                if (pump.Item.HasTag(BallastTag)) { MarkBallast(room, "壓載標籤的泵"); }
                else if (FillsByWire(pump.TargetLevel.HasValue, pump.IsAutoControlled, pump.IsActive, pump.FlowPercentage))
                {
                    signalSeen[room] = signalSeen.TryGetValue(room, out int seen) ? seen + 1 : 1;
                    if (signalSeen[room] >= SignalSightings) { MarkBallast(room, $"接線灌水的泵（{SignalSightings} 次）"); }
                }
            }
            MapPools(all, breaches, pumps);
            float volumeAll = all.Sum(h => h.Volume), waterDry = pools.Sum(p => p.Water);
            float space = 0f, rate = 0f, dryRate = 0f;
            foreach (var pool in pools)
            {
                pool.Seconds = FillSeconds(pool.Volume, pool.Water, pool.Net);
                pool.Unpowered = FillSeconds(pool.Volume, pool.Water, pool.Inflow);
                dryRate += Math.Max(0f, pool.Net);
                if (pool.Full) { continue; }
                space += pool.Volume - pool.Water;
                rate += Math.Max(0f, pool.Net);
            }
            // A breached ballast tank its pumps can't keep up with weighs the sub down too, by as much as it still has room for.
            WetBreaches = 0;
            float tankRate = 0f, tankRoom = 0f;
            var tanks = new HashSet<Hull>();
            foreach (var gap in breaches)
            {
                var hull = gap.linkedTo.OfType<Hull>().FirstOrDefault();
                if (hull == null || MeantDry(hull)) { continue; }
                WetBreaches++;
                if (hull.WaterVolume >= hull.Volume * 0.98f) { continue; }
                float drained = pumps.Where(p => p.Item.CurrentHull == hull).Sum(PumpRate);
                tankRate += Math.Max(0f, Inflow(gap) - drained);
                if (tanks.Add(hull)) { tankRoom += hull.Volume - hull.WaterVolume; }
            }
            DryBreaches = pools.Sum(p => p.Breaches.Count);
            FloodClock = FillSeconds(space, 0f, rate);
            float budget = SinkBudget(volumeAll, waterDry);
            BuoyancyClock = budget <= 0f ? 0f : FillSeconds(budget, 0f, dryRate + TankSinkRate(dryRate, tankRate, tankRoom, budget));
            var sub = Submarine.MainSub;
            CrushClock = float.PositiveInfinity;
            if (budget <= 0f && sub != null && Barotrauma.Level.Loaded != null && sub.Velocity.Y < -0.05f)
            {
                // Sim units are meters (Physics.DisplayToRealWorldRatio = 0.01 per display unit, 100 display units each).
                CrushClock = Math.Max(0f, sub.RealWorldCrushDepth - sub.RealWorldDepth) / -sub.Velocity.Y;
            }
            UpdatePower(now, pumps);
            UpdateAir(all, now);
        }

        /// <summary>
        /// A pump's wiring makes its room a tank: a target level (the navigation terminal's set_targetlevel; set_speed
        /// clears it), or signals switching it on to pump in. A water detector's bilge pump in a dry room (set_active or
        /// set_speed, pumping out: Dugong's engine and reactor rooms, R-29's medbay) is run by signals every frame too,
        /// and is no ballast (2.18.0 review). Checked by cwp:selftest.
        /// </summary>
        internal static bool FillsByWire(bool targetLevel, bool autoControlled, bool active, float flowPercentage) =>
            targetLevel || (autoControlled && active && flowPercentage > 0f);

        private static void MarkBallast(Hull room, string why)
        {
            ballast.Add(room);
            ballastWhy[room] = why;
        }

        /// <summary>
        /// Vanilla's pumping out would still work on this pump: it may (not run by signals, not ballast, working, no fire
        /// in its room, AIObjectivePumpWater.IsValidTarget) and it isn't done (in water and not on, or not at full).
        /// </summary>
        private static bool Idle(Pump pump) =>
            !pump.IsAutoControlled && !pump.Item.HasTag(BallastTag) && pump.Item.Condition > 0f && pump.Item.CurrentHull?.FireSources.Count == 0 &&
            pump.Item.InWater && !(pump.IsActive && pump.FlowPercentage <= -99.9f);

        private static void MapPools(List<Hull> all, List<Gap> breaches, List<Pump> pumps)
        {
            pools.Clear();
            poolOf.Clear();
            foreach (var start in all)
            {
                if (!MeantDry(start) || poolOf.ContainsKey(start)) { continue; }
                var pool = new Pool();
                var queue = new Queue<Hull>();
                queue.Enqueue(start);
                poolOf[start] = pool;
                while (queue.Count > 0)
                {
                    var hull = queue.Dequeue();
                    pool.Hulls.Add(hull);
                    foreach (var gap in hull.ConnectedGaps)
                    {
                        if (gap == null || !gap.IsRoomToRoom || gap.Open <= 0f) { continue; }
                        foreach (var entity in gap.linkedTo)
                        {
                            if (entity is Hull other && other != hull && MeantDry(other) && WorldState.IsCrewSub(other.Submarine) && !poolOf.ContainsKey(other))
                            {
                                poolOf[other] = pool;
                                queue.Enqueue(other);
                            }
                        }
                    }
                }
                pools.Add(pool);
            }
            foreach (var pool in pools)
            {
                pool.Volume = pool.Hulls.Sum(h => h.Volume);
                pool.Water = pool.Hulls.Sum(h => Awareness.WaterVolume(h));
                pool.Measured = Active ? pool.Hulls.Sum(h => inflow.TryGetValue(h, out var state) ? state.Rate : 0f) : 0f;
            }
            foreach (var gap in breaches)
            {
                var hull = gap.linkedTo.OfType<Hull>().FirstOrDefault();
                if (hull == null || !poolOf.TryGetValue(hull, out var pool)) { continue; }
                pool.Breaches.Add(gap);
                // A full room takes no more (Gap.GetWaterFlowFromOutside).
                if (Awareness.Water(hull) < 99f) { pool.Inflow += Inflow(gap); }
            }
            foreach (var pump in pumps)
            {
                if (!poolOf.TryGetValue(pump.Item.CurrentHull, out var pool)) { continue; }
                pool.HasPump = true;
                float rate = PumpRate(pump);
                pool.Pumped += rate;
                if (rate <= 0f && pump.Item.Condition > 0f && !pump.HasPower) { pool.DarkPump = true; }
                if (Idle(pump)) { pool.IdlePump = true; }
            }
        }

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
            }
        }

        private static string PoolName(Pool pool)
        {
            var main = pool.Breaches.Select(g => g.linkedTo.OfType<Hull>().FirstOrDefault()).FirstOrDefault(h => h != null) ?? pool.Hulls.OrderByDescending(h => h.Volume).First();
            return Storage.HullName(main) + (pool.Hulls.Count > 1 ? "一帶" : "");
        }

        internal static string Seconds(float seconds) => float.IsInfinity(seconds) ? "∞" : seconds > 3600f ? ">1 小時" : $"{seconds:0} 秒";
    }
}
