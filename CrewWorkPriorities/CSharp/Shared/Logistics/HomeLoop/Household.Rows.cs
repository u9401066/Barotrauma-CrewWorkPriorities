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
        private const string PowerName = "用電", StockName = "庫存", EmptiesName = "空罐";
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
            Register(EmptiesName, 80, EmptyTanks);
        }

        /// <summary>
        /// The station's oxygen machines or fuel generators: due for a swap (the hand on the way, a spare to take, or none), else
        /// short of spares. Generators that starve the station are the power row's.
        /// </summary>
        private static HouseRow? Machines(bool oxygen)
        {
            var b = Refuel.Brief(oxygen, Timing.TotalTime);
            if (b.Machines == 0) { return null; }
            string kind = oxygen ? "氧氣" : "燃料";
            string left = float.IsNaN(b.Minutes) ? "" : $"，連備用的還能用約 {b.Minutes:0} 分鐘";
            float weight = oxygen ? HouseWeight.Oxygen : HouseWeight.Stock;
            if (b.Due > 0 && (oxygen || !StationPower.SaysFuel))
            {
                string due = $"{kind}：{b.Due} 台{(oxygen ? "供氧機" : "發電機")}要換{b.Name}（最低 {b.Lowest:0}%{left}）";
                if (b.Hand != null && b.Due == 1) { return new HouseRow($"{due}，{b.Hand.Name} 去換了", HouseBy.Crew, weight); }
                if (b.Spare) { return new HouseRow(due, b.Hand != null ? HouseBy.Crew : HouseBy.Queued, weight + 1f); }
                return new HouseRow($"{due}，沒有能換的：買或做{b.Name}，放進哨站的櫃子", HouseBy.Player, weight + 4f);
            }
            foreach (var line in Harbor.SpareLines)
            {
                if (line.Oxygen != oxygen || line.Have >= line.Target) { continue; }
                string words = $"{kind}：哨站備用{line.Name} {line.Have}/{line.Target}{left}";
                return line.Stuck.Length > 0
                    ? new HouseRow($"{words}，{line.Stuck}：買或做{line.Name}", HouseBy.Player, HouseWeight.Stock + 1f)
                    : new HouseRow($"{words}，從船上搬", HouseBy.Queued, HouseWeight.Stock - 1f);
            }
            return null;
        }

        /// <summary>The stock targets nobody can fill from home (Harbor's "還缺"; the station's own spares have their rows above).</summary>
        private static HouseRow? Stock()
        {
            var lacking = new List<string>();
            Harbor.StuckGaps(lacking);
            var words = lacking.Distinct().ToList();
            return words.Count == 0 ? null
                : new HouseRow($"庫存：家裡補不到 {string.Join("、", words.Take(4))}{(words.Count > 4 ? $" 等 {words.Count} 項" : "")}，要買或帶回來", HouseBy.Player, HouseWeight.Stock + 2f);
        }

        /// <summary>Rooms of the station with water in them: someone welding, leaks waiting, a pump at work, or nothing that would dry them.</summary>
        private static HouseRow? Water()
        {
            var station = HomeScope.Station;
            if (station == null) { return null; }
            var wet = Hull.HullList.Where(h => h.Submarine == station && !h.IsWetRoom && h.WaterPercentage >= WetRoom).OrderByDescending(h => h.WaterPercentage).ToList();
            if (wet.Count == 0) { return null; }
            string words = $"進水：{string.Join("、", wet.Take(2).Select(h => $"{Awareness.RoomName(h)} {h.WaterPercentage:0}%"))}{(wet.Count > 2 ? $" 等 {wet.Count} 間" : "")}";
            float weight = HouseWeight.Water + System.Math.Min(4f, wet[0].WaterPercentage / 25f);
            int leaks = Gap.GapList.Count(g => g.Submarine == station && !g.IsRoomToRoom && g.Open > 0f && g.ConnectedDoor == null);
            var welder = leaks == 0 ? null : HandAt<AIObjectiveFixLeak>(o => o.Leak?.Submarine == station);
            if (welder != null) { return new HouseRow($"{words}，{welder.Name} 在補漏", HouseBy.Crew, weight); }
            if (leaks > 0) { return new HouseRow($"{words}，{leaks} 個漏洞等著補", HouseBy.Queued, weight); }
            bool pump = ItemScan.Of(ScanBucket.Pump).Any(i => !i.Removed && i.Submarine == station && i.Condition > 0f && i.GetComponent<Pump>()?.HasPower == true);
            return pump ? new HouseRow($"{words}，抽水機在抽", HouseBy.Queued, weight - 5f)
                : new HouseRow($"{words}，哨站沒有能動的抽水機：裝一台，或先讓它有電", HouseBy.Player, weight);
        }

        /// <summary>Devices of the sub and the station below their repair threshold.</summary>
        private static HouseRow? Broken()
        {
            var low = Item.RepairableItems.Where(i => i != null && !i.Removed && !WorldState.IsDecor(i) && !i.NonInteractable && HomeScope.IsHome(i.Submarine) &&
                i.Repairables.Any(r => r.IsBelowRepairThreshold)).OrderBy(i => i.ConditionPercentage).ToList();
            if (low.Count == 0) { return null; }
            var worst = low[0];
            string words = $"設備：{low.Count} 件要修，最差的是 {worst.Name}（{Awareness.RoomName(worst.CurrentHull)}）{worst.ConditionPercentage:0}%";
            float weight = HouseWeight.Broken + (worst.Condition <= 0f ? 2f : 0f);
            var hand = HandAt<AIObjectiveRepairItem>(o => low.Contains(o.Item));
            if (hand != null) { return new HouseRow($"{words}，{hand.Name} 在修", HouseBy.Crew, weight); }
            return low.Any(HomeScope.ResidentRepairs) ? new HouseRow($"{words}，哨站居民在修", HouseBy.Crew, weight) : new HouseRow(words, HouseBy.Queued, weight);
        }

        /// <summary>Empties on their way out, or waiting for a shelf the station doesn't have.</summary>
        private static HouseRow? EmptyTanks()
        {
            int due = Empties.DueCount, waiting = Empties.WaitingInPlace;
            if (due > 0) { return new HouseRow($"空罐：{due} 件要回收{(waiting > 0 ? $"，{waiting} 件等充" : "")}", HouseBy.Queued, HouseWeight.Empties); }
            return waiting > 0 ? new HouseRow($"空罐：{waiting} 件等充，這裡沒有會充的架子：裝一個，或帶回船上充", HouseBy.Player, HouseWeight.Empties) : null;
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
