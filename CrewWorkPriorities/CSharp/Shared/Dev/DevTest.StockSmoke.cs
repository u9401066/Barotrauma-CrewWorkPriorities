// 2.22.1 P3: the live check's group "庫存目標" (LiveCheck). Smoke and edge checks on this round's real state, read-only, only
// failures print; each one compares the module's answer with the check's own walk of the items, never a copy of its rules.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "庫存目標" (2.22.1 母港自主, P3 stock targets).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// The group "庫存目標": the targets counted against a direct count, the life-critical reserve, a craft plan on loaded
        /// recipes, the decon bin designation; each P3 switch one line (stock, craft, deconbin), plus the take gate's playerMade wiring.
        /// </summary>
        private static void StockSmoke()
        {
            StockCountCheck();
            StockReserveCheck();
            StockCraftCheck();
            DeconBinCheck();
            MakesUsableCheck();
            Check("庫存目標：TakeGate.PlayerMade 接到製造的紀錄（玩家做的東西 playerhold 秒內不拿）",
                TakeGate.PlayerMade?.Method.Name == nameof(Fabrication.PlayerMade) && TakeGate.PlayerMade.Method.DeclaringType == typeof(Fabrication),
                $"現在接的是 {TakeGate.PlayerMade?.Method.DeclaringType?.Name}.{TakeGate.PlayerMade?.Method.Name}");
        }

        /// <summary>
        /// stock: at home with the station joined every target is counted (none away or off), and each sub target's have,
        /// counted through the index now, equals the check's own walk of every item.
        /// </summary>
        private static void StockCountCheck()
        {
            if (!Fixes.HomeStock.On)
            {
                Check("庫存目標 stock 關：沒有目標（2.22.0）", StockTargets.Rows.Count == 0, $"還有 {StockTargets.Rows.Count} 個");
                return;
            }
            if (HomeScope.Station == null || !HomeScope.Joined || StockTargets.Rows.Count == 0) { return; }
            Check("庫存目標 stock：每個目標都數了", StockTargets.Rows.Count == StockTargets.Settings.Targets.Count,
                $"數了 {StockTargets.Rows.Count}／設定 {StockTargets.Settings.Targets.Count}");
            foreach (var row in StockTargets.Rows.Where(r => r.Target.Side == HomeSide.Sub))
            {
                var t = row.Target;
                int walk = Item.ItemList.Count(i => StockTargets.SpotOf(t, i) == StockTargets.Spot.SubStocked);
                int index = StockTargets.HaveNow(t);
                Check($"庫存目標：{t.Label} 的數量（索引 {index}）＝逐一數（{walk}）", index == walk, $"上次數到 {row.Gap.Have}/{row.Gap.Want}");
            }
        }

        /// <summary>The life-critical reserve of a material never exceeds what there is of it (the check's own walk, any condition).</summary>
        private static void StockReserveCheck()
        {
            foreach (var id in StockTargets.Rows.Where(r => r.Plan?.Ok == true).SelectMany(r => r.Plan.Steps).Where(s => s.Recipe != null)
                .SelectMany(s => s.Recipe.Needs).SelectMany(n => n.Any).Distinct())
            {
                int reserved = StockTargets.Reserved(id.Value);
                if (reserved == 0) { continue; }
                int there = Item.ItemList.Count(i => !i.Removed && i.Prefab.Identifier == id);
                Check($"庫存目標：{StockTargets.Name(id)} 留給救命目標的 {reserved} 個不超過現有的 {there} 個", reserved <= there);
            }
        }

        /// <summary>
        /// craft: every open craft target whose product has a loaded fabricator recipe has a plan or says what it lacks; no craft
        /// job is on a resident's workstation or a fabricator a player has open.
        /// </summary>
        private static void StockCraftCheck()
        {
            if (!Fixes.HomeCraft.On) { return; }
            foreach (var row in StockTargets.Rows.Where(r => r.Target.Side == HomeSide.Sub && r.Target.Craft && r.Gap.Missing > 0))
            {
                if (!ItemPrefab.Prefabs.TryGet(row.Target.MakeId.ToIdentifier(), out var prefab) || !prefab.FabricationRecipes.Values.Any(r => r.RequiredMoney <= 0)) { continue; }
                Check($"庫存目標 craft：{row.Target.Label}（{prefab.Name}）有製作計畫，或說得出缺什麼", row.Plan?.Ok == true || row.Gap.Lack.Length > 0,
                    row.Plan == null ? "沒有計畫" : row.Gap.Lack);
            }
            foreach (var job in StockTargets.Jobs.Where(j => j.Task == HomeTask.Craft && j.Fab != null))
            {
                bool player = Character.CharacterList.Any(c => c.IsPlayer && !c.IsDead && (c.SelectedItem == job.Fab.Item || c.SelectedSecondaryItem == job.Fab.Item));
                Check($"庫存目標 craft：{job.Fab.Item.Name} 的工作不在居民的工作站上、玩家也沒開著（或在等他離開）",
                    !HomeScope.IsHarborMachine(job.Fab.Item) && (!player || job.Bot == null || job.Objective is AIObjectiveFabricate { Started: true }),
                    $"{(HomeScope.IsHarborMachine(job.Fab.Item) ? "是居民的工作站" : "玩家開著")}；{job.Bot?.Name ?? "還沒人接"}");
            }
        }

        /// <summary>
        /// craft (2.22.1 review): a target is never crafted with a recipe whose output it doesn't count. On the loaded prefabs:
        /// when every free fabricator recipe of the oxygen tank comes out under half full (vanilla's is empty), the planner
        /// says so; and a default craft target's make (the suit) does count.
        /// </summary>
        private static void MakesUsableCheck()
        {
            if (!ItemPrefab.Prefabs.TryGet("oxygentank".ToIdentifier(), out var tank) || !ItemPrefab.Prefabs.TryGet("divingsuit".ToIdentifier(), out _)) { return; }
            bool emptyOnly = tank.FabricationRecipes.Values.Where(r => r.RequiredMoney <= 0 && !r.HideForNonTraitors).All(r => r.OutCondition < 0.5f);
            var o2 = new StockTarget(StockKind.O2Tanks, "", HomeSide.Sub, TargetScale.Fixed, 0f, 1, true, true, "氧氣瓶");
            var suits = new StockTarget(StockKind.Suits, "", HomeSide.Sub, TargetScale.Fixed, 0f, 1, true, true, "潛水衣");
            Check("庫存目標 craft：做出來不算數的不排製作（原版氧氣瓶做出來是空的）", StockTargets.MakesUsable(o2) == !emptyOnly && StockTargets.MakesUsable(suits),
                $"氧氣瓶 {(emptyOnly ? "只做得出空瓶" : "做得出半瓶以上")}、判斷 {StockTargets.MakesUsable(o2)}；潛水衣 {StockTargets.MakesUsable(suits)}");
        }

        /// <summary>
        /// deconbin: every bin found is a tagged fixed container that may be one, and every tagged container at home (the check's
        /// own walk) is found; off, nothing is in a bin.
        /// </summary>
        private static void DeconBinCheck()
        {
            var tagged = Item.ItemList.Where(i => !i.Removed && i.HasTag(DeconBins.BinTag) && HomeScope.IsHome(i.Submarine) && i.GetComponent<Pickable>() == null).ToList();
            if (!Fixes.DeconBin.On)
            {
                Check("庫存目標 deconbin 關：沒有東西算在拆解箱裡", tagged.All(b => b.OwnInventory?.AllItems.All(i => !DeconBins.Holds(i)) != false));
                return;
            }
            var bins = DeconBins.Bins;
            if (bins.Count == 0 && tagged.Count == 0) { return; }
            Check("庫存目標 deconbin：拆解箱的標籤讀得回來", tagged.All(bins.Contains) && bins.All(b => b.HasTag(DeconBins.BinTag) && DeconBins.WhyNotBin(b) == null),
                $"標了 {tagged.Count}（{string.Join("、", tagged.Select(b => $"#{b.ID}"))}）；找到 {bins.Count}");
        }
    }
}
