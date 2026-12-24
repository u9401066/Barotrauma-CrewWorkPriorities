// 2.26.2 (docs/design/2.23-STATION.md §7): the balance of stocks between the sub and our station, one table and one mover. It took
// the place of the station's spares carry, the surplus carry (D6, stationcap) and the stock targets' draws from the station, which
// each knew one way of some kinds. The rule is Domain/Home/BalanceRules.cs, the wants Harbor.Needs.cs, the counting Harbor.Count.cs.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 兩邊平衡 (&lt;HomeFixes balance&gt;). Docked at home, every stock is a row with what each side has, wants and keeps
    /// (<see cref="BalanceSide"/>): the side that is short gets what the other has above its keep, as board jobs of a bot's
    /// pockets at a time. Air first, then energy, arms, food, gear, materials to where things are made, and module crates into
    /// the station. With the sub's cabinets nearly full (<see cref="BalanceRules.Full"/>) what it has too much of goes over
    /// too, up to a limit (stationcap). Never a player's thing (TakeGate); one a player put where it is, or in a cabinet he set,
    /// only for air and energy, as the station's spares always did; never a mission's cargo, an issued weapon, what an operation or a
    /// hand-over keeps, nor what crossed already this stay.
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>The table is made anew this often (game seconds).</summary>
        private const double BalanceEvery = 10.0;
        /// <summary>Loads of gear, materials and crates offered or carried at once (what is more urgent isn't held back).</summary>
        private const int LoadsAtOnce = 8;

        /// <summary>One stock on both sides.</summary>
        internal sealed class BalanceRow
        {
            /// <summary>Its key among the rows ("Suits:", "material:iron").</summary>
            public string Key = "";
            /// <summary>Its name for the players: an item's own, or the kind's word.</summary>
            public Worded Name;
            /// <summary>What it is for.</summary>
            public BalanceTier Tier;
            /// <summary>The kind its value on the board is taken from.</summary>
            public StockKind Kind;
            /// <summary>The stock target it is (null: none).</summary>
            public StockTarget? Target;
            /// <summary>The item, or the loader of the ammunition, it is about (null: a stock target, a kind of thing).</summary>
            public ItemPrefab What;
            /// <summary>Usable ones on each side: those on their way count where they go.</summary>
            public int BoatHave, StationHave;
            /// <summary>The two sides once the wants are known.</summary>
            public BalanceSide Boat, Station;
            /// <summary>A shortage smaller than this waits.</summary>
            public int Batch = 1;
            /// <summary>The most the station may hold of it when the sub is full (0: nothing is sent over for that).</summary>
            public int Cap;
            /// <summary>A crate for both hands, put on the floor where no shelf takes it.</summary>
            public bool Floor;
            /// <summary>Machines of the station it feeds (air, generator fuel).</summary>
            public int Machines;
            /// <summary>What lies on each side (the giver's is asked thing by thing what may go: <see cref="Pick"/>).</summary>
            public readonly List<Item> BoatItems = new List<Item>(), StationItems = new List<Item>();
            /// <summary>What crosses now: no more than may go.</summary>
            public BalanceMove Move;
            /// <summary>Why nothing crosses although a side is short ("" when nothing stops it).</summary>
            public string Stuck = "";

            /// <summary>What must not be held back by a player's mark, as ever: air, fuel and rods; cells only on their way aboard (no machine of the station runs on them).</summary>
            public bool Life(HomeSide to) => Tier is BalanceTier.Air or BalanceTier.Energy && (Kind != StockKind.Cells || to == HomeSide.Sub);
            /// <summary>The station's shortage worth a trip: a quarter of what its machines' spares should be, else <see cref="Batch"/>.</summary>
            public int Over => Machines > 0 ? Math.Max(Batch, BalanceRules.Batch(Station.Want)) : Batch;
        }

        /// <summary>The table of the last look, in the order of the tiers.</summary>
        private static List<BalanceRow> table => Mine.table;
        /// <summary>When the next look is due.</summary>
        private static ref double nextBalance => ref Mine.nextBalance;
        /// <summary>What crossed the dock this stay: it stays there.</summary>
        private static HashSet<Item> crossed => Mine.crossed;
        /// <summary>Items that should cross and aren't offered yet (the backlog's part).</summary>
        private static ref int pendingBalance => ref Mine.pendingBalance;

        /// <summary>The table (the summary, the household list, the live check).</summary>
        internal static IReadOnlyList<BalanceRow> Balance => table;

        /// <summary>Docked at home, every <see cref="BalanceEvery"/> s: the table, and what should cross offered as jobs, the most urgent first.</summary>
        private static void StepBalance(bool docked, double now)
        {
            if (!docked)
            {
                // A pause (an incident, the station's alarm) keeps the table for the reports; its loads are the job registry's.
                if (!HomeScope.Joined && table.Count > 0) { table.Clear(); }
                pendingBalance = 0;
                return;
            }
            if (!Cadence.Due(ref nextBalance, now, BalanceEvery)) { return; }
            CountTable(now);
            pendingBalance = 0;
            var hand = Character.CharacterList.FirstOrDefault(c => c.IsBot && !c.IsDead && !c.Removed && Config.IsManagedBot(c) && HomeScope.IsAtHome(c));
            bool full = Fullness(SubCabinets()) > BalanceRules.Full;
            foreach (var row in table)
            {
                var next = Fixes.HomeBalance.On ? BalanceRules.Next(row.Boat, row.Station, row.Batch, row.Over) : default;
                if (next.Count > 0)
                {
                    var give = Pick(row, next, now, spill: false);
                    row.Move = new BalanceMove(next.To, give.Count);
                    if (give.Count > 0) { OfferRow(row, next.To, give, spill: false, hand); }
                    else { row.Stuck = "多的是玩家放的，或有人在用"; }
                }
                else if (Fixes.HomeBalance.On && row.Cap > 0 && (full || !Fixes.StationCap.On))
                {
                    var spill = BalanceRules.Spill(row.Boat, row.Station, CapOf(row));
                    if (spill.Count > 0) { OfferRow(row, spill.To, Pick(row, spill, now, spill: true), spill: true, hand); }
                }
                if (row.Move.Count == 0 && row.Stuck.Length == 0 && row.Station.Missing >= row.Over) { row.Stuck = WhyNone(row); }
            }
            NoteTable();
        }

        /// <summary>The most the station may hold of what the sub sends for want of room (&lt;HomeFixes stationcap&gt; off: any number).</summary>
        private static int CapOf(BalanceRow row) => Fixes.StationCap.On ? row.Cap : int.MaxValue;

        /// <summary>Why the station's shortage isn't met by the sub.</summary>
        private static string WhyNone(BalanceRow row) =>
            !Fixes.HomeBalance.On ? "兩邊平衡關掉了" : row.Boat.Have == 0 ? "船上也沒有能用的" : $"船上只有 {row.Boat.Have} 個、要留 {row.Boat.Keep} 個";

        /// <summary>
        /// The first of the giver's things that may go, as many as the move takes: the fullest first, of guns the plainest. Sent over only for
        /// want of room (<paramref name="spill"/>): never medicine, weapons or explosives, whatever target counts them (as the surplus rule before).
        /// </summary>
        private static List<Item> Pick(BalanceRow row, BalanceMove move, double now, bool spill)
        {
            var from = move.To == HomeSide.Station ? row.BoatItems : row.StationItems;
            from.Sort(row.Key == GunKey ? byGun : byLoad);
            var claimed = Fabrication.ClaimedItems();
            var give = new List<Item>();
            foreach (var item in from)
            {
                if (give.Count >= move.Count) { break; }
                if (spill && Storage.KindOf(item.Prefab) is StoreKind.Medicine or StoreKind.MedicalDevice or StoreKind.Weapon or StoreKind.Explosive) { continue; }
                if (!claimed.Contains(item) && MayGive(item, row.Life(move.To), now)) { give.Add(item); }
            }
            return give;
        }

        /// <summary>Offers the row's items in loads of one kind of item; what isn't offered counts for the backlog.</summary>
        private static void OfferRow(BalanceRow row, HomeSide side, List<Item> items, bool spill, Character hand)
        {
            bool over = side == HomeSide.Station;
            int offered = 0, nowhere = 0;
            ItemPrefab noRoom = null;
            foreach (var load in Loads(items, row.Floor))
            {
                if (row.Tier >= BalanceTier.Gear && carries.Values.Count(c => c.Row.Length > 0 && c.Tier >= BalanceTier.Gear) >= LoadsAtOnce) { break; }
                // Nowhere to put it: no job (each would be granted, find no place and be set aside, again and again).
                if (!row.Floor && hand != null && (load[0].Prefab == noRoom || PlaceFor(hand, load[0], over ? HomePlace.Station : HomePlace.Sub) == null))
                {
                    noRoom = load[0].Prefab;
                    row.Stuck = over ? "哨站沒有地方放" : "船上沒有地方放";
                    nowhere += load.Count;
                    continue;
                }
                string key = row.Key;
                var carry = new Carry
                {
                    Task = !over ? HomeTask.Aboard : spill ? HomeTask.Surplus : HomeTask.Spares,
                    Items = load,
                    Destination = (bot, item) => PlaceFor(bot, item, over ? HomePlace.Station : HomePlace.Sub),
                    To = over ? HomePlace.Station : HomePlace.Sub,
                    Label = $"{(over ? spill ? "多的搬去哨站" : "搬去哨站" : "哨站的搬上船")}：{load[0].Name} ×{load.Count}",
                    Row = key,
                    Tier = row.Tier,
                    Floor = row.Floor,
                    Cost = Haul.HandsOnly(load[0]) ? bot => FreeFor(bot, load[0]) ? HullChart.Seconds(bot, load[0].CurrentHull) : float.PositiveInfinity : null,
                    Still = () => Fixes.HomeBalance.On && RowOf(key) is BalanceRow r && (over ? BalanceRules.StillRight(r.Boat, r.Station, spill ? CapOf(r) : 0) : BalanceRules.StillRight(r.Station, r.Boat, 0)),
                };
                carry.Key = new WorkKey(WorkKind.Restock, load[0].ID, (int)carry.Task);
                float value = spill ? HomeValue.OfChore(HomeTask.Surplus, 1f) : over ? HomeValue.OfBalance(carry.Task, row.Tier, row.Station) : HomeValue.OfBalance(carry.Task, row.Tier, row.Boat);
                if (Offer(carry, value)) { offered += load.Count; }
            }
            if (!spill) { pendingBalance += items.Count - offered - nowhere; }
        }

        /// <summary>The row with this key (null: none now).</summary>
        private static BalanceRow RowOf(string key)
        {
            foreach (var row in table) { if (row.Key == key) { return row; } }
            return null;
        }

        /// <summary>
        /// The container for the item on that side, asked as if it were that side's already (the ownership boundary would refuse it), its
        /// record left as it was; null: none.
        /// </summary>
        private static Item PlaceFor(Character bot, Item item, HomePlace side)
        {
            if (side == HomePlace.Station) { return Upkeep.ProbeCabinet(bot, item); }
            bool had = HomeScope.Recorded(item, out var before);
            HomeScope.Record(item, side);
            try { return Storage.ContainerIn(bot, item, side); }
            finally { if (had) { HomeScope.Record(item, before); } else { HomeScope.Forget(item); } }
        }

        /// <summary>The sub's storage cabinets: storage furniture of the sub, not a player's main cabinet, not a machine.</summary>
        private static List<Item> SubCabinets() =>
            ItemScan.Of(ScanBucket.FixedContainer).Where(c => !c.Removed && c.OwnInventory != null && HomeScope.PlaceOf(c.Submarine) == HomePlace.Sub &&
                Storage.IsHomeStorage(c) && Storage.HoldsSpares(c) && !Storage.PlayerHome(c)).ToList();

        /// <summary>The share of the cabinets' slots in use (0 with no cabinets).</summary>
        private static float Fullness(List<Item> cabinets)
        {
            int slots = 0, used = 0;
            foreach (var c in cabinets)
            {
                var inv = c.OwnInventory;
                slots += inv.Capacity;
                for (int i = 0; i < inv.Capacity; i++) { if (!inv.IsSlotEmpty(i)) { used++; } }
            }
            return slots == 0 ? 0f : used / (float)slots;
        }

        /// <summary>A stock target of the sub waits for a load from the station that is offered or under way (StockTargets' "nobody is on it").</summary>
        internal static bool Bringing(StockTarget target)
        {
            string key = KeyOf(target);
            foreach (var c in carries.Values) { if (c.To == HomePlace.Sub && c.Row == key) { return true; } }
            return false;
        }
    }
}
