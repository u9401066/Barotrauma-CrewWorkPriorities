// 2.22.8 (K3, SPEC-2.22.8 §3.8, ROADMAP §2.22.8 power-2 / G16; <ShipFixes powerfeed>): a fuel generator whose stop starves an
// important load (PowerFeed's SourceDown answer names it) may draw its fuel the way the station's empty fuel machines do
// (<HomeFixes stationfuel>, FuelDrawDue): from the other place's spares above its keep (DrawNeed.Restock). The mark is fresh
// for a few seconds (the dispatch renews it once a second while the load starves).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): fuel generators marked by PowerFeed.</summary>
    internal static partial class Refuel
    {
        /// <summary>A mark counts this long after the dispatch's last renewal (s).</summary>
        private const double PowerMarkFresh = 3.0;
        /// <summary>When each fuel generator was last marked as the stopped source of a starved load.</summary>
        private static readonly Dictionary<Item, double> powerMarks = new Dictionary<Item, double>();

        /// <summary>PowerFeed (Dispatch.PublishPowerFeed): <paramref name="generator"/> stopped and an important load starves for it.</summary>
        internal static void PowerStarved(Item generator, double now)
        {
            if (generator == null || generator.Removed) { return; }
            powerMarks[generator] = now;
        }

        /// <summary>The machine is a marked fuel generator (not oxygen, not a top-up): it may draw from the other place (DrawNeed.Restock).</summary>
        private static bool PowerDrawDue(Machine machine, bool topUp, double now) =>
            Fixes.ShipPowerFeed.On && !topUp && !machine.Oxygen && powerMarks.TryGetValue(machine.Item, out double at) && now - at <= PowerMarkFresh;

        /// <summary>
        /// 2.23.0 (K1): an ordinary swap of a generator whose stop starves important loads ranks above every chore (the
        /// profile's tidying is about 41), below care, damage control and orders.
        /// </summary>
        private const float PowerPriority = 45f;

        /// <summary>An ordinary swap's priority: &lt;Refuel priority&gt;, at least <see cref="PowerPriority"/> while its stop starves important loads.</summary>
        private static float OrdinaryPriority(Machine machine, double now) =>
            PowerDrawDue(machine, false, now) ? System.Math.Max(Settings.Priority, PowerPriority) : Settings.Priority;

        /// <summary>
        /// 2.23.0: this machine's swap keeps important loads alive, so neither the station's alarm nor the station gate for
        /// ordinary work stops it (StationDefence.Suspends, HomeScope.WhyNotAt as life-critical).
        /// </summary>
        internal static bool KeepsPowerOn(int machineId)
        {
            double now = Timing.TotalTime;
            foreach (var machine in machines) { if (machine.Item.ID == machineId) { return PowerDrawDue(machine, false, now); } }
            return false;
        }

        /// <summary>Round start: no marks.</summary>
        private static void ResetPower() => powerMarks.Clear();
    }
}
