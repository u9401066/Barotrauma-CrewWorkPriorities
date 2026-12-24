// 2.26.2 (docs/design/2.23-STATION.md §7): what people are told of the balance: what goes over, what comes aboard, and what neither
// side can spare: every shortage with its answer (2.27.0).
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
            FoodKey => Worded.Line("house.balance.food", "食物"),
            _ => key,
        };

        /// <summary>Registers the household list's rows: what both sides lack, what crosses, and what a workstation waits for.</summary>
        private static void RegisterRows()
        {
            Household.Register(Household.StockName, 35, LackRow);
            Household.Register("兩邊平衡", 36, FlowRow);
            Household.Register("工作站", 37, ToolRow);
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
        /// The rows with a shortage nobody brings, in the order of the tiers. The station's air and generator fuel have their own row
        /// (Household.Machines) unless the sub is short of it too.
        /// </summary>
        private static List<BalanceRow> Lacking() =>
            table.Where(r => r.State is RowState.Blocked or RowState.Make or RowState.Buy && (r.Machines == 0 || r.Boat.Missing >= r.Batch)).ToList();

        /// <summary>What both sides lack, each with how many, who has how many and what helps; four at most.</summary>
        private static Worded LackWords(List<BalanceRow> rows)
        {
            if (rows.Count == 0) { return default; }
            var items = Worded.Join("；", "; ", rows.Take(NamedAtMost).Select(r => Worded.Line("house.balance.both", "[item] 還差 [n]（船上 [a]、哨站 [b]），[how]",
                ("item", r.Name), ("n", $"{r.Left}"), ("a", $"{r.Boat.Have}"), ("b", $"{r.Station.Have}"), ("how", How(r)))));
            if (rows.Count > NamedAtMost) { items = Worded.Line("house.balance.more", "[items] 等 [n] 項", ("items", items), ("n", $"{rows.Count}")); }
            return Worded.Line("house.balance.lack", "兩邊都缺：[items]", ("items", items));
        }

        /// <summary>What helps: the crew makes it, somebody buys it, or what holds it back.</summary>
        private static Worded How(BalanceRow row) => row.State switch
        {
            RowState.Make => Worded.Line("house.balance.how.make", "做得出來"),
            RowState.Buy => Worded.Line("house.balance.how.buy", "要買"),
            _ => new Worded(row.Stuck, Lines.Free(row.Stuck, "house.balance.how.wait", "現在還搬不了")),
        };

        /// <summary>The household list's stock row (null: nothing lacks). What only the crew's own work closes waits for nobody's decision.</summary>
        private static HouseRow? LackRow()
        {
            if (!HomeScope.Joined) { return null; }
            var rows = Lacking();
            if (rows.Count == 0) { return null; }
            var words = LackWords(rows);
            return new HouseRow(words.Zh, rows.TrueForAll(r => r.State == RowState.Make) ? HouseBy.Queued : HouseBy.Player, HouseWeight.Stock + 2f, words.Said);
        }

        /// <summary>What both sides lack that wasn't told yet this stay, or not with this answer ("": nothing new).</summary>
        internal static string LackNews() => LackWords(Lacking().Where(r => !stay.Told.Contains((r.Key, r.State))).ToList()).Said ?? "";

        /// <summary>It is told now (the docking report, or the news after it).</summary>
        internal static void LackTold() { foreach (var r in Lacking()) { stay.Told.Add((r.Key, r.State)); } }

        /// <summary>A workstation that can't work for want of a thing (null: none): nobody takes one off the sub unasked.</summary>
        private static HouseRow? ToolRow()
        {
            if (!HomeScope.Joined || look.Unmet.IsEmpty || !look.Asked.TryGetValue(look.Unmet, out var desk)) { return null; }
            var tool = ItemPrefab.Prefabs.TryGet(look.Unmet, out var named) ? named : ItemPrefab.Prefabs.Where(p => p.Tags.Contains(look.Unmet)).OrderBy(p => p.DefaultPrice?.Price ?? int.MaxValue).ThenBy(p => p.Identifier.Value).FirstOrDefault();
            var words = Worded.Line("house.balance.tool", "[who]沒有[item]就不出工，我不會自己從船上搬", ("who", desk.Name), ("item", tool?.Name.Value ?? look.Unmet.Value));
            return new HouseRow(words.Zh, HouseBy.Player, HouseWeight.Stock - 3f, words.Said);
        }

        /// <summary>In the campaign's own data: the players were told how to keep a cabinet to themselves.</summary>
        private static readonly Identifier TipFlag = "cwp.marktip".ToIdentifier();

        /// <summary>The first time in a campaign that a load takes something a player once put into its cabinet: how to keep one to himself ("": not now).</summary>
        internal static string MarkTip() =>
            stay.TookPlaced && GameMain.GameSession?.Campaign?.CampaignMetadata is CampaignMetadata data && !data.HasKey(TipFlag)
                ? Lines.Get("house.balance.marktip", "要留的櫃子，開著它說「!櫃子 別動」。") : "";

        /// <summary>He was told: once is enough.</summary>
        internal static void TipTold()
        {
            if (GameMain.GameSession?.Campaign?.CampaignMetadata is CampaignMetadata data) { data.SetValue(TipFlag, true); }
        }

        /// <summary>What goes to that side: per row its name and how many (offered, carried, and still to come).</summary>
        private static List<(Worded Name, int Count)> Flow(HomePlace to)
        {
            var list = new List<(Worded, int)>();
            foreach (var row in table)
            {
                int n = carries.Values.Where(c => c.Row == row.Key && c.To == to).Sum(c => c.Items.Count);
                if (row.State != RowState.Blocked && row.Move.Count > 0 && row.Move.To == (to == HomePlace.Station ? HomeSide.Station : HomeSide.Sub)) { n = System.Math.Max(n, row.Move.Count); }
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

        /// <summary>One "[CWP 哨站]" line when what crosses the dock or what both sides lack changed, with the numbers of each kind.</summary>
        private static void NoteTable()
        {
            string flow = string.Join("；", table.Where(r => r.Move.Count > 0).Select(r =>
                $"{r.Name.Zh} {(r.Move.To == HomeSide.Station ? "→哨站" : "→船上")} {r.Move.Count}（船 {r.Boat.Have}/{r.Boat.Want} 留 {Kept(r.Boat)}，哨站 {r.Station.Have}/{r.Station.Want} 留 {Kept(r.Station)}{(r.Stuck.Length > 0 ? $"；{r.Stuck}" : "")}）"));
            string lack = string.Join("；", table.Where(r => r.Left > 0).Select(r => $"{r.Name.Zh} {r.Left}（船 {r.Boat.Have}/{r.Boat.Want}，哨站 {r.Station.Have}/{r.Station.Want}；{How(r).Zh}{(r.State == RowState.Blocked ? "" : $"，{r.Stuck}")}）"));
            string kinds = string.Join(",", table.Where(r => r.Move.Count > 0 || r.Left > 0).Select(r => $"{r.Key}{r.Move.To}{r.State}"));
            if (kinds == flowSaid) { return; }
            flowSaid = kinds;
            if (flow.Length > 0 || lack.Length > 0) { Log($"兩邊平衡：{(flow.Length > 0 ? flow : "沒有要搬的")}{(lack.Length > 0 ? $"｜還缺：{lack}" : "")}", Color.LightBlue); }
        }

        /// <summary>A side's keep in words ("all" for one that gives nothing).</summary>
        private static string Kept(in BalanceSide side) => side.Keep == BalanceSide.All ? "全部" : $"{side.Keep}";
    }
}
