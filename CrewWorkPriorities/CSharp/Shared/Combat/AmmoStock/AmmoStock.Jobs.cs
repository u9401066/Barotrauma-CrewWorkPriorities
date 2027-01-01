using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What to do about it: top up, swap, merge, make, shelve, scrap.</summary>
    internal static partial class AmmoStock
    {
        /// <summary>A loaded box well below full and a leftover of the same kind: the leftover goes into it.</summary>
        private static bool TopUp(Submarine mainSub, double now)
        {
            foreach (var kind in kinds.OrderBy(k => k.LoadedShare / Math.Max(k.Slots, 1)))
            {
                foreach (var target in kind.Loaded.Where(b => Combinable(b) && b.ConditionPercentage <= 100f - TopUpGap && !Cooling(b) && !Cooling(b.Container) && !Swapping(b.Container) && !TurretAmmo.HeldForRun(b.Container) && !PreciousRounds.Kept(b)).OrderBy(b => b.ConditionPercentage))
                {
                    var source = kind.Stored.Where(b => b.Prefab == target.Prefab && !b.IsFullCondition && Free(b)).OrderBy(b => b.ConditionPercentage).FirstOrDefault();
                    if (source == null) { continue; }
                    if (StartMerge(mainSub, source, target, $"補滿{kind.Name}裝填中的 {target.Name}（{target.ConditionPercentage:0}% ← 殘彈 {source.ConditionPercentage:0}%）", now,
                        $"把殘彈併進{kind.Name}裝填中的彈藥箱。")) { return true; }
                }
            }
            return false;
        }

        /// <summary>An empty loader slot or a spent box (below lowammo %), and a full spare that fits.</summary>
        private static bool Swap(Submarine mainSub, double now)
        {
            foreach (var kind in kinds)
            {
                foreach (var loader in kind.Loaders)
                {
                    if (loader.Item.Removed || loader.Item.Condition <= 0f || Cooling(loader.Item) || TurretAmmo.HeldForRun(loader.Item)) { continue; }
                    for (int i = 0; i < loader.Capacity; i++)
                    {
                        var current = loader.Inventory.GetItemAt(i);
                        if (current != null && current.ConditionPercentage >= Gunnery.Settings.LowAmmo) { continue; }
                        int slot = i;
                        var fresh = kind.Stored
                            .Where(b => b.ConditionPercentage >= FreshShare && Fetchable(b) && !PreciousRounds.Kept(loader, b) && (current == null ? loader.CanBeContained(b, slot) : loader.CanBeContained(b)))
                            .OrderByDescending(b => current != null && b.Prefab == current.Prefab)
                            .ThenByDescending(b => kind.Stored.Count(o => o.Prefab == b.Prefab))
                            .ThenByDescending(b => b.ConditionPercentage)
                            .FirstOrDefault();
                        if (fresh == null) { continue; }
                        var bot = PickBot(mainSub, fresh);
                        if (bot == null) { return false; }
                        string what = current == null
                            ? $"把 {fresh.Name} 裝進{kind.Name}的空格"
                            : $"把{kind.Name}裡剩 {current.ConditionPercentage:0}% 的 {current.Name} 換成 {fresh.ConditionPercentage:0}% 的";
                        var spent = current;
                        var objective = new AIObjectiveStockMove(bot, ManagerOf(bot), fresh, loader)
                        {
                            RemoveExisting = spent == null ? null : (Func<Item, bool>)(it => it == spent)
                        };
                        Start(bot, objective, what, loader.Item, now, say: current == null ? $"幫{kind.Name}裝一箱彈藥。" : $"幫{kind.Name}換一箱滿的彈藥。");
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Two leftovers of the same kind of box on the shelves (or lying around): the smaller goes into the bigger.</summary>
        private static bool Merge(Submarine mainSub, double now)
        {
            var groups = kinds.SelectMany(k => k.Stored).Distinct()
                .Where(b => Combinable(b) && !b.IsFullCondition && Free(b))
                .GroupBy(b => b.Prefab);
            foreach (var group in groups)
            {
                var list = group.OrderBy(b => b.ConditionPercentage).ToList();
                if (list.Count < 2) { continue; }
                var source = list[0];
                var target = list[list.Count - 1];
                if (StartMerge(mainSub, source, target, $"合併殘彈：{source.Name} {source.ConditionPercentage:0}% 倒進 {target.ConditionPercentage:0}% 那箱（同種 {list.Count} 箱沒滿）", now,
                    $"把沒用完的{source.Name}合併起來。")) { return true; }
            }
            return false;
        }

        private static bool StartMerge(Submarine mainSub, Item source, Item target, string what, double now, string say)
        {
            var bot = PickBot(mainSub, source);
            if (bot == null || !Free(source, bot) || Armory.IsLocked(target, bot)) { return false; }
            var objective = new AIObjectiveMergeAmmo(bot, ManagerOf(bot), source, target);
            Start(bot, objective, what, source, now, say: say, done: () =>
                Log($"[CWP 彈藥庫存] {bot.Name}：{target.Name} 補了 {objective.Moved:0}%（現在 {target.ConditionPercentage:0}%），" +
                    $"{(source.Removed || source.Condition <= 0f ? "殘彈箱空了（之後拿去回收）" : $"殘彈箱還剩 {source.ConditionPercentage:0}%")}", Color.LightGreen));
            if (!probing) { job.Feeds = true; }
            return true;
        }

        /// <summary>
        /// A box we made (or someone left) in a fabricator's output: to where storage puts it (<see cref="Storage.HomeFor"/>,
        /// 2.20.7: the turret ammo's main cabinet or shelf, the one answer every put-away path asks). 2.26.0 (play 12-23): with no
        /// place for it, it stays in the machine until there is one (it lay on the floor for four minutes, and the job said "done"). The
        /// output has one slot: when a job wants the machine meanwhile (a stock craft or a player's order too), Fabrication's clearing takes
        /// the box out (Fabrication.Want).
        /// </summary>
        private static bool CollectMade(Submarine mainSub, double now)
        {
            foreach (var fab in Fabrication.Fabricators())
            {
                var output = fab.OutputContainer?.Inventory;
                if (output == null || output.Locked) { continue; }
                foreach (var item in output.AllItems.ToList())
                {
                    if (!IsBox(item) || item.Condition <= 0f || !Free(item, fromFabricator: true)) { continue; }
                    if (!made.Contains(item) && !Settled(item, now)) { continue; }
                    var bot = PickBot(mainSub, item);
                    if (bot == null) { return false; }
                    var home = Storage.HomeFor(item, bot);
                    if (home == null)
                    {
                        if (waiting.Add(item)) { Log($"[CWP 彈藥庫存] {item.Name} 先留在{fab.Item.Name}裡（{Storage.HomeReason(item)}）", Color.LightBlue); }
                        continue;
                    }
                    string where = $"{home.Item.Name} @ {Storage.HullName(home.Item.CurrentHull)}";
                    Start(bot, new AIObjectiveStockMove(bot, ManagerOf(bot), item, home), $"從{fab.Item.Name}取出 {item.Name} 收進 {where}", item, now,
                        say: $"把{fab.Item.Name}做好的{item.Name}收好。");
                    if (!probing) { job.Feeds = true; }
                    return true;
                }
            }
            return false;
        }

        /// <summary>The boxes that wait in their machine for a place, as told in the log (once each); out of it, forgotten (Survey).</summary>
        private static HashSet<Item> waiting => Mine.waiting;

        /// <summary>
        /// The kind furthest below its reserve gets a box: the recycle recipe (an empty box) first, a new box from
        /// materials only with make="auto" and no empty box to use. 2.26.0: none while one of its boxes waits for a place.
        /// </summary>
        private static bool Make(Submarine mainSub, double now)
        {
            if (running != null || now < nextMake) { return false; }
            var needy = kinds.Where(k => k.StoredShare + 0.5f <= k.Target && !AwaitsPlace(k)).OrderBy(k => k.StoredShare / Math.Max(k.Target, 0.01f)).ToList();
            if (needy.Count == 0) { return false; }
            var bot = PickBot(mainSub, null, crafter: true);
            if (bot == null) { return false; }
            double retry = nextMake;
            nextMake = now + MakeRetry;
            var fabs = Fabrication.Fabricators();
            if (fabs.Count == 0)
            {
                foreach (var kind in needy) { kind.Missing = "船上沒有加工台"; }
                return false;
            }
            foreach (var kind in needy)
            {
                var plan = PlanBox(kind, bot, fabs, out string missing);
                // While looking, the first bot's reason stands for all who can't.
                if (plan != null || !probing || keeperCant.Count == 0) { kind.Missing = missing; }
                if (plan == null) { continue; }
                // Only looked (AmmoStock.Keeper.cs): the grant that follows makes it.
                if (probing) { nextMake = retry; }
                var (fab, recipe, items) = plan.Value;
                bool recycle = IsRecycle(recipe);
                var manager = ManagerOf(bot);
                var objective = new AIObjectiveFabricate(bot, manager, fab, recipe, items);
                string what = $"{(recycle ? "回收空彈藥箱做成" : "用材料做新的")} {recipe.TargetItem.Name.Value}（{kind.Name} 備用 {kind.StoredShare:0.#}/{kind.Target:0.#} 箱，材料：{string.Join("、", items.Select(i => i.Name))}）";
                string makeLine = recycle
                    ? $"我去{objective.Fabricator.Item.Name}把空彈藥箱回收做成{recipe.TargetItem.Name.Value}。"
                    : $"我去{objective.Fabricator.Item.Name}做新的{recipe.TargetItem.Name.Value}（{kind.Name}備用不夠）。";
                Start(bot, objective, what, items.FirstOrDefault(IsBox), now, say: makeLine, talk: Talk.Report, done: () =>
                {
                    running = new Running
                    {
                        Fab = objective.Fabricator,
                        Recipe = objective.Recipe,
                        Bot = bot,
                        Since = now,
                        Before = new HashSet<Item>(objective.Fabricator.OutputContainer?.Inventory.AllItems ?? Enumerable.Empty<Item>())
                    };
                    Log($"[CWP 彈藥庫存] {bot.Name}：{objective.Fabricator.Item.Name} 開始做 {objective.Recipe.TargetItem.Name.Value}（約 {objective.Fabricator.GetRequiredTime(objective.Recipe, bot):0} 秒）", Color.LightGreen);
                }, fail: () => objective.Failure);
                if (!probing) { job.For = kind; }
                return true;
            }
            return false;
        }

        /// <summary>
        /// The recycle recipe takes a spent box: a recycle requirement of the shape every mod uses (<see cref="Empties.IsRecycleRequirement"/>:
        /// not used up, condition at most 10 %) that takes an ammo box.
        /// </summary>
        private static bool IsRecycle(FabricationRecipe recipe) =>
            recipe.RequiredItems.Any(r => Empties.IsRecycleRequirement(r) && r.ItemPrefabs.Any(p => p.Tags.Contains(AmmoBoxTag)));

        private static (Fabricator, FabricationRecipe, List<Item>)? PlanBox(Kind kind, Character bot, List<Fabricator> fabs, out string missing)
        {
            missing = null;
            // The kinds of box this loader takes that can be made: the one we use most first, special ones (recipe needed) last.
            var prefabs = ItemPrefab.Prefabs
                .Where(p => p.Tags.Contains(AmmoBoxTag) && kind.Takes(p) && p.FabricationRecipes.Count > 0 && !PreciousRounds.Saved(kind.Loaders[0], p))
                .OrderByDescending(p => kind.Stored.Count(b => b.Prefab == p) + kind.Loaded.Count(b => b.Prefab == p))
                .ThenBy(p => p.FabricationRecipes.Values.Any(r => r.RequiresRecipe) ? 1 : 0)
                .ToList();
            if (prefabs.Count == 0)
            {
                missing = "沒有可製造的彈藥箱";
                return null;
            }
            var recipes = prefabs.SelectMany(p => p.FabricationRecipes.Values).Where(r => r.RequiredMoney <= 0 && !r.HideForNonTraitors).ToList();
            var wanted = new HashSet<ItemPrefab>(recipes.SelectMany(r => r.RequiredItems).SelectMany(r => r.ItemPrefabs));
            // Boxes with ammo left are never recycled (merge them instead); the rest as the calyxanide crafting takes them, but nothing a player
            // has his hand on (2.26.0: the parts just put into his machine).
            var pool = Fabrication.Pool(bot, wanted).Where(i => (!IsBox(i) || i.Condition <= 0f) && !Cooling(i) && TakeGate.Judge(i) == PlayerFirstVerdict.Free).ToList();
            string firstMissing = null;
            bool anyFab = false;
            // Pass 1: recycle an empty box. Pass 2 (make="auto"): a new box from materials.
            foreach (bool recycle in Settings.Make == "auto" ? new[] { true, false } : new[] { true })
            {
                if (!recycle && empties.Any(e => Free(e, bot))) { break; }
                foreach (var recipe in recipes.Where(r => IsRecycle(r) == recycle))
                {
                    var fab = Fabrication.FabricatorFor(fabs, recipe, bot);
                    if (fab == null) { continue; }
                    anyFab = true;
                    var lacking = Fabrication.Gather(recipe, pool, new HashSet<Item>(), out var items);
                    if (lacking.Count == 0) { return (fab, recipe, items); }
                    firstMissing ??= $"{(recycle ? "回收" : "新做")} {recipe.TargetItem.Name.Value} 缺 {string.Join("、", lacking.Select(Describe))}";
                }
            }
            // 2.26.0: a machine that is only busy, or that somebody stands at, is no missing blueprint: the player hears this in the departure check.
            string occupied = anyFab ? null : recipes.Where(r => Fabrication.Makers(fabs, r, bot).Count > 0).Select(r => Fabrication.WhyNot(fabs, r, bot)).FirstOrDefault(w => w != null);
            missing = !anyFab ? occupied ?? "加工台不能做（或缺藍圖）" : firstMissing ?? "缺材料";
            return null;
        }

        private static string Describe(FabricationRecipe.RequiredItem req)
        {
            if (Empties.IsRecycleRequirement(req) && req.ItemPrefabs.Any(p => p.Tags.Contains(AmmoBoxTag))) { return "空彈藥箱"; }
            string name = req.FirstMatchingPrefab?.Name.Value ?? req.ItemPrefabs.FirstOrDefault()?.Name.Value ?? "?";
            return req.Amount > 1 ? $"{name}×{req.Amount}" : name;
        }

        /// <summary>
        /// A box lying on the floor (a spent one swapped out of a loader, an empty one): onto an ammo shelf. Boxes with
        /// ammo left first (wherever there's room); empty ones only while a slot stays free for a live box.
        /// </summary>
        private static bool ShelveEmpty(Submarine mainSub, double now)
        {
            var live = kinds.SelectMany(k => k.Stored).Distinct().Where(b => b.ParentInventory == null && Free(b) && Settled(b, now));
            var dead = empties.Where(e => e.ParentInventory == null && Free(e) && Settled(e, now));
            var loose = live.Select(b => (Box: b, Empty: false)).Concat(dead.Select(b => (Box: b, Empty: true))).ToList();
            if (loose.Count == 0) { return false; }
            var shelves = Item.ItemList
                .Where(i => !i.Removed && i.HasTag(AmmoShelfTag) && WorldState.IsCrewSub(i.Submarine) && i.GetComponent<ItemContainer>() != null)
                .Select(i => i.GetComponent<ItemContainer>())
                .ToList();
            // Count only shelves an ammunition box can use, so an empty one cannot take the last legal slot.
            int free = shelves.Where(s => Storage.MayStoreOnCargo(s.Item, loose[0].Box))
                .Sum(s => Enumerable.Range(0, s.Capacity).Count(n => s.Inventory.GetItemAt(n) == null));
            foreach (var (box, empty) in loose)
            {
                if (free < (empty ? 2 : 1)) { continue; }
                var shelf = shelves.Where(s => s.Inventory.CanBePut(box) && !Cooling(s.Item) && HomeScope.MayStore(box, s.Item))
                    .OrderBy(s => Vector2.DistanceSquared(s.Item.WorldPosition, box.WorldPosition)).FirstOrDefault();
                if (shelf == null) { continue; }
                var bot = PickBot(mainSub, box);
                if (bot == null) { return false; }
                if (Armory.IsLocked(shelf.Item, bot)) { continue; }
                string what = empty
                    ? $"把地上的空彈藥箱 {box.Name} 放上{shelf.Item.Name}（等回收）"
                    : $"把地上的 {box.Name}（{box.ConditionPercentage:0}%）放上{shelf.Item.Name}";
                Start(bot, new AIObjectiveStockMove(bot, ManagerOf(bot), box, shelf), what, box, now,
                    say: empty ? $"把空彈藥箱放上{shelf.Item.Name}，等回收。" : $"把地上的{box.Name}放回{shelf.Item.Name}。");
                return true;
            }
            return false;
        }

        /// <summary>Some ammo shelf of ours has room for this box and may take it (not a station box: else the floor sweep puts it into a cabinet).</summary>
        internal static bool ShelfTakes(Item box) =>
            Item.ItemList.Any(i => !i.Removed && i.HasTag(AmmoShelfTag) && WorldState.IsCrewSub(i.Submarine) &&
                i.GetComponent<ItemContainer>() is ItemContainer c && c.Inventory.CanBePut(box) && HomeScope.MayStore(box, i));

        /// <summary>An empty supply crate lying around (no shelf takes it, it yields nothing): into the idle deconstructor.</summary>
        private static bool ScrapCrate(Submarine mainSub, double now)
        {
            var crate = Item.ItemList.FirstOrDefault(i =>
                !i.Removed && !HomeScope.Foreign(i) && i.HasTag(CrateTag) && i.HasTag(Tags.AllowCleanup) && i.ParentInventory == null &&
                i.OwnInventory != null && i.OwnInventory.IsEmpty() && WorldState.IsCrewSub(i.Submarine) && Free(i) &&
                i.GetComponent<Holdable>() is Holdable h && !h.IsAttached && Settled(i, now) &&
                !BulkHaul.KeepsCrate(i)); // 2.23.0 K4: the crate of a haul, or the last empty one at home
            if (crate == null) { return false; }
            var deconstructor = Item.ItemList
                .Where(i => !i.Removed && i.Condition > 0f && WorldState.IsCrewSub(i.Submarine) && !Cooling(i))
                .Select(i => i.GetComponent<Deconstructor>())
                .FirstOrDefault(d => d != null && !d.IsActive && d.HasPower && d.InputContainer?.Inventory.IsEmpty() == true && d.InputContainer.Inventory.CanBePut(crate));
            if (deconstructor == null) { return false; }
            var bot = PickBot(mainSub, crate);
            if (bot == null || Armory.IsLocked(deconstructor.Item, bot)) { return false; }
            var objective = new AIObjectiveStockMove(bot, ManagerOf(bot), crate, deconstructor.InputContainer)
            {
                Then = () =>
                {
                    // 2.22.2 (K4, ADDENDUM §11.3): through the item-removal ledger (it starts the machine for the bot as vanilla does).
                    ItemLedger.Deconstruct(deconstructor, bot, $"彈藥：拆掉空的 {crate.Name}");
                    return deconstructor.IsActive;
                }
            };
            Start(bot, objective, $"把空的 {crate.Name} 拿去{deconstructor.Item.Name}拆掉（沒有產出，只是清掉）", crate, now,
                say: $"把空的{crate.Name}拿去{deconstructor.Item.Name}拆掉。");
            return true;
        }
    }
}
