// 2.23.0 K1 (SPEC-2.23.0 §1): this package's sources of the household list. Each reads what its feature already knows, only when
// the list is asked for: the station's power (StationPower), the refuelling (Refuel.Brief), the station's spares
// (Harbor.SpareLines), the rooms' water, the devices below their repair threshold and the empties' counters.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The rows: power, oxygen, fuel, stock, water, broken devices, empties.</summary>
    internal static partial class Household
    {
        /// <summary>The names asked for elsewhere.</summary>
        private const string PowerName = "用電", StockName = "庫存";
        /// <summary>The empties' row (BulkHaul's).</summary>
        internal const string EmptiesName = "空罐";
        /// <summary>A room with less water than this (%) is a puddle, not a row.</summary>
        private const float WetRoom = 5f;

        /// <summary>Registers this package's sources.</summary>
        private static void RegisterRows()
        {
            Register(PowerName, 10, () => StationPower.Row(Timing.TotalTime));
            Register("氧氣", 20, () => Machines(oxygen: true));
            Register("燃料", 30, () => Machines(oxygen: false));
            Register(StockName, 35, Stock);
            Register("進水", 40, Water);
            Register("設備", 70, Broken);
        }

        /// <summary>
        /// The station's oxygen machines or fuel generators: due for a swap (the hand on the way, a spare to take, or none), else
        /// short of spares. Generators that starve the station are the power row's.
        /// </summary>
        private static HouseRow? Machines(bool oxygen)
        {
            var b = Refuel.Brief(oxygen, Timing.TotalTime);
            if (b.Machines == 0) { return null; }
            var kind = oxygen ? Worded.Line("house.row.oxygen", "氧氣") : Worded.Line("house.row.fuel", "燃料");
            var left = float.IsNaN(b.Minutes) ? default : Worded.Line("house.row.left", "，連備用的還能用約 [n] 分鐘", ("n", $"{b.Minutes:0}"));
            float weight = oxygen ? HouseWeight.Oxygen : HouseWeight.Stock;
            if (b.Due > 0 && (oxygen || !StationPower.SaysFuel))
            {
                var machine = oxygen ? Worded.Line("house.row.dispensers", "供氧機") : Worded.Line("house.row.generators", "發電機");
                var due = Worded.Line("house.row.due", "[kind]：[n] 台[machine]要換[item]（最低 [low]%[left]）",
                    ("kind", kind), ("n", $"{b.Due}"), ("machine", machine), ("item", b.Name), ("low", $"{b.Lowest:0}"), ("left", left));
                if (b.Hand != null && b.Due == 1) { return Row(And(due, Worded.Line("house.row.fetch", "[name] 去換了", ("name", b.Hand.Name))), HouseBy.Crew, weight); }
                if (b.Spare) { return Row(due, b.Hand != null ? HouseBy.Crew : HouseBy.Queued, weight + 1f); }
                return Row(And(due, Worded.Line("house.row.nospare", "沒有能換的，買或做[item]放進哨站的櫃子", ("item", b.Name))), HouseBy.Player, weight + 4f);
            }
            foreach (var line in Harbor.SpareLines)
            {
                if (line.Oxygen != oxygen || line.Have >= line.Target) { continue; }
                var words = Worded.Line("house.row.spares", "[kind]：哨站備用[item] [have]/[want][left]",
                    ("kind", kind), ("item", line.Name), ("have", $"{line.Have}"), ("want", $"{line.Target}"), ("left", left));
                if (line.Stuck.Length == 0) { return Row(And(words, Worded.Line("house.row.carry", "從船上搬")), HouseBy.Queued, HouseWeight.Stock - 1f); }
                var stuck = new Worded(line.Stuck, Lines.Free(line.Stuck, "house.row.nonespare", "船上沒有多的"));
                return Row(And(words, Worded.Line("house.row.buy", "[why]，買或做[item]", ("why", stuck), ("item", line.Name))), HouseBy.Player, HouseWeight.Stock + 1f);
            }
            return null;
        }

        /// <summary>A row from a phrase.</summary>
        private static HouseRow Row(Worded words, HouseBy by, float weight) => new HouseRow(words.Zh, by, weight, words.Said);

        /// <summary>Two phrases of one row.</summary>
        private static Worded And(params Worded[] parts) => Worded.Join("，", ", ", parts);

        /// <summary>The stock targets nobody can fill from home (Harbor's "還缺"; the station's own spares have their rows above).</summary>
        private static HouseRow? Stock()
        {
            var lacking = new List<string>();
            Harbor.StuckGaps(lacking);
            var words = lacking.Distinct().ToList();
            if (words.Count == 0) { return null; }
            // The targets' labels are Traditional Chinese: another language gets how many there are.
            string list = $"{string.Join("、", words.Take(4))}{(words.Count > 4 ? $" 等 {words.Count} 項" : "")}";
            var what = new Worded(list, Lines.Free(list, "house.row.kinds", "有些東西"));
            return Row(Worded.Line("house.row.stock", "庫存：家裡補不到[what]，要買或帶回來", ("what", what)), HouseBy.Player, HouseWeight.Stock + 2f);
        }

        /// <summary>Rooms of the station with water in them: someone welding, leaks waiting, a pump at work, or nothing that would dry them.</summary>
        private static HouseRow? Water()
        {
            var station = HomeScope.Station;
            if (station == null) { return null; }
            var wet = Hull.HullList.Where(h => h.Submarine == station && !h.IsWetRoom && h.WaterPercentage >= WetRoom).OrderByDescending(h => h.WaterPercentage).ToList();
            if (wet.Count == 0) { return null; }
            var rooms = Worded.Join("、", ", ", wet.Take(2).Select(h => (Worded)$"{Awareness.RoomName(h)} {h.WaterPercentage:0}%"));
            var words = Worded.Line("house.row.water", "進水：[n] 間，[rooms]", ("n", $"{wet.Count}"), ("rooms", rooms));
            float weight = HouseWeight.Water + System.Math.Min(4f, wet[0].WaterPercentage / 25f);
            int leaks = Gap.GapList.Count(g => g.Submarine == station && !g.IsRoomToRoom && g.Open > 0f && g.ConnectedDoor == null);
            var welder = leaks == 0 ? null : HandAt<AIObjectiveFixLeak>(o => o.Leak?.Submarine == station);
            if (welder != null) { return Row(And(words, Worded.Line("house.row.welding", "[name] 在補漏", ("name", welder.Name))), HouseBy.Crew, weight); }
            if (leaks > 0) { return Row(And(words, Worded.Line("house.row.leaks", "[n] 個漏洞等著補", ("n", $"{leaks}"))), HouseBy.Queued, weight); }
            bool pump = ItemScan.Of(ScanBucket.Pump).Any(i => !i.Removed && i.Submarine == station && i.Condition > 0f && i.GetComponent<Pump>()?.HasPower == true);
            return pump ? Row(And(words, Worded.Line("house.row.pumping", "抽水機在抽")), HouseBy.Queued, weight - 5f)
                : Row(And(words, Worded.Line("house.row.nopump", "哨站沒有能動的抽水機，裝一台或先讓它有電")), HouseBy.Player, weight);
        }

        /// <summary>Devices of the sub and the station below their repair threshold.</summary>
        private static HouseRow? Broken()
        {
            var low = Item.RepairableItems.Where(i => i != null && !i.Removed && !WorldState.IsDecor(i) && !i.NonInteractable && HomeScope.IsHome(i.Submarine) &&
                i.Repairables.Any(r => r.IsBelowRepairThreshold)).OrderBy(i => i.ConditionPercentage).ToList();
            if (low.Count == 0) { return null; }
            var worst = low[0];
            var words = Worded.Line("house.row.broken", "設備：[n] 件要修，最差的是[item]（[room]）[pct]%",
                ("n", $"{low.Count}"), ("item", worst.Name), ("room", Awareness.RoomName(worst.CurrentHull)), ("pct", $"{worst.ConditionPercentage:0}"));
            float weight = HouseWeight.Broken + (worst.Condition <= 0f ? 2f : 0f);
            var hand = HandAt<AIObjectiveRepairItem>(o => low.Contains(o.Item));
            if (hand != null) { return Row(And(words, Worded.Line("house.row.repairing", "[name] 在修", ("name", hand.Name))), HouseBy.Crew, weight); }
            return low.Any(HomeScope.ResidentRepairs) ? Row(And(words, Worded.Line("house.row.residents", "哨站居民在修")), HouseBy.Crew, weight) : Row(words, HouseBy.Queued, weight);
        }

        /// <summary>A crew bot whose objective of this type (with its steps) is the one asked for (null: nobody).</summary>
        internal static Character HandAt<T>(System.Func<T, bool> which) where T : AIObjective
        {
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.IsDead || c.AIController is not HumanAIController ai || ai.ObjectiveManager == null) { continue; }
                foreach (var o in ai.ObjectiveManager.GetActiveObjectives<T>())
                {
                    if (which(o)) { return c; }
                }
            }
            return null;
        }
    }
}
