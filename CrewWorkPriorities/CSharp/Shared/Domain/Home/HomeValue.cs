// contract 2.22.1 (base commit). Owner after fan-out: P1 home loop (the weights are SPEC §3.2's; a package that needs another
// weight asks P1's owner at merge). Pure: BCL only.
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a home job is worth on the board (WorkOffer.Value, SPEC §3.2): its class's value (LeaseRules.ClassValue) times a
    /// weight. The weight ranks home work among itself: a life stock before a ship stock before a chore, a bigger gap before
    /// a smaller one, a player waiting at a fabricator before one who only asked. The clearing subtracts the walk
    /// (ClearingHouse.Kappa per second), so the value is also how far a bot will walk for it (30 points: 300 seconds).
    /// </summary>
    internal static class HomeValue
    {
        /// <summary>The weight of a stock kind: 3 for what keeps people alive, 2 for what keeps the sub going, 1 for the rest.</summary>
        public static float StockWeight(StockKind kind) => kind switch
        {
            StockKind.Suits or StockKind.O2Tanks or StockKind.Medicine or StockKind.Blood or StockKind.Extinguish or StockKind.Air => 3f,
            StockKind.ReactorFuel or StockKind.FuelRods or StockKind.Battery or StockKind.Cells or StockKind.WeldFuel or StockKind.TurretAmmo => 2f,
            _ => 1f,
        };

        /// <summary>
        /// A stock job's value: class value × kind weight × (0.5 + 0.5 × the share of the target missing). <paramref name="have"/>
        /// at or above <paramref name="target"/> is worth nothing (0: don't publish).
        /// </summary>
        public static float OfStock(HomeTask task, StockKind kind, int have, int target)
        {
            if (target <= 0 || have >= target) { return 0f; }
            float missing = Math.Min(1f, (target - Math.Max(0, have)) / (float)target);
            return LeaseRules.ClassValue(HomeTasks.ClassOf(task)) * StockWeight(kind) * (0.5f + 0.5f * missing);
        }

        /// <summary>A player's request: the Support class's value, half again while the player waits at a fabricator for it.</summary>
        public static float OfRequest(bool waitingAtFabricator) =>
            LeaseRules.ClassValue(WorkClass.Support) * (waitingAtFabricator ? 1.5f : 1f);

        /// <summary>A job with no stock behind it (surplus, return, decon, tidy): its class's value × <paramref name="weight"/> (1 to 3).</summary>
        public static float OfChore(HomeTask task, float weight) =>
            LeaseRules.ClassValue(HomeTasks.ClassOf(task)) * Math.Max(1f, Math.Min(3f, weight));
    }
}
