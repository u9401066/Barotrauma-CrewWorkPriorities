// 2.22.0 P4 (A1, <ShipFixes ballastsinking>): the two places that decide whether the buoyancy is at risk (damage control's
// start, DamageControl.Refresh; the rooms' verdicts, SealGuard.Refresh) ask here, so both read the same rule in the same second.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 已過重下沉時壓載照補 (2.22.0 A1): a sub already too heavy and sinking loses depth by every breach into its ballast
    /// tanks, so those breaches count as a buoyancy risk (they start damage control and are sealed after the shorter dry-room
    /// clocks) instead of waiting. 12-10, 20:15:01: "全船 已過重（下沉中）、1712 秒後到壓壞深度", and three seconds later 8
    /// breaches into ballast tank B "先不派人補": the old rule read the crush clock against the 300-second buoyancy line.
    /// Off (&lt;ShipFixes ballastsinking="false"&gt;): the 2.21.3 rule.
    /// </summary>
    internal static partial class SealGuard
    {
        /// <summary>One decision's reading: when, whether the sub was sinking too heavy, and the verdict.</summary>
        internal readonly struct RiskRead
        {
            /// <summary>Game seconds of the decision (−infinity: none this round).</summary>
            public readonly double At;
            /// <summary>The sub was too heavy and sinking then.</summary>
            public readonly bool Sinking;
            /// <summary>The buoyancy counted as at risk.</summary>
            public readonly bool AtRisk;

            /// <summary>Builds a reading.</summary>
            public RiskRead(double at, bool sinking, bool atRisk)
            {
                At = at;
                Sinking = sinking;
                AtRisk = atRisk;
            }
        }

        /// <summary>Damage control's start's last reading, and the rooms' (for the self check: two decisions, one second).</summary>
        internal static RiskRead StartRead { get; private set; } = new RiskRead(double.NegativeInfinity, false, false);

        /// <summary>The rooms' last reading.</summary>
        internal static RiskRead RoomsRead { get; private set; } = new RiskRead(double.NegativeInfinity, false, false);

        /// <summary>The "照補" line was printed this sinking episode.</summary>
        private static bool sinkingSaid;
        /// <summary>A sinking episode ends after the sub hasn't sunk too heavy for this long (seconds; the ascend's episode gap).</summary>
        private const double SinkingEpisodeGap = 60.0;
        /// <summary>Since when the sub hasn't been sinking too heavy (NaN: it is).</summary>
        private static double sinkingQuietSince = double.NaN;

        /// <summary>The rooms with known breaches as of the last refresh (for the self check).</summary>
        internal static IEnumerable<Room> Rooms => rooms.Values;

        /// <summary>The sub is too heavy and sinking right now (DamageControl's clocks of this second).</summary>
        internal static bool SinkingNow => SinkingHeavy(DamageControl.BuoyancyClock, DamageControl.CrushClock);

        /// <summary>The buoyancy is at risk by the rule in force: with the fix, sinking too heavy counts too.</summary>
        private static bool AtRisk(bool sinking) => Fixes.BallastSinking.On
            ? BuoyancyAtRisk(DamageControl.HullClock, Settings.Buoyancy, sinking)
            : BuoyancyAtRisk(DamageControl.HullClock, Settings.Buoyancy);

        /// <summary>Damage control's start (DamageControl.Refresh): whether ballast breaches count; recorded.</summary>
        internal static bool AtRiskForStart(double now)
        {
            bool sinking = SinkingNow, risk = AtRisk(sinking);
            StartRead = new RiskRead(now, sinking, risk);
            // A heavy sub bobbing around zero vertical speed isn't a new episode each time it dips: the line comes again only
            // after a minute without sinking.
            if (sinking) { sinkingQuietSince = double.NaN; }
            else if (double.IsNaN(sinkingQuietSince)) { sinkingQuietSince = now; }
            if (!sinking && now - sinkingQuietSince >= SinkingEpisodeGap) { sinkingSaid = false; }
            return risk;
        }

        /// <summary>The rooms' verdicts (Refresh): whether ballast rooms wait and take one more welder; recorded.</summary>
        private static bool AtRiskForRooms(double now)
        {
            bool sinking = SinkingNow, risk = AtRisk(sinking);
            RoomsRead = new RiskRead(now, sinking, risk);
            return risk;
        }

        /// <summary>The clock a deferral used, named ("全船 N 秒後才失去浮力（浮力時鐘）" / "全船已過重、N 秒後到壓壞深度（壓壞時鐘）" / "全船已過重但沒在下沉").</summary>
        private static string RiskWords()
        {
            float buoyancy = DamageControl.BuoyancyClock, crush = DamageControl.CrushClock;
            if (buoyancy > 0f) { return $"全船 {DamageControl.Seconds(buoyancy)}後才失去浮力（浮力時鐘）{(float.IsInfinity(crush) ? "" : $"、{DamageControl.Seconds(crush)}後到壓壞深度")}"; }
            return float.IsInfinity(crush) ? "全船已過重但沒在下沉（沒有時鐘在跑）" : $"全船已過重、{DamageControl.Seconds(crush)}後到壓壞深度（壓壞時鐘）";
        }

        /// <summary>
        /// Once per sinking episode, when the fix makes a difference (a ballast room with known breaches, and the old rule would
        /// have said "no risk"): "[CWP 損管] 船已過重下沉：壓載艙破洞照補（壓壞時鐘 N 秒）".
        /// </summary>
        private static void SinkingLine(double now)
        {
            if (!RoomsRead.Sinking || sinkingSaid || !Fixes.BallastSinking.On || !rooms.Values.Any(r => r.Ballast)) { return; }
            sinkingSaid = true;
            bool oldRule = BuoyancyAtRisk(DamageControl.HullClock, Settings.Buoyancy);
            var ballast = rooms.Values.Where(r => r.Ballast).ToList();
            Journal.Note("損管", $"船已過重下沉：壓載艙破洞照補（壓壞時鐘 {DamageControl.Seconds(DamageControl.CrushClock)}；" +
                $"{string.Join("、", ballast.Take(3).Select(r => $"{Storage.HullName(r.Hull)} 破洞 {r.Gaps.Count}"))}" +
                $"{(oldRule ? "" : $"；舊規則看 {Settings.Buoyancy:0} 秒線會延後")}）（機制：補洞安全）", always: true);
        }

        /// <summary>Round start: no readings, no line said.</summary>
        private static void ResetSinking()
        {
            StartRead = RoomsRead = new RiskRead(double.NegativeInfinity, false, false);
            sinkingSaid = false;
            sinkingQuietSince = double.NaN;
        }
    }
}
