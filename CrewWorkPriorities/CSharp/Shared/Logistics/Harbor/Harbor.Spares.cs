using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 哨站備品 (stationstock, SPEC §8.1, design C9). An unloaded station is not simulated, so its spares are kept per
    /// machine: the station rows in force (&lt;HomeStock&gt;'s, else StockRules': 2 oxygen and 2 fuel per station machine of that kind) plus &lt;Home reserveoxygen
    /// reservefuel&gt;, raised by this stay's measured use (the station machines' swaps since docking × 1.5). What is short
    /// becomes Spares jobs in loads (the same kind from the same cabinet, a bot's pockets at a time), from the sub's spares
    /// above what the sub keeps (its readiness list, and at least its own stock target: the restock's rule, HomeScope.MayDraw with DrawNeed.Restock), into the station's cabinet
    /// the restock would use; the items become the station's in hand. Each machine kind's fuel is whatever its own slot
    /// takes (Refuel's lists): the ethanol generator's ethanol is station fuel like any other.
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>The share by which a stay's measured use raises the spares target.</summary>
        private const float UseFactor = 1.5f;

        /// <summary>One kind of station spare as the last scan saw it.</summary>
        internal readonly struct SpareLine
        {
            /// <summary>For the oxygen machines (else the fuel machines).</summary>
            public readonly bool Oxygen;
            /// <summary>Its name ("氧氣瓶", "醫用酒精").</summary>
            public readonly string Name;
            /// <summary>Usable spares the station holds.</summary>
            public readonly int Have;
            /// <summary>The target: per machine + reserve + this stay's use × 1.5.</summary>
            public readonly int Target;
            /// <summary>Station machines of the kind.</summary>
            public readonly int Machines;
            /// <summary>Why nothing is carried although it is short ("" when nothing stops it).</summary>
            public readonly string Stuck;

            /// <summary>Builds a line.</summary>
            public SpareLine(bool oxygen, string name, int have, int target, int machines, string stuck)
            {
                Oxygen = oxygen;
                Name = name;
                Have = have;
                Target = target;
                Machines = machines;
                Stuck = stuck ?? "";
            }
        }

        /// <summary>The last scan's lines (the summary, the readiness lines and the smoke check read them).</summary>
        private static readonly List<SpareLine> spareLines = new List<SpareLine>();
        /// <summary>Each kind is short now ([0] fuel, [1] oxygen): an offered load is still wanted.</summary>
        private static readonly bool[] sparesShort = new bool[2];
        /// <summary>Spare items short and not offered yet (the backlog's part).</summary>
        private static int pendingSpares;

        /// <summary>The last scan's station spares, per kind.</summary>
        internal static IReadOnlyList<SpareLine> SpareLines => spareLines;

        /// <summary>Round start.</summary>
        private static void ResetSpares()
        {
            spareLines.Clear();
            sparesShort[0] = sparesShort[1] = false;
            pendingSpares = 0;
        }

        /// <summary>
        /// The spares target of one kind: the station row's count for this many machines, the reserve, and this stay's
        /// swaps × <see cref="UseFactor"/> (rounded up).
        /// </summary>
        internal static int SparesTarget(bool oxygen, int machines, int reserve, int usedThisStay)
        {
            var kind = oxygen ? StockKind.O2Tanks : StockKind.ReactorFuel;
            // The station rows in force (<HomeStock>'s own <Target side="station">, else StockRules' defaults).
            var rows = StockTargets.Settings.Targets.Where(t => t.Side == HomeSide.Station && t.Kind == kind && t.Variant.Length == 0).ToList();
            if (rows.Count == 0) { rows = StockRules.Defaults.Where(t => t.Side == HomeSide.Station && t.Kind == kind).ToList(); }
            int perMachine = rows.Select(t => t.CountFor(0, 0, machines)).DefaultIfEmpty(2 * machines).Max();
            return perMachine + Math.Max(0, reserve) + (int)Math.Ceiling(Math.Max(0, usedThisStay) * UseFactor);
        }

        /// <summary>
        /// Every few seconds while docked with &lt;HomeFixes stationstock&gt;: each kind of the station's spares against its
        /// target, and the loads to fill it offered as Spares jobs.
        /// </summary>
        private static void StepSpares(bool docked, double now)
        {
            pendingSpares = 0;
            spareLines.Clear();
            sparesShort[0] = sparesShort[1] = false;
            if (!docked || !Fixes.StationStock.On) { return; }
            foreach (var line in Refuel.StationStock())
            {
                int machines = Refuel.StationMachines(line.Oxygen);
                int target = SparesTarget(line.Oxygen, machines, line.Reserve, UsedThisStay(line.Oxygen));
                int coming = InFlight(HomeTask.Spares, line.Oxygen);
                int missing = target - line.Have - coming;
                string stuck = missing > 0 ? OfferSpares(line, target, missing, now) : "";
                spareLines.Add(new SpareLine(line.Oxygen, line.Name, line.Have, target, machines, stuck));
                sparesShort[line.Oxygen ? 1 : 0] = line.Have + coming < target;
            }
        }

        /// <summary>The sub's stock targets read for <see cref="SubStockWant"/> (scratch).</summary>
        private static readonly List<StockGap> spareKeepGaps = new List<StockGap>();

        /// <summary>
        /// What the sub's stock targets want of this spare's kind (0: no target, or &lt;HomeFixes stock&gt; off; 2.22.7: the
        /// ledger's top-up, <see cref="KeepOf"/>): the sub keeps at least that much, so a station spare carried over is never
        /// what StockTargets draws straight back. Also the sub's keep for the station fuel draw (Refuel.PickSpare, canisters-3).
        /// </summary>
        internal static int SubStockWant(Item sample)
        {
            spareKeepGaps.Clear();
            StockTargets.Gaps(HomeSide.Sub, spareKeepGaps);
            int want = 0;
            foreach (var g in spareKeepGaps)
            {
                if (StockTargets.PrefabMay(g.Target, sample.Prefab)) { want = Math.Max(want, KeepOf(g)); }
            }
            spareKeepGaps.Clear();
            return want;
        }

        /// <summary>The loads for one short kind (offered as jobs); returns why nothing more can come ("" when it can).</summary>
        private static string OfferSpares(Refuel.StockLine line, int target, int missing, double now)
        {
            var sample = line.SubSpares.FirstOrDefault();
            if (sample == null) { return "船上也沒有能用的"; }
            int keep = Math.Max(Upkeep.SubKeepOf(sample), SubStockWant(sample));
            int spare = line.SubSpares.Count - keep - InFlight(HomeTask.Spares, line.Oxygen);
            if (spare <= 0 || !HomeScope.MayDraw(HomePlace.Sub, HomePlace.Station, DrawNeed.Restock, line.SubSpares.Count, keep, line.Have > 0))
            {
                return $"船上只有 {line.SubSpares.Count} 個、要留 {keep} 個";
            }
            // The spare list is a few seconds old: only what still lies in the sub as the sub's, on nobody.
            var free = line.SubSpares.Where(i => !Claimed(i) && Takeable(i, null, now) && HomeScope.PlaceOf(i.Submarine) == HomePlace.Sub &&
                HomeScope.Origin(i, quiet: true) == HomePlace.Sub && i.GetRootInventoryOwner() is not Character).Take(Math.Min(missing, spare)).ToList();
            int offered = 0;
            bool oxygen = line.Oxygen;
            foreach (var load in Loads(free))
            {
                var carry = new Carry
                {
                    Task = HomeTask.Spares,
                    Key = new WorkKey(WorkKind.Restock, load[0].ID, (int)HomeTask.Spares),
                    Items = load,
                    Destination = Upkeep.ProbeCabinet,
                    Reown = true,
                    Label = $"補哨站備品：{line.Name} ×{load.Count}",
                    Still = () => Fixes.StationStock.On && sparesShort[oxygen ? 1 : 0],
                    Oxygen = oxygen,
                };
                float value = HomeValue.OfStock(HomeTask.Spares, oxygen ? StockKind.O2Tanks : StockKind.ReactorFuel, line.Have, target);
                if (Offer(carry, value)) { offered += load.Count; }
            }
            pendingSpares += Math.Max(0, Math.Min(missing, spare) - offered);
            return "";
        }

        /// <summary>The station's swaps of this kind since the sub docked this stay (the measured use).</summary>
        private static int UsedThisStay(bool oxygen) => Math.Max(0, Refuel.StationSwaps(oxygen) - stay.SwapMark[oxygen ? 1 : 0]);
    }
}
