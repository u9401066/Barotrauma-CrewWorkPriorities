// 2.22.0 P2 (M1, design §3.11): damage control's clocks into the ship's ledger. Called by the domains' Detect stages
// (損管: LedgerFlood and LedgerHull; 電力: LedgerPower; 維生: LedgerAir); each returns how many stocks and countdowns it wrote.
// 2.22.4 K3 (SPEC-2.22.4 §3.4 use 4, §5 K3 task 7; <IncidentFixes breach>): LedgerHull also writes the welding fuel aboard
// as a stock whose drain is the breach incidents being welded (the 2.22.2 review's spec-1: the Seal stake's StockUse is
// priced by HazardMap.Stock only once the ledger counts it). Ref R42 (Content/Items/Tools/tools.xml: weldingfueltank
// health 200 :306, tag weldingfuel; the welding tool drains its tank Condition -1 per second of use :164).
// 2.22.7 K1 (SPEC-2.22.7 §3.1 "Writes", I7): one writer of StockKind.WeldFuel: once the stock ledger counts (<StockFixes ledger>,
// StockLedger.WritesWeldFuel) it writes this same amount rule itself and LedgerHull stops; with the ledger off, 2.22.6.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Damage control's clocks into the ship's ledger (2.22.0 M1): once a second, in the same WorldState.Refreshed right after
    /// <see cref="Refresh"/> worked them out, the domains' Detect stages copy them with their basis. Nothing is computed
    /// here, so the ledger can't become a second truth beside the clocks (the live check "帳本 = 舊時鐘" compares the two).
    /// Only running clocks become countdowns. A label names a room only where the number comes from what the crew knows
    /// (the pools from known breaches and seen water; a room's air is Truth unless the crew has seen it, I3).
    /// </summary>
    internal static partial class DamageControl
    {
        /// <summary>Each occupied dry room's air seconds as UpdateAir worked them out this second (their minimum is <see cref="AirClock"/>).</summary>
        private static List<(Hull Hull, float Seconds)> airSeconds => Mine.airSeconds;
        /// <summary>The space the dry rooms have left and their net inflow, as UpdateClocks worked them out for <see cref="FloodClock"/>.</summary>
        private static ref float floodSpace => ref Mine.floodSpace;
        private static ref float floodRate => ref Mine.floodRate;
        /// <summary>2.22.4: the welding fuel's tag (vanilla's tanks and any mod's that burn in a welding tool).</summary>
        private static readonly Identifier WeldFuelTag = "weldingfuel".ToIdentifier();
        /// <summary>
        /// 2.22.4 (APPROX A25, NOTES-K3): condition points (of 100 per tank) one welder burns per second: vanilla's tool
        /// takes 1 condition per second from a 200-health tank, so half a point of its percentage.
        /// </summary>
        private const float WeldBurnPerSecond = 0.5f;
        /// <summary>When each writer last ran (game seconds; NaN: never), indexed by <see cref="LedgerPart"/>, for the live check.</summary>
        private static double[] ledgerRan => Mine.ledgerRan;

        /// <summary>The four ledger writers, for <see cref="LedgerRan"/>.</summary>
        internal enum LedgerPart { Flood = 0, Hull, Power, Air }

        /// <summary>Game seconds of the clocks' last update (NaN: none this round).</summary>
        internal static double ClocksAt { get => Mine.ClocksAt; private set => Mine.ClocksAt = value; }

        /// <summary>Game seconds a writer last ran (NaN: never): the live check compares only what was copied in the ledger's second.</summary>
        internal static double LedgerRan(LedgerPart part) => ledgerRan[(int)part];

        /// <summary>The soonest pool of dry rooms to fill, as <see cref="PoolSeconds"/> reads each (infinite: none filling): the live check's other path.</summary>
        internal static float SoonestPool()
        {
            float soonest = float.PositiveInfinity;
            foreach (var pool in pools)
            {
                if (!pool.Full) { soonest = Math.Min(soonest, pool.Seconds); }
            }
            return soonest;
        }

        /// <summary>
        /// Each pool of dry rooms filling at the known inflow, as a DryVolume countdown (scope: its largest room, stable while
        /// the pool is; site: the room its first known breach lets water into), and the whole ship's dry volume as a stock
        /// (what is left, all of it, the net inflow behind <see cref="FloodClock"/>).
        /// </summary>
        internal static int LedgerFlood(DetectContext c)
        {
            ledgerRan[(int)LedgerPart.Flood] = c.Now;
            int n = 0;
            float capacity = 0f;
            foreach (var pool in pools)
            {
                capacity += pool.Volume;
                float seconds = pool.Full ? float.PositiveInfinity : pool.Seconds;
                if (!Running(seconds)) { continue; }
                c.Clock(new Countdown(new StockId(StockKind.DryVolume, Largest(pool).ID), seconds, WorkClass.Ship, Basis.Estimated,
                    $"{PoolName(pool)} {Seconds(seconds)}淹滿", site: BreachRoom(pool).ID));
                n++;
            }
            if (pools.Count > 0)
            {
                c.Stock(new StockLevel(new StockId(StockKind.DryVolume), floodSpace, capacity, -floodRate, Basis.Estimated, c.Now));
                n++;
            }
            return n;
        }

        /// <summary>
        /// The buoyancy clock (0: already too heavy) and, while too heavy and sinking, the crush clock (a hard deadline); 2.22.4
        /// (&lt;IncidentFixes breach&gt;): the welding fuel aboard as a stock (<see cref="WeldFuelLevel"/>), unless the stock ledger
        /// writes it this second (2.22.7: one writer).
        /// </summary>
        internal static int LedgerHull(DetectContext c)
        {
            ledgerRan[(int)LedgerPart.Hull] = c.Now;
            int n = 0;
            if (!StockLedger.WritesWeldFuel(c.Now))
            {
                c.Stock(WeldFuelLevel(c.Now));
                n++;
            }
            if (Running(BuoyancyClock))
            {
                c.Clock(new Countdown(new StockId(StockKind.Buoyancy), BuoyancyClock, WorkClass.Ship, Basis.Estimated,
                    BuoyancyClock <= 0f ? "全船已經過重" : $"全船 {Seconds(BuoyancyClock)}後過重"));
                n++;
            }
            if (Running(CrushClock))
            {
                c.Clock(new Countdown(new StockId(StockKind.DepthMargin), CrushClock, WorkClass.Ship, Basis.Estimated,
                    CrushClock <= 0f ? "全船已到壓壞深度" : $"全船 {Seconds(CrushClock)}後到壓壞深度", hard: true));
                n++;
            }
            return n;
        }

        /// <summary>
        /// 2.22.4: the welding fuel aboard (the crew sub's tanks and those our crew carries) in condition points, 100 a full
        /// tank (Weights.WeldFuelPerTank), draining at <see cref="WeldBurnPerSecond"/> for each breach incident being welded
        /// now (Working). Estimated: the tanks are counted from the item snapshot, the drain is approximate. 2.22.7: internal, the
        /// stock ledger writes the same level once it counts (StockLedger.Count).
        /// </summary>
        internal static StockLevel WeldFuelLevel(double now)
        {
            float amount = 0f;
            int tanks = 0;
            IEnumerable<Item> items = ItemScan.Snapshot ? ItemScan.Tagged(WeldFuelTag) : ItemScan.World;
            foreach (var item in items)
            {
                if (item == null || item.Removed || !item.HasTag(WeldFuelTag)) { continue; }
                if (!WorldState.IsCrewSub(item.Submarine) && !(item.GetRootInventoryOwner() is Character owner && Sides.IsCrew(owner))) { continue; }
                amount += item.ConditionPercentage;
                tanks++;
            }
            float welding = IncidentBook.CountIn(IncidentKind.Breach, IncidentState.Working);
            return new StockLevel(new StockId(StockKind.WeldFuel), amount, tanks * Weights.Default.WeldFuelPerTank, -welding * WeldBurnPerSecond, Basis.Estimated, now);
        }

        /// <summary>The batteries' charge as a stock (when the sub has any), and the battery clock while it runs.</summary>
        internal static int LedgerPower(DetectContext c)
        {
            ledgerRan[(int)LedgerPart.Power] = c.Now;
            int n = 0;
            if (Battery >= 0f)
            {
                float capacity = Battery > 0f ? batteryCharge / Battery : float.PositiveInfinity;
                c.Stock(new StockLevel(new StockId(StockKind.Battery), batteryCharge, capacity, chargeRate, Basis.Estimated, c.Now));
                n++;
            }
            if (Running(PowerClock))
            {
                string label = Battery < 0f ? "沒有電池，反應爐也沒在發電" : PowerClock <= 0f ? "電池沒電了" : $"電池 {Seconds(PowerClock)}後沒電";
                c.Clock(new Countdown(new StockId(StockKind.Battery), PowerClock, WorkClass.Ship, Basis.Estimated, label));
                n++;
            }
            return n;
        }

        /// <summary>
        /// Each occupied dry room's air (as UpdateAir: anyone alive and human in it): a stock in oxygen units above the low
        /// line and, while it runs out, a Life countdown. Estimated when the crew has seen the room recently enough for its
        /// values to stand (Awareness.Seen), else Truth: then no crewmate acts on it and no player hears of it (I3).
        /// </summary>
        internal static int LedgerAir(DetectContext c)
        {
            ledgerRan[(int)LedgerPart.Air] = c.Now;
            int n = 0;
            foreach (var (hull, seconds) in airSeconds)
            {
                var id = new StockId(StockKind.Air, hull.ID);
                var basis = Awareness.Seen(hull) ? Basis.Estimated : Basis.Truth;
                if (air.TryGetValue(hull, out var state))
                {
                    float unit = hull.Volume / 100f;
                    c.Stock(new StockLevel(id, Math.Max(0f, state.Oxygen - AirLine) * unit, (100f - AirLine) * unit, state.Rate * unit, basis, c.Now));
                    n++;
                }
                if (!Running(seconds)) { continue; }
                string name = Storage.HullName(hull);
                c.Clock(new Countdown(id, seconds, WorkClass.Life, basis, seconds <= 0f ? $"{name} 一帶空氣不夠了" : $"{name} 一帶空氣 {Seconds(seconds)}", site: hull.ID));
                n++;
            }
            return n;
        }

        /// <summary>A clock that runs (finite, not NaN): the only ones written as countdowns.</summary>
        private static bool Running(float seconds) => !float.IsInfinity(seconds) && !float.IsNaN(seconds);

        /// <summary>The pool's largest room (the lowest id among equals): its scope in the ledger.</summary>
        private static Hull Largest(Pool pool)
        {
            Hull best = null;
            foreach (var h in pool.Hulls)
            {
                if (best == null || h.Volume > best.Volume || (h.Volume == best.Volume && h.ID < best.ID)) { best = h; }
            }
            return best;
        }

        /// <summary>The room the pool's first known breach lets water into, else its largest (as <see cref="PoolName"/> names it).</summary>
        private static Hull BreachRoom(Pool pool)
        {
            foreach (var gap in pool.Breaches)
            {
                foreach (var entity in gap.linkedTo)
                {
                    if (entity is Hull h) { return h; }
                }
            }
            return Largest(pool);
        }
    }
}
