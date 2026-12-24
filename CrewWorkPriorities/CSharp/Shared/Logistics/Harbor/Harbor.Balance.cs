// 2.26.2 (docs/design/2.23-STATION.md §7): the balance of stocks between the sub and our station, one table and one mover. It took
// the place of the station's spares carry, the surplus carry (D6) and the stock targets' draws from the station, which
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
    /// pockets at a time. To the station only what something there uses up (2.27.0): air first, then energy, rounds, food and
    /// medicine, and module crates; aboard what the sub lacks of its targets and what is made or taken apart there. What may cross
    /// at all is <see cref="DockGate"/>'s.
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
            /// <summary>A crate for both hands, put on the floor where no shelf takes it.</summary>
            public bool Floor;
            /// <summary>Machines of the station it feeds (air, generator fuel).</summary>
            public int Machines;
            /// <summary>What lies on each side (the giver's is asked thing by thing what may go: <see cref="Pick"/>).</summary>
            public readonly List<Item> BoatItems = new List<Item>(), StationItems = new List<Item>();
            /// <summary>What crosses now: no more than may go.</summary>
            public BalanceMove Move;
            /// <summary>What becomes of its shortage, and how many nobody brings.</summary>
            public RowState State;
            public int Left;
            /// <summary>Why the shortage isn't met from the other side, or not whole ("": there is none, or it is coming).</summary>
            public string Stuck = "";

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
            long started = Perf.Begin();
            stay.Counted = true;
            puts.Clear();
            CountTable(now);
            pendingBalance = 0;
            var hands = Character.CharacterList.Where(c => c.IsBot && !c.IsDead && !c.Removed && Config.IsManagedBot(c) && HomeScope.IsAtHome(c)).ToList();
            foreach (var row in table)
            {
                var next = BalanceRules.Next(row.Boat, row.Station, row.Batch, row.Over);
                string held = next.Count > 0 && (!Fixes.HomeBalance.On || (next.To == HomeSide.Station && Withheld(row))) ? Upkeep.RestockNote() : "";
                int coming = 0;
                if (next.Count > 0 && held.Length == 0)
                {
                    var give = Pick(row, next, now, out held);
                    row.Move = new BalanceMove(next.To, give.Count);
                    if (give.Count > 0) { coming = give.Count - OfferRow(row, next.To, give, hands, ref held); }
                }
                row.State = BalanceRules.State(row.Boat, row.Station, row.Batch, row.Over, next, coming, Homemade(row), out row.Left);
                row.Stuck = row.State is RowState.None or RowState.Coming ? "" : row.State == RowState.Blocked ? held : WhyNone(row);
                Unsaid(row, now);
            }
            NoteTable();
            Perf.End(PBalance, started);
        }

        /// <summary>
        /// The crew closes the shortage by its own work: a craft plan, empties a shelf refills, a medicine the medic makes, boxes the
        /// ammunition stock fills up (both only as far as the sub itself is short). What is left is to be bought.
        /// </summary>
        private static bool Homemade(BalanceRow row) => row.Target is StockTarget t
            ? StockTargets.RowOf(t.Key) is StockTargets.Row r && (r.Gap.Craftable > 0 || (r.Empty > 0 && StockTargets.RefillerFor(r) != null))
            : row.Kind switch
            {
                _ when row.Boat.Missing == 0 => false,
                StockKind.Medicine => MedicalCrafting.MakesAboard(row.What.Identifier),
                StockKind.TurretAmmo => AmmoStock.Makes(row.What),
                _ => false,
            };

        /// <summary>The table's own time (cwp_perf): once every ten seconds in one call.</summary>
        private static readonly Perf.Slot PBalance = Perf.Part("哨站：兩邊平衡");

        /// <summary>The spares of the station's machines are left to the players: &lt;Upkeep restock&gt; is off (2.27.0).</summary>
        private static bool Withheld(BalanceRow row) => row.Machines > 0 && !Upkeep.Restocks;

        /// <summary>Why the other side doesn't meet the shortage (the station's first).</summary>
        private static string WhyNone(BalanceRow row) => row.Station.Missing > 0
            ? row.Boat.Have == 0 ? "船上也沒有能用的" : $"船上只有 {row.Boat.Have} 個、要留 {row.Boat.Keep} 個"
            : row.Station.Have == 0 ? "哨站也沒有能用的" : $"哨站只有 {row.Station.Have} 個、要留 {row.Station.Keep} 個";

        /// <summary>A row may say "coming" this long with nothing of it on offer (game seconds).</summary>
        private const double OfferWithin = 180.0;
        /// <summary>Since when each row has said so.</summary>
        private static Dictionary<string, double> promised => Mine.promised;

        /// <summary>
        /// The balance's own check (2.27.0): what a row calls "coming" is offered or carried, or others are while it waits its turn. If not, for
        /// three minutes, the row has no answer after all: one line a stay, and the self-check names it.
        /// </summary>
        private static void Unsaid(BalanceRow row, double now)
        {
            if (row.State != RowState.Coming || carries.Values.Any(c => c.Row.Length > 0))
            {
                promised.Remove(row.Key);
                return;
            }
            if (!promised.TryGetValue(row.Key, out double since)) { promised[row.Key] = since = now; }
            if (now - since < OfferWithin || !stay.Unsaid.Add(row.Key)) { return; }
            Log($"自檢：{row.Name.Zh} 缺 {row.Boat.Missing + row.Station.Missing}，沒有說法", Microsoft.Xna.Framework.Color.Orange);
        }

        /// <summary>The rows of this stay whose shortage had no answer (the live check).</summary>
        internal static IReadOnlyCollection<string> UnsaidRows => stay.Unsaid;

        /// <summary>
        /// The first of the giver's things that may go, as many as the move takes, the fullest first.
        /// <paramref name="why"/>: why the first of the others may not go.
        /// </summary>
        private static List<Item> Pick(BalanceRow row, BalanceMove move, double now, out string why)
        {
            string first = null;
            var to = move.To == HomeSide.Station ? HomePlace.Station : HomePlace.Sub;
            var from = move.To == HomeSide.Station ? row.BoatItems : row.StationItems;
            from.Sort(byLoad);
            var claimed = Fabrication.ClaimedItems();
            bool May(Item item)
            {
                string not = "有人要拿去做東西";
                bool may = !claimed.Contains(item) && MayGive(item, to, now, out not);
                if (!may) { first ??= not; }
                return may;
            }
            var give = new List<Item>();
            foreach (var item in from)
            {
                if (give.Count >= move.Count) { break; }
                if (May(item)) { give.Add(item); }
            }
            // Counted, but in no cabinet: loose aboard or in a machine's output.
            why = first ?? (give.Count < move.Count ? "還散在地上或機器裡，收好才能搬" : "");
            return give;
        }

        /// <summary>What each bot was found to have a place for (<see cref="Puts"/>), as of this table.</summary>
        private static Dictionary<(Character, ItemPrefab, HomePlace), bool> puts => Mine.puts;

        /// <summary>The bot may put this kind of thing away on that side: a cabinet with room it can open and get to (one look per kind and table: the board asks each second).</summary>
        private static bool Puts(Character bot, Item item, HomePlace side)
        {
            var key = (bot, item.Prefab, side);
            return puts.TryGetValue(key, out bool may) ? may : puts[key] = PlaceFor(bot, item, side) != null;
        }

        /// <summary>One of them may; where no cabinet of that side has room, one look says it for all.</summary>
        private static bool AnyonePuts(List<Character> hands, Item item, HomePlace side)
        {
            for (int i = 0; i < hands.Count; i++)
            {
                if (Puts(hands[i], item, side)) { return true; }
                if (i == 0 && !Storage.RoomAt(item, side)) { return false; }
            }
            return hands.Count == 0;
        }

        /// <summary>
        /// Offers the row's items in loads of one kind of item; what isn't offered yet counts for the backlog. Returns how many find no room there
        /// (<paramref name="why"/> says it).
        /// </summary>
        private static int OfferRow(BalanceRow row, HomeSide side, List<Item> items, List<Character> hands, ref string why)
        {
            bool over = side == HomeSide.Station;
            var to = over ? HomePlace.Station : HomePlace.Sub;
            int offered = 0, nowhere = 0;
            ItemPrefab noRoom = null;
            foreach (var load in Loads(items, row.Floor))
            {
                if (row.Tier >= BalanceTier.Gear && carries.Values.Count(c => c.Row.Length > 0 && c.Tier >= BalanceTier.Gear) >= LoadsAtOnce) { break; }
                // Nowhere to put it: no job (each would be granted, find no place and be set aside, again and again).
                if (!row.Floor && (load[0].Prefab == noRoom || !AnyonePuts(hands, load[0], to)))
                {
                    noRoom = load[0].Prefab;
                    why = over ? "哨站沒有地方放" : "船上沒有地方放";
                    nowhere += load.Count;
                    continue;
                }
                string key = row.Key;
                var lead = load[0];
                bool floor = row.Floor;
                var carry = new Carry
                {
                    Task = over ? HomeTask.Spares : HomeTask.Aboard,
                    Items = load,
                    Destination = (bot, item) => PlaceFor(bot, item, to),
                    To = to,
                    Label = $"{(over ? "搬去哨站" : "哨站的搬上船")}：{load[0].Name} ×{load.Count}",
                    Row = key,
                    Tier = row.Tier,
                    Floor = row.Floor,
                    Still = () => Fixes.HomeBalance.On && RowOf(key) is BalanceRow r && (over ? !Withheld(r) && BalanceRules.StillRight(r.Boat, r.Station, 0) : BalanceRules.StillRight(r.Station, r.Boat, 0)),
                };
                // Only by one who has a pocket for it and a place to put it (or has it already): the nearest was sent, couldn't start, and the load
                // rested for five minutes.
                carry.Cost = bot => carry.Bot == bot || (FreeFor(bot, lead) && (floor || Puts(bot, lead, to))) ? HullChart.Seconds(bot, lead.CurrentHull) : float.PositiveInfinity;
                carry.Key = new WorkKey(WorkKind.Restock, load[0].ID, (int)carry.Task);
                float value = HomeValue.OfBalance(carry.Task, row.Tier, over ? row.Station : row.Boat);
                if (!Offer(carry, value)) { continue; }
                offered += load.Count;
                // A player once put it where it is: he is told how to keep a cabinet to himself.
                stay.TookPlaced |= over && load.Exists(Storage.PlayerPlaced);
            }
            pendingBalance += items.Count - offered - nowhere;
            return nowhere;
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
        internal static Item PlaceFor(Character bot, Item item, HomePlace side)
        {
            bool had = HomeScope.Recorded(item, out var before);
            HomeScope.Record(item, side);
            try { return side == HomePlace.Station ? StationCabinet(bot, item) : Storage.ContainerIn(bot, item, side); }
            finally { if (had) { HomeScope.Record(item, before); } else { HomeScope.Forget(item); } }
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
