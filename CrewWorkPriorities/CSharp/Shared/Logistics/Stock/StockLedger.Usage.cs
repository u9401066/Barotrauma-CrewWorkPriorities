// 2.22.7 K1 (SPEC-2.22.7 §3.5, APPROX A-7.1): what this round used at sea, for the round line and the campaign's history
// (ConsumptionFile, TripLedger): per sub row the sum of the drops between counts while not docked (calm and incident modes
// apart), the hours at sea, the ship-mode episodes by kind, and what the remedies brought back (moves, refills, recycles,
// crafts, salvage: the owners report through Restored and Salvaged).
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The ledger's use per round and what its remedies restored.</summary>
    internal static partial class StockLedger
    {
        /// <summary>Seconds at sea this round (the ship mode not Docked).</summary>
        private static ref double seaSeconds => ref Mine.seaSeconds;
        /// <summary>Game seconds of the last second watched (NaN: none yet).</summary>
        private static ref double watchedAt => ref Mine.watchedAt;
        /// <summary>The ship mode at the last second watched.</summary>
        private static ref ShipModeState lastMode => ref Mine.lastMode;
        /// <summary>A mode was watched this round.</summary>
        private static ref bool modeSeen => ref Mine.modeSeen;
        /// <summary>Episodes this round by ship mode (a calm mode left for this one).</summary>
        private static int[] episodes => Mine.episodes;
        /// <summary>Units restored this round by remedy kind (the owners report them, <see cref="Restored"/>).</summary>
        private static int[] restored => Mine.restored;
        /// <summary>Salvaged units this round by role (K3's salvage reports them, <see cref="Salvaged"/>).</summary>
        private static Dictionary<string, int> salvaged => Mine.salvaged;
        /// <summary>2.25.0: what the stock crafts put into the machines this round, by name (at home and at sea; not a player's orders).</summary>
        private static Dictionary<string, int> materials => Mine.materials;
        /// <summary>Game seconds the round's first watched second (the trip line's start).</summary>
        internal static double RoundFrom { get => Mine.RoundFrom; private set => Mine.RoundFrom = value; }

        /// <summary>Hours at sea this round (D8: the denominator of the rates and the trip's length).</summary>
        internal static double SeaHours => seaSeconds / 3600.0;

        /// <summary>The ship-mode episodes this round (the trip line's "incidents by kind").</summary>
        internal static int Episodes(ShipModeState mode) => (int)mode < episodes.Length ? episodes[(int)mode] : 0;

        /// <summary>Units restored this round by a remedy (Move, Refill, Recycle, Craft, Salvage), for the round line.</summary>
        internal static int RestoredBy(RemedyKind how) => (int)how < restored.Length ? restored[(int)how] : 0;

        /// <summary>The salvage by role this round (the trip line).</summary>
        internal static IReadOnlyDictionary<string, int> SalvagedByRole => salvaged;

        /// <summary>
        /// An owner restored <paramref name="n"/> units of a ledger stock with remedy <paramref name="how"/> (the ledger's moves and
        /// crafts, StockTargets docked; K2's Empties for refills and recycles, K3's salvage).
        /// </summary>
        internal static void Restored(RemedyKind how, int n)
        {
            if (n <= 0 || (int)how >= restored.Length) { return; }
            restored[(int)how] += n;
        }

        /// <summary>2.25.0: a stock craft started: its ingredients count as used.</summary>
        internal static void NoteMaterials(AIObjectiveFabricate craft)
        {
            foreach (var item in craft.Ingredients) { materials[item.Name] = (materials.TryGetValue(item.Name, out int had) ? had : 0) + 1; }
        }

        /// <summary>The round line's "｜製作用掉材料：…" ("" when nothing was made).</summary>
        private static string MaterialWords()
        {
            if (materials.Count == 0) { return ""; }
            var sb = new StringBuilder("｜製作用掉材料：");
            bool first = true;
            foreach (var pair in materials)
            {
                sb.Append(first ? "" : "、").Append(pair.Key).Append(' ').Append(pair.Value);
                first = false;
            }
            return sb.ToString();
        }

        /// <summary>K3's salvage brought <paramref name="n"/> units of a role home (the trip line's "salvage by role"; also Restored).</summary>
        internal static void Salvaged(string role, int n)
        {
            if (n <= 0 || string.IsNullOrEmpty(role)) { return; }
            salvaged[role] = (salvaged.TryGetValue(role, out int had) ? had : 0) + n;
            Restored(RemedyKind.Salvage, n);
        }

        /// <summary>Each second: the hours at sea and the mode episodes (a calm mode left for an incident mode counts one).</summary>
        private static void WatchMode(double now)
        {
            var mode = ShipMode.Mode;
            if (double.IsNaN(RoundFrom)) { RoundFrom = now; }
            if (!double.IsNaN(watchedAt) && mode != ShipModeState.Docked) { seaSeconds += Math.Max(0.0, Math.Min(5.0, now - watchedAt)); }
            watchedAt = now;
            if (modeSeen && mode != lastMode && IsCalm(lastMode) && !IsCalm(mode) && (int)mode < episodes.Length) { episodes[(int)mode]++; }
            lastMode = mode;
            modeSeen = true;
        }

        /// <summary>Cruising or Docked.</summary>
        private static bool IsCalm(ShipModeState mode) => mode == ShipModeState.Docked || mode == ShipModeState.Cruising;

        /// <summary>
        /// At each count away from port: each kept row's drop since the last count is use (A-7.1), in the calm or the incident
        /// bucket; in port the chain is broken (deliveries and the port's own moves are no use). 2.23.1 (play 12-22: a 27-minute
        /// trip "used up" 22 diving suits): what lies loose aboard is still there, and what isn't used up by use (a suit) was
        /// only away when it is counted again (<see cref="StockRules.Lasting"/>).
        /// </summary>
        private static void Usage(double now)
        {
            bool port = InPort;
            bool calm = ShipMode.Gate(ShipGate.Ledger);
            foreach (var row in order)
            {
                if (!row.Persist) { continue; }
                if (port)
                {
                    row.PrevHave = float.NaN;
                    continue;
                }
                float aboard = row.Have + (row.Count?.Loose.Count ?? 0);
                float drop = float.IsNaN(row.PrevHave) ? 0f : row.PrevHave - aboard;
                row.PrevHave = aboard;
                if (drop > 0f)
                {
                    if (calm) { row.UsedCalm += drop; } else { row.UsedIncident += drop; }
                }
                else if (drop < 0f && StockRules.Lasting(row.Id.Kind)) { BackAgain(row, -drop); }
            }
        }

        /// <summary>Units of a lasting stock counted again: they were away, not used (the calm bucket first).</summary>
        private static void BackAgain(Row row, float n)
        {
            float calm = Math.Min(row.UsedCalm, n);
            row.UsedCalm -= calm;
            row.UsedIncident = Math.Max(0f, row.UsedIncident - (n - calm));
        }

        /// <summary>This round's use in words, the most first ("焊料 3、滅火器 2"; "" when nothing was used).</summary>
        internal static string UsedWords(int max)
        {
            usedScratch.Clear();
            foreach (var row in order)
            {
                if (row.Persist && row.UsedCalm + row.UsedIncident > 0f) { usedScratch.Add(row); }
            }
            if (usedScratch.Count == 0) { return ""; }
            usedScratch.Sort(byUse);
            var sb = new StringBuilder();
            for (int i = 0; i < usedScratch.Count && i < max; i++)
            {
                var row = usedScratch[i];
                sb.Append(i > 0 ? "、" : "").Append(row.Label).Append(' ').Append((row.UsedCalm + row.UsedIncident).ToString("0.#"));
            }
            if (usedScratch.Count > max) { sb.Append('…'); }
            usedScratch.Clear();
            return sb.ToString();
        }

        /// <summary>Scratch: the rows with use (UsedWords).</summary>
        private static readonly List<Row> usedScratch = new List<Row>();
        /// <summary>The most used first.</summary>
        private static readonly Comparison<Row> byUse = CompareUse;

        /// <summary>The larger use first, then by label.</summary>
        private static int CompareUse(Row a, Row b)
        {
            int c = (b.UsedCalm + b.UsedIncident).CompareTo(a.UsedCalm + a.UsedIncident);
            return c != 0 ? c : string.CompareOrdinal(a.Label, b.Label);
        }

        /// <summary>Round start: nothing used, restored or watched.</summary>
        private static void ResetUsage()
        {
            seaSeconds = 0;
            watchedAt = double.NaN;
            modeSeen = false;
            RoundFrom = double.NaN;
            Array.Clear(episodes, 0, episodes.Length);
            Array.Clear(restored, 0, restored.Length);
            salvaged.Clear();
            materials.Clear();
        }
    }
}
