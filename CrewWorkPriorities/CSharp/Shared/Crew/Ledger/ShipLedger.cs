// contract 2.22.0 (base commit). Owner after fan-out: P2 ledger (the bodies, the trip ledger later). The read API below is
// frozen for the other packages: P3's monitors (I1) and P4's air alert read it; P1's DomainHost is its only writer.
// 2.22.7 C0 (SPEC-2.22.7 §3.1, §4.2): the stock targets (StockWant): written with the stocks in the Detect stage (the stock
// ledger, K1, every second from its last count), sealed with them, read by Recovery, Readiness, Harbor and Board/Risk through
// TryWant, so lower layers read targets without naming Logistics. Empty until K1 writes them (every reader keeps its old source).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 全船帳本 (2.22 design §3.0, §3.1): the one place the ship's stocks, countdowns and needs are kept, written once a
    /// second by the domains' stages through <see cref="DomainHost"/> and read by everyone else. A picture is built, then
    /// sealed (the stocks and countdowns of this second), then the needs and the "nobody can" declarations are published;
    /// readers between two seconds always see one whole second. It only keeps what the domains wrote: no game state is read
    /// here, so it can never become a second truth beside the clocks it copies (checked by P2's "帳本 = 舊時鐘").
    /// </summary>
    internal static class ShipLedger
    {
        /// <summary>The stocks being written this second.</summary>
        private static readonly List<StockLevel> buildingStocks = new List<StockLevel>();
        /// <summary>The countdowns being written this second.</summary>
        private static readonly List<Countdown> buildingClocks = new List<Countdown>();
        /// <summary>The needs being raised this second (one per key: a key raised twice keeps the last).</summary>
        private static readonly List<Need> buildingNeeds = new List<Need>();
        /// <summary>The declarations being made this second.</summary>
        private static readonly List<Uncovered> buildingUncovered = new List<Uncovered>();
        /// <summary>2.22.7: the stock targets being written this second (one per stock: the same id twice keeps the last).</summary>
        private static readonly List<StockWant> buildingWants = new List<StockWant>();

        /// <summary>The last sealed stocks.</summary>
        private static List<StockLevel> stocks = new List<StockLevel>();
        /// <summary>The last sealed countdowns.</summary>
        private static List<Countdown> clocks = new List<Countdown>();
        /// <summary>The last sealed countdowns the crew may act on (not Truth).</summary>
        private static List<Countdown> known = new List<Countdown>();
        /// <summary>The last published needs.</summary>
        private static List<Need> needs = new List<Need>();
        /// <summary>The last published declarations.</summary>
        private static List<Uncovered> uncovered = new List<Uncovered>();
        /// <summary>2.22.7: the last sealed stock targets.</summary>
        private static List<StockWant> wants = new List<StockWant>();

        /// <summary>Game seconds of the sealed picture (NaN: nothing yet this round).</summary>
        public static double At { get; private set; } = double.NaN;

        /// <summary>Every stock of the last second.</summary>
        public static IReadOnlyList<StockLevel> Stocks => stocks;

        /// <summary>Every countdown of the last second, Truth ones included (forecasts and monitors only).</summary>
        public static IReadOnlyList<Countdown> Countdowns => clocks;

        /// <summary>The countdowns of the last second the crew may act on and a player may hear of (Known or Estimated: I3).</summary>
        public static IReadOnlyList<Countdown> Known => known;

        /// <summary>The needs of the last second.</summary>
        public static IReadOnlyList<Need> Needs => needs;

        /// <summary>The "nobody can" declarations of the last second (I1).</summary>
        public static IReadOnlyList<Uncovered> Uncovered => uncovered;

        /// <summary>2.22.7 (C0, §3.1): every stock target of the last second (empty while the stock ledger writes none).</summary>
        public static IReadOnlyList<StockWant> Wants => wants;

        /// <summary>2.22.7 (C0, §3.3): the last target of a stock (false: none was written last second: the reader keeps its own source).</summary>
        public static bool TryWant(StockId id, out StockWant want)
        {
            foreach (var w in wants)
            {
                if (w.Id.Equals(id)) { want = w; return true; }
            }
            want = default;
            return false;
        }

        /// <summary>The last reading of a stock (false: none was written last second).</summary>
        public static bool TryStock(StockId id, out StockLevel level)
        {
            foreach (var s in stocks)
            {
                if (s.Id.Equals(id)) { level = s; return true; }
            }
            level = default;
            return false;
        }

        /// <summary>The soonest running countdown of a kind (false: none); <paramref name="knownOnly"/> leaves out Truth ones.</summary>
        public static bool TrySoonest(StockKind kind, bool knownOnly, out Countdown soonest)
        {
            soonest = default;
            bool found = false;
            foreach (var c in knownOnly ? known : clocks)
            {
                if (c.Stock.Kind != kind || !c.Running) { continue; }
                if (!found || c.Seconds < soonest.Seconds) { soonest = c; found = true; }
            }
            return found;
        }

        /// <summary>Starts this second's picture (the host, before the Detect stages).</summary>
        internal static void Begin(double now)
        {
            buildingStocks.Clear();
            buildingClocks.Clear();
            buildingNeeds.Clear();
            buildingUncovered.Clear();
            buildingWants.Clear();
            building = now;
        }

        /// <summary>Game seconds of the picture being built.</summary>
        private static double building = double.NaN;

        /// <summary>Writes a stock reading into this second's picture (a Detect stage, through its context).</summary>
        internal static void Stock(in StockLevel level) => buildingStocks.Add(level);

        /// <summary>Writes a countdown into this second's picture (a Detect stage, through its context).</summary>
        internal static void Clock(in Countdown countdown) => buildingClocks.Add(countdown);

        /// <summary>2.22.7 (C0, §3.1): writes a stock target into this second's picture (the Detect stage, through its context); the same id twice keeps the last.</summary>
        internal static void Want(in StockWant want)
        {
            for (int i = 0; i < buildingWants.Count; i++)
            {
                if (buildingWants[i].Id.Equals(want.Id)) { buildingWants[i] = want; return; }
            }
            buildingWants.Add(want);
        }

        /// <summary>Seals the stocks and countdowns: from now on readers see this second's (the host, after the Detect stages).</summary>
        internal static void Seal()
        {
            stocks = new List<StockLevel>(buildingStocks);
            clocks = new List<Countdown>(buildingClocks);
            var k = new List<Countdown>(clocks.Count);
            foreach (var c in clocks)
            {
                if (c.Known) { k.Add(c); }
            }
            known = k;
            // 2.22.7: the targets with the stocks (an empty picture reuses the empty list: no allocation while nobody writes one).
            wants = buildingWants.Count == 0 && wants.Count == 0 ? wants : new List<StockWant>(buildingWants);
            At = building;
        }

        /// <summary>Raises a need for this second (Prepare, Respond or Recover, through the context); the same key twice keeps the last.</summary>
        internal static void Need(in Need need)
        {
            for (int i = 0; i < buildingNeeds.Count; i++)
            {
                if (buildingNeeds[i].Key.Equals(need.Key)) { buildingNeeds[i] = need; return; }
            }
            buildingNeeds.Add(need);
        }

        /// <summary>Declares a countdown nobody can carry this second, with the reason (Respond, through the context).</summary>
        internal static void CannotCover(in Countdown countdown, string why) => buildingUncovered.Add(new Uncovered(countdown, why));

        /// <summary>Publishes this second's needs and declarations (the host, before the Report stages).</summary>
        internal static void Publish()
        {
            needs = new List<Need>(buildingNeeds);
            uncovered = new List<Uncovered>(buildingUncovered);
        }

        /// <summary>Round start: forgets everything.</summary>
        internal static void Reset()
        {
            Begin(double.NaN);
            stocks = new List<StockLevel>();
            clocks = new List<Countdown>();
            known = new List<Countdown>();
            needs = new List<Need>();
            uncovered = new List<Uncovered>();
            wants = new List<StockWant>();
            At = double.NaN;
        }
    }
}
