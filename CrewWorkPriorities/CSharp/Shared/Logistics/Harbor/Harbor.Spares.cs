using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 哨站備品 (SPEC §8.1, design C9): how many spares the station's machines want, and what the sub keeps before it gives any.
    /// The station's count is the row in force (&lt;HomeStock&gt;'s, else StockRules': 2 oxygen and 2 fuel per machine) plus
    /// &lt;Home reserveoxygen reservefuel&gt;, raised by this stay's measured use (the swaps since docking × 1.5) and, for fuel, by
    /// what the generators use up while the station is alone (2.26.2). Each machine's fuel is whatever its own slot takes. The two
    /// lines (air, fuel) are the reports' view of the balance's rows. &lt;Upkeep restock="false"&gt; (or the whole home upkeep off):
    /// they are counted, and the sub gives none (2.27.0: <see cref="Withheld"/>).
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>The share by which a stay's measured use raises the spares target.</summary>
        private const float UseFactor = 1.5f;

        /// <summary>One kind of station spare as the last look saw it.</summary>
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

        /// <summary>The balance's air and generator fuel for the station's machines (none: no such machine).</summary>
        internal static IReadOnlyList<SpareLine> SpareLines =>
            table.Where(r => r.Machines > 0).Select(r => new SpareLine(r.Tier == BalanceTier.Air, r.Name.Zh, r.Station.Have, r.Station.Want, r.Machines, r.Stuck)).ToList();

        /// <summary>
        /// The spares target of one kind: the station row's count for this many machines, raised by this stay's swaps ×
        /// <see cref="UseFactor"/> (rounded up), for fuel at least what they use while the station is alone, and the reserve.
        /// </summary>
        internal static int SparesTarget(bool oxygen, int machines, int reserve, int usedThisStay)
        {
            var kind = oxygen ? StockKind.O2Tanks : StockKind.ReactorFuel;
            // The station rows in force (<HomeStock>'s own <Target side="station">, else StockRules' defaults).
            var rows = StockTargets.Settings.Targets.Where(t => t.Side == HomeSide.Station && t.Kind == kind && t.Variant.Length == 0).ToList();
            if (rows.Count == 0) { rows = StockRules.Defaults.Where(t => t.Side == HomeSide.Station && t.Kind == kind).ToList(); }
            int spares = rows.Select(t => t.CountFor(0, 0, machines)).DefaultIfEmpty(2 * machines).Max() + (int)Math.Ceiling(Math.Max(0, usedThisStay) * UseFactor);
            return oxygen ? spares + Math.Max(0, reserve) : BalanceRules.Fuel(spares, machines, StepsAlone, reserve);
        }

        /// <summary>The sub's stock targets read for <see cref="SubStockWant"/> (scratch).</summary>
        private static readonly List<StockGap> spareKeepGaps = new List<StockGap>();

        /// <summary>
        /// What the sub keeps of the thing's kind whatever the station lacks: its readiness list with the medic's share, its stock target,
        /// the medical kit's need.
        /// </summary>
        private static int BoatFloor(Item sample)
        {
            int keep = Math.Max(Upkeep.SubKeepOf(sample), SubStockWant(sample));
            foreach (var row in StockLedger.All)
            {
                if (row.Side == HomeSide.Sub && row.Id.Kind == StockKind.Medicine && row.Id.Variant == sample.Prefab.Identifier.Value) { keep = Math.Max(keep, row.Want); }
            }
            return keep;
        }

        /// <summary>
        /// What the sub's stock targets want of this spare's kind (0: no target, or &lt;HomeFixes stock&gt; off; 2.22.7: the
        /// ledger's top-up, <see cref="KeepOf"/>): the sub keeps at least that much, so a station spare carried over is never
        /// what is brought straight back.
        /// </summary>
        private static int SubStockWant(Item sample)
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

        /// <summary>
        /// 2.22.7 K1 (SPEC-2.22.7 §3.3, L3): how many of a sub target the sub keeps: the stock ledger's
        /// top-up for it (welding fuel: points over the points of a tank, rounded up) when the ledger wrote one, else the target's
        /// own want (2.22.6); &lt;HomeFixes surplusmargin&gt; is added on top by the caller. The read is recorded for self-check 物流 (d).
        /// </summary>
        internal static int KeepOf(StockGap gap)
        {
            if (!StockLedger.On) { return gap.Want; }
            var id = StockLedger.IdOf(gap.Target);
            if (!ShipLedger.TryWant(id, out var want))
            {
                StockLedger.ReadMissed(LedgerReader, id);
                return gap.Want;
            }
            StockLedger.ReadBy(LedgerReader, true);
            float per = gap.Target.Kind == StockKind.WeldFuel ? Math.Max(1f, Weights.Default.WeldFuelPerTank) : 1f;
            return Math.Max(0, (int)Math.Ceiling(want.Want / per - 0.001f));
        }

        /// <summary>The harbor's name as a reader of targets (self-check 物流 (d)).</summary>
        private const string LedgerReader = "港口";

        /// <summary>
        /// The station cabinet for what comes over (the item recorded as the station's already: <see cref="PlaceFor"/>): zoned storage's choice
        /// for the station; else (the station has no zones, and outpost cabinets often carry no label the item knows) any
        /// plain container there that takes it, holds spares the machines draw from (<see cref="Storage.HoldsSpares"/>) and
        /// the ownership boundary allows, nearest to the station's machines.
        /// </summary>
        private static Item StationCabinet(Character bot, Item item)
        {
            var station = HomeScope.Station;
            if (station == null) { return null; }
            // 2.22.7 (12-18, S7-7, <HomeFixes cleanupcrates>): never a crate vanilla's cleanup empties again (allowcleanup;
            // AIObjectiveCleanupItems.IsValidContainer): 12-18 carried surplus into the station's metal and chemical crates at
            // the docking hatch, and the crew's cleanup carried it out again, 16-23 % of the bots' time at home.
            if (Storage.ContainerIn(bot, item, HomePlace.Station) is Item chosen && !Storage.EmptiedByCleanup(chosen)) { return chosen; }
            var machines = Refuel.StationLevels().Select(m => m.Machine.WorldPosition).ToList();
            Item best = null;
            float bestDistance = float.MaxValue;
            foreach (var i in Item.ContainerItems)
            {
                if (i.Removed || i.Submarine != station || i.CurrentHull == null || i.GetRootInventoryOwner() is Character || !HomeScope.MayStore(HomePlace.Station, i)) { continue; }
                if (!Storage.HoldsSpares(i) || i.HasTag("refuelableitem".ToIdentifier()) || !i.IsInteractable(bot) || Armory.IsLocked(item, bot)) { continue; }
                if (Storage.EmptiedByCleanup(i) || HomeScope.NotOurs(i)) { continue; }
                if (i.GetComponent<ItemContainer>() is not ItemContainer container || container.Inventory == null || !container.HasAccess(bot) || !container.Inventory.CanBePut(item)) { continue; }
                float d = machines.Count == 0 ? Vector2.Distance(i.WorldPosition, bot.WorldPosition) : machines.Min(p => Vector2.Distance(i.WorldPosition, p));
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>The station's swaps of this kind since the sub docked this stay (the measured use).</summary>
        private static int UsedThisStay(bool oxygen) => Math.Max(0, Refuel.StationSwaps(oxygen) - stay.SwapMark[oxygen ? 1 : 0]);
    }
}
