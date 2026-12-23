// 2.22.1 P3: a player's "!做 / !craft" (P2 parses it and calls TryCraftFor): the order is planned like a stock target but
// without the reserves (the player wins, SPEC §1.3), one run at a time at an idle fabricator of ours; what the run makes is
// marked as that player's (Fabrication.Order: the take gate keeps everyone else off it for playerhold) and announced.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The players' craft orders.</summary>
    internal static partial class StockTargets
    {
        /// <summary>One player's order: what, how many runs are left, since when.</summary>
        internal sealed class CraftOrder
        {
            /// <summary>Who asked.</summary>
            public Character Player;
            /// <summary>What to make.</summary>
            public ItemPrefab Prefab;
            /// <summary>Runs of the final recipe still to start.</summary>
            public int Left;
            /// <summary>Game seconds it was given.</summary>
            public double At;
        }

        /// <summary>The open orders, oldest first.</summary>
        private static List<CraftOrder> orders => Mine.orders;
        /// <summary>An order is dropped after this long (game seconds).</summary>
        private const double OrderLife = 900.0;
        /// <summary>Runs one order may ask for.</summary>
        private const int MaxRuns = 5;

        /// <summary>The open orders (the live check, cwp_home through P1).</summary>
        internal static IReadOnlyList<CraftOrder> Orders => orders;

        /// <summary>TryCraftFor: checks and plans the order, keeps it and offers its first run now; false with why in words.</summary>
        private static bool Order(Character player, ItemPrefab prefab, int count, out string why)
        {
            why = "";
            if (!Fixes.HomeCraft.On) { why = "自動製作關著（<HomeFixes craft=\"false\">）"; return false; }
            if (player == null || prefab == null) { why = "沒有要做的東西"; return false; }
            if (HomeLoop.Mode != HomeMode.Docked) { why = "只有停靠在家（工作板開著）時才會幫忙做"; return false; }
            if (!prefab.FabricationRecipes.Values.Any(r => r.RequiredMoney <= 0 && !r.HideForNonTraitors)) { why = $"{prefab.Name} 沒有加工台的配方"; return false; }
            var pass = NewPass();
            if (pass == null) { why = "在家沒有能做的人"; return false; }
            var free = CraftPlanner.Make(prefab.Identifier, WorldFor(pass, prefab.Identifier, null));
            if (!free.Ok) { why = CraftPlanner.DescribeLack(free, Name, "在家的人"); return false; }
            var kept = CraftPlanner.Make(prefab.Identifier, WorldFor(pass, prefab.Identifier, lifeReserve));
            int amount = Math.Max(1, free.Steps[free.Steps.Count - 1].Recipe.Amount);
            int runs = Math.Clamp((int)Math.Ceiling(Math.Max(1, count) / (double)amount), 1, MaxRuns);
            orders.RemoveAll(o => o.Player == player && o.Prefab == prefab);
            orders.Add(new CraftOrder { Player = player, Prefab = prefab, Left = runs, At = GameClock.Now });
            craftPass = pass;
            PublishOrders(GameClock.Now);
            bool started = jobs.Values.Any(j => j.Order?.Player == player && j.Order.Prefab == prefab);
            var notes = new List<string>();
            if (!kept.Ok) { notes.Add("會用到留給救命庫存的材料（之後再補）"); }
            if (runs * amount < count) { notes.Add($"一次最多做 {runs * amount} 個"); }
            if (!started) { notes.Add("加工台都在忙，空出來就做"); }
            why = string.Join("；", notes);
            Note($"{player.Name} 要做 {prefab.Name} ×{count}：{runs} 次（每次 {amount} 個）{(why.Length > 0 ? $"｜{why}" : "")}");
            return true;
        }

        /// <summary>
        /// Each open order with no run under way offers its next run: the plan's first step (an ingredient first when the
        /// materials need making), without the reserves, at an idle fabricator of ours that some bot at home can run it at.
        /// </summary>
        private static void PublishOrders(double now)
        {
            if (orders.Count == 0) { return; }
            var pass = craftPass ?? NewPass();
            if (pass == null) { return; }
            var free = pass.Fabs.Where(f => !jobs.ContainsKey(CraftKey(f)) && WhyBusy(f, now, out _) == null).ToList();
            foreach (var order in orders.ToList())
            {
                if (order.Left <= 0 || jobs.Values.Any(j => j.Order == order)) { continue; }
                var plan = CraftPlanner.Make(order.Prefab.Identifier, WorldFor(pass, order.Prefab.Identifier, null));
                if (!plan.Ok) { continue; }
                var step = plan.Steps[0];
                var recipe = (FabricationRecipe)step.Recipe.Tag;
                var fab = IdleFor(free, recipe, pass);
                if (fab == null) { continue; }
                var job = new StockJob { Key = CraftKey(fab), Task = HomeTask.Craft, Fab = fab, Recipe = recipe, Order = order, Final = step.Item == order.Prefab.Identifier };
                if (OfferCraft(job, HomeValue.OfRequest(false), () => orders.Contains(order) && order.Left > 0)) { free.Remove(fab); }
            }
        }

        /// <summary>
        /// The first of these idle machines some bot at home can run the recipe at (null: none). One that is only kept from it by the finished
        /// things in its output (a box of turret ammunition waits there for a place, 2.26.0) is wanted: Fabrication's clearing takes
        /// them out, and a later look finds it free. Before, "all busy, when one is free" was said of a machine that stood still.
        /// </summary>
        private static Fabricator IdleFor(List<Fabricator> free, FabricationRecipe recipe, Pass pass)
        {
            Fabricator blocked = null;
            foreach (var f in free)
            {
                bool full = Fabrication.OutputBlocked(f, recipe);
                if ((full && blocked != null) || !pass.Crafters.Any(b => CanMake(f, recipe, b))) { continue; }
                if (!full) { return f; }
                blocked = f;
            }
            if (blocked != null) { Fabrication.Want(blocked); }
            return null;
        }

        /// <summary>Once a second: an order whose player is gone (dead, removed, left) or that is older than 15 minutes is dropped, and so is a finished one.</summary>
        private static void FollowOrders(double now)
        {
            foreach (var order in orders.ToList())
            {
                var p = order.Player;
                bool gone = p == null || p.Removed || p.IsDead || !Character.CharacterList.Contains(p);
                if (!gone && order.Left > 0 && now - order.At < OrderLife) { continue; }
                orders.Remove(order);
                if (order.Left > 0) { Note($"{p?.Name ?? "玩家"} 要的 {order.Prefab.Name} 還有 {order.Left} 次沒做（{(gone ? "人不在了" : "等太久")}），取消"); }
            }
        }
    }
}
