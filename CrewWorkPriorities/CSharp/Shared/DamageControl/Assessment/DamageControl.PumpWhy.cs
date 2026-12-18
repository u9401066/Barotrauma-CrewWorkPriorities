// contract 2.22.8 C0 (SPEC-2.22.8 §3.8 P3, §4.3); body K3. Why a flooding pool's pumps move no water: the first reason found
// (no pump, off, set to pump in, no power with the starved cause, broken, disabled), a Detail line ([CWP 破洞]), report only.
// Ref R115: Pump.cs @ v1.15.40.0 (FlowPercentage :47, -100 out / 100 in; Disabled :67; HasPower :97 = IsActive and voltage;
// Update :154 returns while inactive or disabled).
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): the pumps' reason.</summary>
    internal static partial class DamageControl
    {
        /// <summary>A pool's line is said again only after its reason changed, or after this long (s).</summary>
        private const double PumpSayEvery = 120.0;
        /// <summary>Per pool's main room: the reason last said and when.</summary>
        private static readonly Dictionary<Hull, (string Why, double At)> pumpSaid = new Dictionary<Hull, (string, double)>();
        /// <summary>The round the pump lines belong to.</summary>
        private static double pumpRoundOf = double.NaN;

        /// <summary>
        /// Why the pumps of <paramref name="hull"/>'s pool move no water, in a few Traditional Chinese words ("": none known, or
        /// a pump moves water out): the first pump's first reason, in the order no pump · off · set to pump in · no power (with
        /// the starved cause) · broken · disabled.
        /// </summary>
        internal static string PumpWhy(Hull hull)
        {
            if (hull == null || !poolOf.TryGetValue(hull, out var pool)) { return ""; }
            string first = null;
            foreach (var item in ItemScan.Of(ScanBucket.Pump))
            {
                if (item == null || item.Removed || item.CurrentHull == null || !pool.Hulls.Contains(item.CurrentHull) || item.GetComponent<Pump>() is not Pump pump) { continue; }
                string why = OnePumpWhy(pump);
                if (why == null) { return ""; }
                first ??= why;
            }
            return first ?? "沒有抽水機";
        }

        /// <summary>One pump's reason (null: it pumps out now).</summary>
        private static string OnePumpWhy(Pump pump)
        {
            var item = pump.Item;
            if (!pump.IsActive) { return $"{item.Name} 關著"; }
            if (pump.FlowPercentage >= 0f) { return pump.FlowPercentage > 0f ? $"{item.Name} 設成抽進來" : $"{item.Name} 速度 0"; }
            if (!pump.HasPower)
            {
                var cause = CauseOf(item);
                return cause == StarvedCause.None ? $"{item.Name} 沒電" : $"{item.Name} 沒電（{Words(cause)}）";
            }
            if (item.Condition <= 0f) { return $"{item.Name} 壞了"; }
            if (pump.Disabled) { return $"{item.Name} 停用"; }
            return null;
        }

        /// <summary>
        /// Once a second (PowerFeed's step): "[CWP 破洞] 貨艙 淹水，抽水 0/秒：抽水機 P1 沒電（斷線）" for each pool taking water in
        /// with nothing pumped out, said when the reason changes (or every two minutes), counted for the round line.
        /// </summary>
        internal static void PumpLines(double now)
        {
            if (pumpRoundOf != WorldState.RoundStart)
            {
                pumpRoundOf = WorldState.RoundStart;
                pumpSaid.Clear();
            }
            for (int i = 0; i < pools.Count; i++)
            {
                var pool = pools[i];
                if (pool.Inflow <= 0f || pool.Pumped > 0f || pool.Hulls.Count == 0) { continue; }
                var main = pool.Hulls[0];
                string why = PumpWhy(main);
                if (why.Length == 0) { continue; }
                if (pumpSaid.TryGetValue(main, out var said) && said.Why == why && now - said.At < PumpSayEvery) { continue; }
                pumpSaid[main] = (why, now);
                PowerFeed.CountPumpLine();
                Log.Detail(LogArea.Damage, $"[CWP 破洞] {PoolName(pool)} 淹水，抽水 0/秒：{why}");
            }
        }
    }
}
