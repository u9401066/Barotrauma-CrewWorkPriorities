// 2.26.2 (docs/design/2.23-STATION.md §7): what people are told of the balance: what goes over, what comes aboard, and what neither
// side can spare.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The balance in words.</summary>
    internal static partial class Harbor
    {
        /// <summary>Kinds named in one line at most.</summary>
        private const int NamedAtMost = 4;

        /// <summary>The flow last written to the console.</summary>
        private static ref string flowSaid => ref Mine.flowSaid;

        /// <summary>The word for a row that is no single item.</summary>
        private static Worded KindWord(string key) => key switch
        {
            "fuel:" => Worded.Line("house.balance.fuel", "發電機燃料"),
            GunKey => Worded.Line("house.balance.guns", "守衛的槍"),
            FoodKey => Worded.Line("house.balance.food", "食物"),
            _ => key,
        };

        /// <summary>Registers the household list's two rows: what crosses, and what both sides lack.</summary>
        private static void RegisterRows()
        {
            Household.Register("兩邊平衡", 36, FlowRow);
            Household.Register("兩邊都缺", 37, LackRow);
        }

        /// <summary>What crosses the dock now, both ways (null: nothing).</summary>
        private static HouseRow? FlowRow()
        {
            if (!HomeScope.Joined) { return null; }
            var over = Flow(HomePlace.Station);
            var back = Flow(HomePlace.Sub);
            if (over.Count == 0 && back.Count == 0) { return null; }
            var parts = new List<Worded>();
            if (over.Count > 0) { parts.Add(Worded.Line("house.balance.over", "搬去哨站 [items]", ("items", Listed(over)))); }
            if (back.Count > 0) { parts.Add(Worded.Line("house.balance.back", "搬上船 [items]", ("items", Listed(back)))); }
            var words = Worded.Line("house.balance.flow", "兩邊補給：[flow]", ("flow", Worded.Join("；", "; ", parts)));
            bool someone = carries.Values.Any(c => c.Row.Length > 0 && c.Bot != null);
            return new HouseRow(words.Zh, someone ? HouseBy.Crew : HouseBy.Queued, HouseWeight.Empties + 1f, words.Said);
        }

        /// <summary>
        /// What the station is short of and the sub can't spare (null: nothing): food, guns, rounds and energy; its air and generator fuel
        /// have their own rows (Household.Machines), what the sub lacks is the stock row's.
        /// </summary>
        private static HouseRow? LackRow()
        {
            if (!HomeScope.Joined || !Fixes.HomeBalance.On) { return null; }
            var short_ = table.Where(r => r.Tier <= BalanceTier.Food && r.Machines == 0 && r.Station.Missing > 0 && r.Stuck.Length > 0)
                .Select(r => Worded.Line("house.balance.short", "[item] [have]/[want]", ("item", r.Name), ("have", $"{r.Station.Have}"), ("want", $"{r.Station.Want}"))).ToList();
            if (short_.Count == 0) { return null; }
            var words = Worded.Line("house.balance.lack", "哨站缺 [items]，船上也分不出來，買或帶回來", ("items", Worded.Join("、", ", ", short_.Take(NamedAtMost))));
            return new HouseRow(words.Zh, HouseBy.Player, HouseWeight.Stock - 2f, words.Said);
        }

        /// <summary>What goes to that side: per row its name and how many (offered, carried, and still to come).</summary>
        private static List<(Worded Name, int Count)> Flow(HomePlace to)
        {
            var list = new List<(Worded, int)>();
            foreach (var row in table)
            {
                int n = carries.Values.Where(c => c.Row == row.Key && c.To == to).Sum(c => c.Items.Count);
                if (Fixes.HomeBalance.On && row.Stuck.Length == 0 && row.Move.Count > 0 && row.Move.To == (to == HomePlace.Station ? HomeSide.Station : HomeSide.Sub)) { n = System.Math.Max(n, row.Move.Count); }
                if (n > 0) { list.Add((row.Name, n)); }
            }
            return list;
        }

        /// <summary>"氧氣罐 ×4、鐵 ×19 等 6 項".</summary>
        private static Worded Listed(List<(Worded Name, int Count)> flow)
        {
            var names = Worded.Join("、", ", ", flow.Take(NamedAtMost).Select(f => Worded.Line("house.balance.item", "[item] ×[n]", ("item", f.Name), ("n", $"{f.Count}"))));
            return flow.Count <= NamedAtMost ? names : Worded.Line("house.balance.more", "[items] 等 [n] 項", ("items", names), ("n", $"{flow.Count}"));
        }

        /// <summary>The docked summary's part ("" when nothing crosses).</summary>
        private static string BalanceWords() => FlowRow() is HouseRow row ? row.Text : "";

        /// <summary>One "[CWP 哨站]" line when what crosses the dock changed, with why each kind goes.</summary>
        private static void NoteTable()
        {
            string flow = string.Join("；", table.Where(r => r.Move.Count > 0).Select(r =>
                $"{r.Name.Zh} {(r.Move.To == HomeSide.Station ? "→哨站" : "→船上")} {r.Move.Count}（船 {r.Boat.Have}/{r.Boat.Want} 留 {Kept(r.Boat)}，哨站 {r.Station.Have}/{r.Station.Want} 留 {Kept(r.Station)}{(r.Stuck.Length > 0 ? $"；{r.Stuck}" : "")}）"));
            string kinds = string.Join(",", table.Where(r => r.Move.Count > 0).Select(r => $"{r.Key}{r.Move.To}{r.Stuck}"));
            if (kinds == flowSaid) { return; }
            flowSaid = kinds;
            if (flow.Length > 0) { Log($"兩邊平衡：{flow}", Color.LightBlue); }
        }

        /// <summary>A side's keep in words ("all" for one that gives nothing).</summary>
        private static string Kept(in BalanceSide side) => side.Keep == BalanceSide.All ? "全部" : $"{side.Keep}";
    }
}
