using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The threats damage control weighs, each with its clock: the breached pools, the sub's buoyancy, power, a
    /// meltdown, pumping out, air and the critical devices; and the order the breaches are sealed in.
    /// </summary>
    internal static partial class DamageControl
    {
        /// <summary>Breach weights by rank (first 1, then 0.15 less each, at least 0.15): a share of seconds gives no order when every clock is under 30 s.</summary>
        private static readonly Dictionary<Gap, float> leakWeights = new Dictionary<Gap, float>();
        /// <summary>Each known breach's clock: its pool filling or the hull's (ballast and airlock breaches: only the hull's).</summary>
        private static readonly Dictionary<Gap, float> breachClocks = new Dictionary<Gap, float>();

        /// <summary>Seconds until what this known breach costs is lost (infinite: nothing more, or not a known breach).</summary>
        internal static float BreachClock(Gap gap) => gap != null && breachClocks.TryGetValue(gap, out float clock) ? clock : float.PositiveInfinity;

        private static void BuildThreats()
        {
            Threats.Clear();
            leakWeights.Clear();
            breachClocks.Clear();
            float hull = HullClock;
            var ranked = new List<(Gap Gap, float Clock, float Inflow)>();
            foreach (var pool in pools)
            {
                if (pool.Breaches.Count == 0) { continue; }
                // A full pool loses nothing more of its own: only the sub's buoyancy and depth are left.
                float clock = Math.Min(pool.Full ? float.PositiveInfinity : pool.Seconds, hull);
                float gain = pool.Breaches.Max(Inflow);
                Threats.Add(new Threat
                {
                    Kind = ThreatKind.Pool,
                    Clock = clock,
                    Hands = pool.Breaches.Count,
                    Hull = pool.Breaches[0].linkedTo.OfType<Hull>().FirstOrDefault(),
                    Gain = gain,
                    Gaps = pool.Breaches.ToList(),
                    Text = $"{PoolName(pool)}{(pool.Full ? "已淹滿" : $" {Seconds(pool.Seconds)}淹滿")}（破洞 {pool.Breaches.Count}、進水 {pool.Inflow:0}/s、泵浦 {pool.Pumped:0}/s）"
                });
                foreach (var gap in pool.Breaches)
                {
                    ranked.Add((gap, clock, Inflow(gap)));
                    breachClocks[gap] = clock;
                }
            }
            if (WetBreaches > 0)
            {
                var tanks = KnownBreaches.Where(g => g.linkedTo.OfType<Hull>().FirstOrDefault() is Hull h && !MeantDry(h)).ToList();
                foreach (var gap in tanks) { breachClocks[gap] = hull; }
                Threats.Add(new Threat { Kind = ThreatKind.Buoyancy, Clock = hull, Hands = WetBreaches, Gaps = tanks, Text = $"壓載艙/氣閘破洞 {WetBreaches}（只影響浮力）" });
            }
            if (hasReactor && !ReactorOnline)
            {
                var item = ShipFacts.Reactors.Select(r => r.Item).FirstOrDefault(i => Need(i) == ReactorNeed.NoPower || (i.Condition <= 0f && Awareness.Known(Awareness.Kind.Device, i)));
                if (item != null)
                {
                    // Without battery reserve the batteries themselves are the clock; otherwise what power keeps going.
                    float clock = ReactorUrgent ? Math.Min(PowerClock, GuardedClock) : GuardedClock;
                    Threats.Add(new Threat { Kind = ThreatKind.Power, Item = item, Clock = clock, Text = $"電力 {Seconds(clock)}（電池 {Seconds(PowerClock)}，保住：{(Guarded.Length > 0 ? Guarded : "無")}）" });
                }
            }
            foreach (var reactor in ShipFacts.Reactors)
            {
                // One that can't be saved any more is nobody's job: the crew leaves its blast (Meltdown).
                if (Need(reactor.Item) != ReactorNeed.Overheat || Meltdown.Doomed(reactor.Item)) { continue; }
                float clock = MeltdownSeconds(reactor);
                Threats.Add(new Threat { Kind = ThreatKind.Meltdown, Item = reactor.Item, Clock = clock, Text = $"{reactor.Item.Name}過熱（{Seconds(clock)}熔毀）" });
            }
            // Only pumps someone still has to switch on: one already pumping out at full gives the hand nothing to do
            // (vanilla's pumping out ranks it 0) and would keep it from the next threat.
            var wet = pools.Where(p => p.IdlePump && p.Water > p.Volume * 0.05f).ToList();
            if (HasPower && wet.Count > 0)
            {
                float clock = wet.Min(p => p.Seconds);
                Threats.Add(new Threat { Kind = ThreatKind.Pumps, Clock = clock, Hull = wet[0].Hulls[0], Text = $"{PoolName(wet[0])}積水、泵浦沒在抽" });
            }
            if (Active) { DeviceThreats(); }
            RankLeaks(ranked);
        }

        /// <summary>Critical devices out: each costs the clock of what it keeps going.</summary>
        private static void DeviceThreats()
        {
            float dark = pools.Where(p => p.DarkPump).Select(p => p.Seconds).DefaultIfEmpty(float.PositiveInfinity).Min();
            foreach (var item in Item.RepairableItems)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || !IsCritical(item) || IsReactor(item)) { continue; }
                if (!item.Repairables.Any(r => r.IsBelowRepairThreshold) || !Awareness.Known(Awareness.Kind.Device, item) || WaitsForPumps(item)) { continue; }
                var part = Describe(item).Part;
                float clock = part switch
                {
                    Part.Pump => item.CurrentHull != null && poolOf.TryGetValue(item.CurrentHull, out var pool) ? pool.Seconds : float.PositiveInfinity,
                    Part.Link => OnSupplyPath(item) ? Math.Min(dark, AirClock) : float.PositiveInfinity,
                    Part.Oxygen => AirClock,
                    _ => float.PositiveInfinity
                };
                Threats.Add(new Threat
                {
                    Kind = part == Part.Oxygen ? ThreatKind.Air : ThreatKind.Device,
                    Item = item,
                    Clock = clock,
                    Gain = Loss(item),
                    Text = $"{item.Name} {item.ConditionPercentage:0}%（{Seconds(clock)}）"
                });
            }
        }

        private static void RankLeaks(List<(Gap Gap, float Clock, float Inflow)> ranked)
        {
            float horizon = Dispatch.Settings.Horizon;
            double Bucket(float clock) => clock < horizon ? Math.Floor(clock / 5f) : double.MaxValue;
            // Urgent clocks in 5-second steps, then the biggest holes; holes within 10 % share a weight (vanilla's distance decides).
            int rank = -1;
            double lastBucket = double.NaN;
            float lastInflow = float.NaN;
            foreach (var r in ranked.OrderBy(r => Bucket(r.Clock)).ThenByDescending(r => r.Inflow))
            {
                double bucket = Bucket(r.Clock);
                if (bucket != lastBucket || r.Inflow < lastInflow * 0.9f)
                {
                    rank++;
                    lastBucket = bucket;
                    lastInflow = r.Inflow;
                }
                leakWeights[r.Gap] = Math.Max(MinWeight, 1f - 0.15f * rank);
            }
        }

        /// <summary>The breach's weight in the leak order (Dispatch on): most urgent pool and biggest hole first.</summary>
        internal static float LeakWeight(Gap gap) => gap != null && leakWeights.TryGetValue(gap, out float w) ? w : MinWeight;

        /// <summary>The threat line for the console: the most urgent first.</summary>
        internal static string ThreatLine(IEnumerable<Threat> sorted)
        {
            var parts = sorted.Take(6).Select(t => t.Text).ToList();
            parts.Add($"全船 {(BuoyancyClock <= 0f ? $"已過重（{(float.IsInfinity(CrushClock) ? "沒在下沉" : "下沉中")}）" : Seconds(BuoyancyClock) + "後失去浮力")}{(float.IsInfinity(CrushClock) ? "" : $"、{Seconds(CrushClock)}後到壓壞深度")}");
            if (!float.IsInfinity(AirClock)) { parts.Add($"缺氧 {Seconds(AirClock)}"); }
            return string.Join("｜", parts);
        }
    }
}
