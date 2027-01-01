using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 哨站備品 (SPEC §8.1, design C9): what the station's machines use up, and what the sub keeps before it gives any. 2.27.0: the
    /// station's count is what they burn in twenty minutes at the measured rate, what world steps take from them while it is alone, and
    /// &lt;Home reserveoxygen reservefuel&gt;; a player's &lt;Target side="station"&gt; takes the sum's place. Each machine's fuel is whatever its own slot takes. The two
    /// lines (air, fuel) are the reports' view of the balance's rows. &lt;Upkeep restock="false"&gt; (or the whole home upkeep off):
    /// they are counted, and the sub gives none (2.27.0: <see cref="Withheld"/>).
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>One kind of station spare as the last look saw it.</summary>
        internal readonly struct SpareLine
        {
            /// <summary>For the oxygen machines (else the fuel machines).</summary>
            public readonly bool Oxygen;
            /// <summary>Its name ("氧氣瓶", "醫用酒精").</summary>
            public readonly string Name;
            /// <summary>Usable spares the station holds.</summary>
            public readonly int Have;
            /// <summary>What it wants (<see cref="StationWant"/>).</summary>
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

        /// <summary>As in StationWant, use the last station survey. A sub's reactor never creates a station reserve.</summary>
        internal static int StationReactors => look.Reactors;

        /// <summary>The balance's air and generator fuel for the station's machines (none: no such machine).</summary>
        internal static IReadOnlyList<SpareLine> SpareLines =>
            table.Where(r => r.Machines > 0).Select(r => new SpareLine(r.Tier == BalanceTier.Air, r.Name.Zh, r.Station.Have, r.Station.Want, r.Machines, r.Stuck)).ToList();

        /// <summary>
        /// What the station wants of a target's kind (2.27.0): a player's own &lt;Target side="station"&gt; as he wrote it; else only what
        /// something there uses up: its machines' oxygen and fuel, rods for a reactor of its own, cells where a device takes one.
        /// Nothing else goes over by itself: no suits, welding fuel or extinguishers.
        /// </summary>
        internal static int StationWant(StockTarget t)
        {
            bool air = t.Kind == StockKind.O2Tanks, fuel = t.Kind == StockKind.ReactorFuel;
            var burn = air || fuel ? Refuel.StationBurn(air) : default;
            foreach (var own in StockTargets.Settings.Targets)
            {
                if (own.Side != HomeSide.Station || own.Kind != t.Kind || own.Variant != t.Variant || StockRules.IsDefault(own)) { continue; }
                int machines = t.Kind == StockKind.FuelRods ? look.Reactors : burn.Machines, crew = StockTargets.CrewCount();
                return own.Scale == TargetScale.PerMachine && machines == 0 ? 0 : own.CountFor(crew, crew, machines);
            }
            if (t.Variant.Length > 0) { return 0; }
            if (air || fuel) { return burn.Machines == 0 ? 0 : BalanceRules.Uses(burn.Burn, burn.Unknown, burn.Alone, look.Steps, burn.Held, air ? HomeScope.Settings.ReserveOxygen : HomeScope.Settings.ReserveFuel); }
            return t.Kind == StockKind.FuelRods ? BalanceRules.Uses(0f, look.Reactors, look.RodsAlone, look.Steps, look.RodsHeld, 0)
                : t.Kind == StockKind.Cells && look.TakesCells ? StationCells : 0;
        }

        /// <summary>
        /// What the station keeps of a target's kind for itself: what it wants, and at least &lt;HomeStock stationkeep&gt; (one suit in any case
        /// where a workstation asks for one; of rods only what a reactor of its own wants).
        /// </summary>
        internal static int StationFloor(StockTarget t)
        {
            int want = StationWant(t);
            if (t.Variant.Length == 0 && t.Kind == StockKind.FuelRods) { return want; }
            bool asked = t.Variant.Length == 0 && t.Kind == StockKind.Suits && look.Asked.ContainsKey(Tags.HeavyDivingGear);
            return Math.Max(Math.Max(want, StockTargets.Settings.StationKeep), asked ? 1 : 0);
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
    }
}
