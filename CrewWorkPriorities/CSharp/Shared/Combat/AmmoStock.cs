using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Turret ammo stock in peace (our main sub's turret loaders that take ammo boxes).
    /// Vanilla bots only refill a loader whose box is completely empty, and the combat runner swaps out boxes below
    /// lowammo %, so leftovers pile up on the shelves (a box at 20 % is never used again) and spent boxes lie on the
    /// floor (an empty box has no preferred container, vanilla cleanup never picks it up). Here one free bot at a time:
    /// tops up a loaded box from a leftover of the same kind (vanilla's "combine": the box in the loader gains what
    /// the leftover had), swaps a spent loaded box for a full one, merges leftovers on the shelves into full boxes,
    /// recycles empty boxes at the fabricator (the "recycle" recipe: an empty box plus a little material, far cheaper
    /// than a new box) while the spare stock is below the reserve, puts empty boxes lying around onto a shelf, and
    /// scraps empty supply crates at the deconstructor. Shortages are logged and radioed when docked at an outpost.
    /// </summary>
    internal static class AmmoStock
    {
        /// <summary>&lt;AmmoStock&gt;: turret ammo stock in peace (merge leftovers, top up, recycle empty boxes, report shortages).</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Merge = true;
            public static bool TopUp = true;
            /// <summary>"auto" (empty boxes first, new boxes from materials when none), "recycle" (empty boxes only), "off".</summary>
            public static string Make = "auto";
            /// <summary>Spare boxes kept per loader slot (full-box equivalents); making stops there.</summary>
            public static float Reserve = 1f;
            public static bool ScrapCrates = true;
            public static float Priority = 30f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Merge = r.Bool("merge", true);
                TopUp = r.Bool("topup", true);
                Make = r.Choice("make", "auto", "auto", "recycle", "off");
                Reserve = r.Float("reserve", 1f, 0f, 10f);
                ScrapCrates = r.Bool("scrapcrates", true);
                Priority = r.Priority("priority", 30f);
            }
        }

        private const double Interval = 6.0;
        private const double JobLimit = 240.0;
        private const double ItemCooldown = 300.0;
        private const double MakeRetry = 120.0;
        /// <summary>A loaded box at least this many % below full gets topped up from a leftover.</summary>
        private const float TopUpGap = 10f;
        /// <summary>A spare at least this full may replace a spent box in a loader.</summary>
        private const float FreshShare = 90f;
        /// <summary>Things lying around (an empty crate, a finished box in the fabricator) are left this long first.</summary>
        private const double LooseGrace = 30.0;
        private const double LedgerInterval = 120.0;
        private const double ShortNoteInterval = 600.0;
        private const double RunningLimit = 300.0;

        private static readonly Identifier AmmoBoxTag = "ammobox".ToIdentifier();
        private static readonly Identifier CrateTag = "crate".ToIdentifier();
        private static readonly Identifier AmmoShelfTag = "ammoboxcontainer".ToIdentifier();
        private static readonly Identifier AmmoSourceTag = "turretammosource".ToIdentifier();
        private static readonly Identifier LoadItems = "loaditems".ToIdentifier();
        private static readonly Identifier CleanupItems = "cleanupitems".ToIdentifier();
        private static readonly Identifier WeaponsSkill = "weapons".ToIdentifier();

        /// <summary>All loaders of one kind (same loader item) on our turrets, and the boxes they take.</summary>
        private sealed class Kind
        {
            public Identifier Key;
            public string Name;
            public ImmutableHashSet<Identifier> Containable;
            public readonly List<ItemContainer> Loaders = new List<ItemContainer>();
            public int Slots;
            /// <summary>Boxes in these loaders with something left.</summary>
            public readonly List<Item> Loaded = new List<Item>();
            /// <summary>Boxes with something left anywhere else aboard (shelves, floor, a bot's hands).</summary>
            public readonly List<Item> Stored = new List<Item>();
            public float LoadedShare, StoredShare;
            public int Partial;
            /// <summary>Why no box could be made last time (null: not tried or fine).</summary>
            public string Missing;

            public float Target => Settings.Reserve * Slots;
            public bool Takes(Item item) => item.HasIdentifierOrTags(Containable);
            public bool Takes(ItemPrefab prefab) => Containable.Contains(prefab.Identifier) || prefab.Tags.Any(Containable.Contains);
        }

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveManager Manager;
            public AIObjective Objective;
            public string What;
            public Item Item;
            public double Since;
            public Action Done;
        }

        private sealed class Running
        {
            public Fabricator Fab;
            public FabricationRecipe Recipe;
            public Character Bot;
            public double Since;
            /// <summary>What was in the output when the batch started.</summary>
            public HashSet<Item> Before;
        }

        /// <summary>Boxes our batches produced, still waiting in a fabricator: collected without the usual wait.</summary>
        private static readonly HashSet<Item> made = new HashSet<Item>();
        private static readonly List<Kind> kinds = new List<Kind>();
        private static readonly HashSet<Item> loaderItems = new HashSet<Item>();
        private static readonly List<Item> empties = new List<Item>();
        private static readonly Dictionary<Item, double> cooldown = new Dictionary<Item, double>();
        private static readonly Dictionary<Item, double> seen = new Dictionary<Item, double>();
        private static readonly Dictionary<Identifier, bool> takesBoxes = new Dictionary<Identifier, bool>();
        private static Job job;
        private static Running running;
        private static double nextUpdate, nextMake, lastLedgerAt, lastShortNote;
        private static string lastLedger;
        private static bool outpostNoted;

        public static void Reset()
        {
            ShortageText = null;
            kinds.Clear();
            loaderItems.Clear();
            empties.Clear();
            cooldown.Clear();
            seen.Clear();
            made.Clear();
            takesBoxes.Clear();
            job = null;
            running = null;
            nextUpdate = nextMake = lastLedgerAt = 0;
            lastShortNote = double.NegativeInfinity;
            lastLedger = null;
            outpostNoted = false;
        }

        /// <summary>Every <see cref="Interval"/> s from <see cref="Gunnery.Update"/>, after the turrets were surveyed.</summary>
        public static void Update(Submarine mainSub, List<Gunnery.Gun> guns, double now)
        {
            if (!Settings.Enabled || now < nextUpdate) { return; }
            nextUpdate = now + Interval;
            try
            {
                Survey(guns, now);
                SettleJob(now);
                WatchRunning(now);
                Ledger(now);
                Shortages(now);
                if (job != null || !WorldState.Holds(Cond.Peace) || WorldState.Boarded || DamageControl.Active) { return; }
                foreach (var item in cooldown.Where(p => now >= p.Value).Select(p => p.Key).ToList()) { cooldown.Remove(item); }
                // One job at a time, the most useful first.
                if (CollectMade(mainSub, now)) { return; }
                if (Settings.TopUp && (TopUp(mainSub, now) || Swap(mainSub, now))) { return; }
                if (Settings.Merge && Merge(mainSub, now)) { return; }
                if (Settings.Make != "off" && Make(mainSub, now)) { return; }
                if (ShelveEmpty(mainSub, now)) { return; }
                if (Settings.ScrapCrates) { ScrapCrate(mainSub, now); }
            }
            catch (Exception e) { Patches.Log("AmmoStock.Update", e); }
        }

        // ---------- survey ----------

        private static bool IsBox(Item item) => item.HasTag(AmmoBoxTag);
        private static bool Combinable(Item item) => item.GetComponent<Holdable>()?.CanBeCombined == true;
        /// <summary>In a turret loader: one of ours we track, or any other (a turret without periscope, a shuttle's).</summary>
        private static bool InLoader(Item item) => item.Container != null && (loaderItems.Contains(item.Container) || item.Container.HasTag(AmmoSourceTag));
        private static bool Cooling(Item item) => cooldown.ContainsKey(item);

        private static void Survey(List<Gunnery.Gun> guns, double now)
        {
            var missing = kinds.ToDictionary(k => k.Key, k => k.Missing);
            kinds.Clear();
            loaderItems.Clear();
            empties.Clear();
            foreach (var g in guns)
            {
                foreach (var loader in TurretAmmo.Loaders(g.Item))
                {
                    if (!loaderItems.Add(loader.Item)) { continue; }
                    var key = loader.Item.Prefab.Identifier;
                    var kind = kinds.FirstOrDefault(k => k.Key == key);
                    if (kind == null)
                    {
                        kind = new Kind { Key = key, Name = g.Item.Name, Containable = loader.ContainableItemIdentifiers };
                        // Only loaders for ammo boxes (not railgun shells, depth charges).
                        if (!takesBoxes.TryGetValue(key, out bool boxes))
                        {
                            var probe = kind;
                            takesBoxes[key] = boxes = ItemPrefab.Prefabs.Any(p => p.Tags.Contains(AmmoBoxTag) && probe.Takes(p));
                        }
                        if (!boxes) { continue; }
                        kind.Missing = missing.TryGetValue(key, out var m) ? m : null;
                        kinds.Add(kind);
                    }
                    kind.Loaders.Add(loader);
                    kind.Slots += loader.Capacity;
                }
            }
            foreach (var item in Item.ItemList)
            {
                // Cargo-mission ammo is delivered, not used: not counted, merged or loaded.
                if (item.Removed || item.Illegitimate || !IsBox(item)) { continue; }
                var root = item.GetRootInventoryOwner();
                // In a player's or a stranger's hands: not ours to count or move.
                if (root is Character holder && (!holder.IsBot || holder.IsDead || !holder.IsOnPlayerTeam)) { continue; }
                if (!WorldState.IsCrewSub(item.Submarine ?? root?.Submarine)) { continue; }
                bool loaded = InLoader(item);
                if (item.Condition <= 0f)
                {
                    if (!loaded) { empties.Add(item); }
                    continue;
                }
                foreach (var kind in kinds)
                {
                    if (!kind.Takes(item)) { continue; }
                    // In a loader of a turret we don't track: neither ours to count as loaded nor a spare to take.
                    if (loaded)
                    {
                        if (kind.Loaders.Any(l => l.Item == item.Container)) { kind.Loaded.Add(item); }
                    }
                    else { kind.Stored.Add(item); }
                }
            }
            foreach (var kind in kinds)
            {
                kind.LoadedShare = kind.Loaded.Sum(b => Math.Min(b.ConditionPercentage, 100f)) / 100f;
                kind.StoredShare = kind.Stored.Sum(b => Math.Min(b.ConditionPercentage, 100f)) / 100f;
                kind.Partial = kind.Stored.Count(b => !b.IsFullCondition);
            }
            foreach (var item in seen.Keys.Where(i => i.Removed).ToList()) { seen.Remove(item); }
            made.RemoveWhere(i => i.Removed || !Husks.InFabricator(i));
        }

        /// <summary>
        /// A box the bots may take: not cooling down from a failed job, not in someone's hands, not locked away, not
        /// marked for deconstruction, not in a fabricator (unless <paramref name="fromFabricator"/>).
        /// </summary>
        private static bool Free(Item item, Character bot = null, bool fromFabricator = false)
        {
            if (item.Removed || Cooling(item) || (item.Container != null && Cooling(item.Container)) || Item.DeconstructItems.Contains(item)) { return false; }
            if (!fromFabricator && Husks.InFabricator(item)) { return false; }
            var root = item.GetRootInventoryOwner();
            if (root is Character holder && holder != bot) { return false; }
            return bot == null || !Armory.IsLocked(item, bot);
        }

        /// <summary>Lying around since at least <see cref="LooseGrace"/> s.</summary>
        private static bool Settled(Item item, double now)
        {
            if (!seen.TryGetValue(item, out double since))
            {
                seen[item] = now;
                return false;
            }
            return now - since >= LooseGrace;
        }

        // ---------- jobs ----------

        /// <summary>A loaded box well below full and a leftover of the same kind: the leftover goes into it.</summary>
        private static bool TopUp(Submarine mainSub, double now)
        {
            foreach (var kind in kinds.OrderBy(k => k.LoadedShare / Math.Max(k.Slots, 1)))
            {
                foreach (var target in kind.Loaded.Where(b => Combinable(b) && b.ConditionPercentage <= 100f - TopUpGap && !Cooling(b) && !Cooling(b.Container)).OrderBy(b => b.ConditionPercentage))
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
                    if (loader.Item.Removed || loader.Item.Condition <= 0f || Cooling(loader.Item)) { continue; }
                    for (int i = 0; i < loader.Capacity; i++)
                    {
                        var current = loader.Inventory.GetItemAt(i);
                        if (current != null && current.ConditionPercentage >= Gunnery.Settings.LowAmmo) { continue; }
                        int slot = i;
                        var fresh = kind.Stored
                            .Where(b => b.ConditionPercentage >= FreshShare && Free(b) && (current == null ? loader.CanBeContained(b, slot) : loader.CanBeContained(b)))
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
            return true;
        }

        /// <summary>A box we made (or someone left) in a fabricator's output: onto a shelf.</summary>
        private static bool CollectMade(Submarine mainSub, double now)
        {
            foreach (var fab in Husks.Fabricators())
            {
                var output = fab.OutputContainer?.Inventory;
                if (output == null || output.Locked) { continue; }
                foreach (var item in output.AllItems.ToList())
                {
                    if (!IsBox(item) || item.Condition <= 0f || !Free(item, fromFabricator: true)) { continue; }
                    if (!made.Contains(item) && !Settled(item, now)) { continue; }
                    var bot = PickBot(mainSub, item);
                    if (bot == null) { return false; }
                    Start(bot, new AIObjectiveStockMove(bot, ManagerOf(bot), item, null), $"從{fab.Item.Name}取出 {item.Name} 放上彈藥架", item, now,
                        say: $"把{fab.Item.Name}做好的{item.Name}放上彈藥架。");
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The kind furthest below its reserve gets a box: the recycle recipe (an empty box) first, a new box from
        /// materials only with make="auto" and no empty box to use.
        /// </summary>
        private static bool Make(Submarine mainSub, double now)
        {
            if (running != null || now < nextMake) { return false; }
            var needy = kinds.Where(k => k.StoredShare + 0.5f <= k.Target).OrderBy(k => k.StoredShare / Math.Max(k.Target, 0.01f)).ToList();
            if (needy.Count == 0) { return false; }
            var bot = PickBot(mainSub, null, crafter: true);
            if (bot == null) { return false; }
            nextMake = now + MakeRetry;
            var fabs = Husks.Fabricators();
            if (fabs.Count == 0)
            {
                foreach (var kind in needy) { kind.Missing = "船上沒有加工台"; }
                return false;
            }
            foreach (var kind in needy)
            {
                var plan = PlanBox(kind, bot, fabs, out string missing);
                kind.Missing = missing;
                if (plan == null) { continue; }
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
                return true;
            }
            return false;
        }

        /// <summary>The recycle recipe takes a spent box (condition at most 10 %, not used up).</summary>
        private static bool IsRecycle(FabricationRecipe recipe) =>
            recipe.RequiredItems.Any(r => !r.UseCondition && r.MaxCondition <= 0.1f && r.ItemPrefabs.Any(p => p.Tags.Contains(AmmoBoxTag)));

        private static (Fabricator, FabricationRecipe, List<Item>)? PlanBox(Kind kind, Character bot, List<Fabricator> fabs, out string missing)
        {
            missing = null;
            // The kinds of box this loader takes that can be made: the one we use most first, special ones (recipe needed) last.
            var prefabs = ItemPrefab.Prefabs
                .Where(p => p.Tags.Contains(AmmoBoxTag) && kind.Takes(p) && p.FabricationRecipes.Count > 0)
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
            // Boxes with ammo left are never recycled (merge them instead); the rest as the calyxanide crafting takes them.
            var pool = Husks.Pool(bot, wanted).Where(i => (!IsBox(i) || i.Condition <= 0f) && !Cooling(i)).ToList();
            string firstMissing = null;
            bool anyFab = false;
            // Pass 1: recycle an empty box. Pass 2 (make="auto"): a new box from materials.
            foreach (bool recycle in Settings.Make == "auto" ? new[] { true, false } : new[] { true })
            {
                if (!recycle && empties.Any(e => Free(e, bot))) { break; }
                foreach (var recipe in recipes.Where(r => IsRecycle(r) == recycle))
                {
                    var fab = Husks.FabricatorFor(fabs, recipe, bot);
                    if (fab == null) { continue; }
                    anyFab = true;
                    var lacking = Husks.Gather(recipe, pool, new HashSet<Item>(), out var items);
                    if (lacking.Count == 0) { return (fab, recipe, items); }
                    firstMissing ??= $"{(recycle ? "回收" : "新做")} {recipe.TargetItem.Name.Value} 缺 {string.Join("、", lacking.Select(Describe))}";
                }
            }
            missing = !anyFab ? "加工台不能做（或缺藍圖）" : firstMissing ?? "缺材料";
            return null;
        }

        private static string Describe(FabricationRecipe.RequiredItem req)
        {
            if (!req.UseCondition && req.MaxCondition <= 0.1f && req.ItemPrefabs.Any(p => p.Tags.Contains(AmmoBoxTag))) { return "空彈藥箱"; }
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
            int free = shelves.Sum(s => Enumerable.Range(0, s.Capacity).Count(n => s.Inventory.GetItemAt(n) == null));
            foreach (var (box, empty) in loose)
            {
                if (free < (empty ? 2 : 1)) { continue; }
                var shelf = shelves.Where(s => s.Inventory.CanBePut(box) && !Cooling(s.Item))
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

        /// <summary>Some ammo shelf of ours has room for this box (else the floor sweep puts it into a cabinet).</summary>
        internal static bool ShelfTakes(Item box) =>
            Item.ItemList.Any(i => !i.Removed && i.HasTag(AmmoShelfTag) && WorldState.IsCrewSub(i.Submarine) &&
                i.GetComponent<ItemContainer>() is ItemContainer c && c.Inventory.CanBePut(box));

        /// <summary>An empty supply crate lying around (no shelf takes it, it yields nothing): into the idle deconstructor.</summary>
        private static bool ScrapCrate(Submarine mainSub, double now)
        {
            var crate = Item.ItemList.FirstOrDefault(i =>
                !i.Removed && !i.Illegitimate && i.HasTag(CrateTag) && i.HasTag(Tags.AllowCleanup) && i.ParentInventory == null &&
                i.OwnInventory != null && i.OwnInventory.IsEmpty() && WorldState.IsCrewSub(i.Submarine) && Free(i) &&
                i.GetComponent<Holdable>() is Holdable h && !h.IsAttached && Settled(i, now));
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
                    deconstructor.SetActive(true, bot, createNetworkEvent: true);
                    return deconstructor.IsActive;
                }
            };
            Start(bot, objective, $"把空的 {crate.Name} 拿去{deconstructor.Item.Name}拆掉（沒有產出，只是清掉）", crate, now,
                say: $"把空的{crate.Name}拿去{deconstructor.Item.Name}拆掉。");
            return true;
        }

        // ---------- bookkeeping ----------

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        private static void Start(Character bot, AIObjective objective, string what, Item item, double now, Action done = null, Func<string> fail = null,
            string say = null, Talk talk = Talk.Chatter)
        {
            var manager = ManagerOf(bot);
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Stock, what.Length > 24 ? what.Substring(0, 24) : what, Settings.Priority, Cond.Peace));
            job = new Job { Bot = bot, Manager = manager, Objective = objective, What = what, Item = item, Since = now, Done = done };
            failReason = fail;
            Log($"[CWP 彈藥庫存] {bot.Name}：{what}", Color.LightBlue);
            if (say != null && manager?.Objectives.Contains(objective) == true) { Speech.Say(bot, talk, Topic.AmmoStock, say, $"cwpstock{talk}", 60f); }
        }

        private static Func<string> failReason;

        private static void SettleJob(double now)
        {
            if (job == null) { return; }
            var o = job.Objective;
            bool alive = !job.Bot.Removed && !job.Bot.IsDead;
            bool present = job.Manager.Objectives.Contains(o);
            if (alive && present && !o.IsCompleted && !o.Abandon && now - job.Since < JobLimit) { return; }
            if (present && !o.IsCompleted) { job.Manager.Objectives.Remove(o); }
            if (o.IsCompleted)
            {
                if (job.Done != null) { job.Done(); }
                else { Log($"[CWP 彈藥庫存] {job.Bot.Name}：完成（{job.What}）", Color.LightGreen); }
            }
            else
            {
                string why = (o as AIObjectiveStockMove)?.Failure ?? (o as AIObjectiveMergeAmmo)?.Failure ?? failReason?.Invoke();
                bool interrupted = why == null && (!WorldState.Holds(Cond.Peace) || DamageControl.Active || !alive || !present);
                // Cool down what the trip failed on (the box, the loader or shelf it couldn't reach); a skipped merge, nothing.
                var key = o switch
                {
                    AIObjectiveStockMove m when m.Failure != null => m.FailedOn,
                    AIObjectiveMergeAmmo g when g.Failure != null => g.FailedOn,
                    _ => job.Item
                };
                if (!interrupted && key != null) { cooldown[key] = now + ItemCooldown; }
                Log($"[CWP 彈藥庫存] {job.Bot.Name}：沒完成（{job.What}）：{why ?? (interrupted ? "被戰鬥或更急的事打斷" : now - job.Since >= JobLimit ? "太久沒完成" : "放棄")}", Color.Orange);
            }
            job = null;
            failReason = null;
        }

        private static void WatchRunning(double now)
        {
            if (running == null) { return; }
            var fab = running.Fab;
            if (!fab.Item.Removed && fab.fabricatedItem == running.Recipe && now - running.Since < RunningLimit) { return; }
            var target = running.Recipe.TargetItem;
            // Only boxes that weren't in the output when the batch started are ours.
            var fresh = fab.Item.Removed || fab.OutputContainer == null
                ? new List<Item>()
                : fab.OutputContainer.Inventory.AllItems.Where(i => i.Prefab == target && !running.Before.Contains(i)).ToList();
            made.UnionWith(fresh);
            Log(fresh.Count > 0 ? $"[CWP 彈藥庫存] {fab.Item.Name} 做好了 {target.Name.Value}" : $"[CWP 彈藥庫存] {fab.Item.Name} 做 {target.Name.Value} 中斷了",
                fresh.Count > 0 ? Color.LightGreen : Color.Orange);
            if (fresh.Count > 0) { Speech.Say(running.Bot, Talk.Chatter, Topic.AmmoStock, $"{target.Name.Value}做好了，在{fab.Item.Name}。", "cwpammomade", 60f); }
            running = null;
        }

        /// <summary>
        /// A free hand in peace: idle or on something ranked below the stock work, no order, not on watch, no other
        /// CWP fetch going. Crew whose profile loads or cleans up first, then the nearest; the crafter by weapons skill.
        /// </summary>
        private static Character PickBot(Submarine mainSub, Item near, bool crafter = false)
        {
            Character best = null;
            float bestScore = float.MinValue;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !WorldState.IsInside(c, mainSub)) { continue; }
                if (c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                if (Escort.HasActiveOrders(manager) || Gunnery.IsGunner(c) || FireFighting.IsAssigned(c) || BuddyAid.IsHelping(c) ||
                    SelfRescue.IsBreaching(c) || OutsideRescue.IsRescuer(c))
                {
                    continue;
                }
                if (Managed.Active(manager, out _) != null) { continue; }
                var current = manager.CurrentObjective;
                if (current != null && current is not AIObjectiveIdle && current.Priority >= Settings.Priority) { continue; }
                var profile = Config.GetProfile(c);
                float score = (profile != null && profile.Tasks.Any(t => t.Order == LoadItems || t.Order == CleanupItems) ? 15f : 0f)
                    - (near == null ? 0f : Math.Min(Distance(c, near) / 100f, 25f))
                    - (WorldState.IsCaregiver(c) ? 20f : 0f)
                    + (crafter ? 0.3f * c.GetSkillLevel(WeaponsSkill) : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        private static float Distance(Character bot, Item target) =>
            Math.Abs(bot.WorldPosition.X - target.WorldPosition.X) + Math.Abs(bot.WorldPosition.Y - target.WorldPosition.Y) * 2f;

        // ---------- reports ----------

        private static string KindText(Kind k)
        {
            string partial = k.Partial > 1 ? $"，其中 {k.Partial} 箱沒滿" : "";
            return $"{k.Name} 裝填 {k.LoadedShare:0.#}/{k.Slots}｜備用 {k.StoredShare:0.#} 箱（目標 {k.Target:0.#}{partial}）";
        }

        /// <summary>The stock in the console when it changes (at most every <see cref="LedgerInterval"/> s).</summary>
        private static void Ledger(double now)
        {
            if (kinds.Count == 0 || now - lastLedgerAt < LedgerInterval) { return; }
            string text = $"{string.Join("；", kinds.Select(KindText))}｜空箱 {empties.Count}";
            if (text == lastLedger) { return; }
            lastLedger = text;
            lastLedgerAt = now;
            Log($"[CWP 彈藥庫存] {text}", Color.LightBlue);
        }

        /// <summary>The current turret ammo shortages (null when none), for the readiness check.</summary>
        internal static string ShortageText { get; private set; }

        /// <summary>
        /// Kinds below their reserve that can't be made right now; radioed once per stay at an outpost (unless the
        /// readiness check is on: it says them together with everything else).
        /// </summary>
        private static void Shortages(double now)
        {
            var shorts = kinds.Where(k => k.StoredShare + 0.5f <= k.Target && k.Missing != null).ToList();
            bool atOutpost = WorldState.Holds(Cond.Outpost);
            if (!atOutpost) { outpostNoted = false; }
            if (shorts.Count == 0)
            {
                ShortageText = null;
                return;
            }
            string text = string.Join("；", shorts.Select(k => $"{k.Name} 備用只剩 {k.StoredShare:0.#} 箱（目標 {k.Target:0.#}，{k.Missing}）"));
            ShortageText = text;
            if (now - lastShortNote >= ShortNoteInterval)
            {
                lastShortNote = now;
                Log($"[CWP 彈藥庫存] 不足：{text}", Color.Orange);
            }
            if (atOutpost && !outpostNoted && !Readiness.Settings.Enabled)
            {
                outpostNoted = true;
                var speaker = Speaker();
                Speech.Say(speaker, Talk.Report, Topic.AmmoStock, $"靠港了，記得補砲彈：{text}", "cwpammostock", 300f, delay: 2f);
            }
        }

        private static Character Speaker() =>
            Character.CharacterList
                .Where(c => Config.IsManagedBot(c) && WorldState.IsAvailable(c) && c.CanSpeak)
                .OrderByDescending(c => c.Info?.Job?.Prefab.Identifier == "captain")
                .FirstOrDefault();

        public static string Summary()
        {
            if (!Settings.Enabled || kinds.Count == 0) { return ""; }
            string working = job == null ? "" : $"｜進行中：{job.Bot.Name} {job.What}";
            string making = running == null ? "" : $"｜{running.Fab.Item.Name} 正在做 {running.Recipe.TargetItem.Name.Value}";
            string missing = string.Join("", kinds.Where(k => k.Missing != null).Select(k => $"｜{k.Name}：{k.Missing}"));
            return $"彈藥庫存：{string.Join("；", kinds.Select(KindText))}｜空箱 {empties.Count}{working}{making}{missing}";
        }

        private static void Log(string message, Color color) => DebugConsole.NewMessage(message, color);
    }

    /// <summary>
    /// Takes a leftover box to another box of the same kind (in a turret loader, on a shelf or on the floor), pours it
    /// in (vanilla's combine: the target gains what fits, the leftover keeps the rest), then puts the leftover back
    /// where it came from (an empty one too: it waits there for recycling).
    /// </summary>
    internal sealed class AIObjectiveMergeAmmo : AIObjective
    {
        private const int MaxApproaches = 3;

        public override Identifier Identifier { get; set; } = "cwp merge ammo".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;

        public readonly Item Source;
        public readonly Item Target;
        private readonly ItemContainer home;
        public string Failure;
        /// <summary>What the failure was about (cooled down for a while); null: nothing to hold against anything.</summary>
        public Item FailedOn;
        /// <summary>% of a full box moved into the target.</summary>
        public float Moved;
        private bool merged;
        private int approaches;
        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;
        private AIObjectiveContainItem putBack;
        private AIObjectiveCleanupItem stow;

        public AIObjectiveMergeAmmo(Character character, AIObjectiveManager objectiveManager, Item source, Item target)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Source = source;
            Target = target;
            home = (source.ParentInventory as ItemInventory)?.Container;
        }

        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            return Priority;
        }

        public override bool CheckObjectiveState() => IsCompleted;

        private void Fail(string reason, Item on)
        {
            Failure = reason;
            FailedOn = on;
            Abandon = true;
            if (!Source.Removed && Source.IsOwnedBy(character)) { Source.Drop(character); }
        }

        public override void Act(float deltaTime)
        {
            if (!merged)
            {
                if (Source.Removed || Target.Removed) { Fail("彈藥箱不見了", null); return; }
                if (Target.GetRootInventoryOwner() is Character t && t != character) { Fail($"{Target.Name} 被別人拿走了", Target); return; }
                if (Source.GetRootInventoryOwner() is Character s && s != character) { Fail($"{Source.Name} 被別人拿走了", Source); return; }
                // Filled or emptied meanwhile (vanilla cleanup, a gunner): nothing to do, nothing to hold against anyone.
                if (Source.Condition <= 0f || Target.IsFullCondition)
                {
                    Fail("不用合了（已經滿了或空了）", null);
                    return;
                }
                if (!Source.IsOwnedBy(character))
                {
                    TryAddSubObjective(ref getItem,
                        () => new AIObjectiveGetItem(character, Source, objectiveManager, equip: false)
                        {
                            MustBeSpecificItem = true,
                            AllowStealing = false,
                            SpeakIfFails = false
                        },
                        onCompleted: () => RemoveSubObjective(ref getItem),
                        onAbandon: () => Fail($"拿不到 {Source.Name}", Source));
                    return;
                }
                var station = Target.RootContainer ?? Target;
                if (!character.CanInteractWith(station, checkLinked: false))
                {
                    TryAddSubObjective(ref goTo,
                        () =>
                        {
                            approaches++;
                            return new AIObjectiveGoTo(station, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                            {
                                SpeakIfFails = false
                            };
                        },
                        onCompleted: () => RemoveSubObjective(ref goTo),
                        onAbandon: () => Fail($"走不到 {station.Name}", station));
                    if (approaches > MaxApproaches) { Fail($"搆不到 {station.Name}", station); }
                    return;
                }
                RemoveSubObjective(ref goTo);
                float before = Target.Condition;
                if (!Target.Combine(Source, character))
                {
                    Fail("合不起來", Target);
                    return;
                }
                Moved = (Target.Condition - before) / Math.Max(Target.MaxCondition, 0.01f) * 100f;
                merged = true;
                return;
            }
            // The leftover goes back where it came from; with nothing to go back to, wherever vanilla puts boxes.
            if (Source.Removed || !Source.IsOwnedBy(character))
            {
                IsCompleted = true;
                return;
            }
            if (home != null && !home.Item.Removed && home.Inventory.CanBePut(Source))
            {
                TryAddSubObjective(ref putBack, () => new AIObjectiveContainItem(character, Source, home, objectiveManager) { RemoveEmpty = false },
                    onCompleted: () => IsCompleted = true,
                    onAbandon: () =>
                    {
                        Source.Drop(character);
                        IsCompleted = true;
                    });
                return;
            }
            if (Source.Condition > 0f)
            {
                TryAddSubObjective(ref stow, () => new AIObjectiveCleanupItem(Source, character, objectiveManager),
                    onCompleted: () => IsCompleted = true,
                    onAbandon: () =>
                    {
                        if (Source.IsOwnedBy(character)) { Source.Drop(character); }
                        IsCompleted = true;
                    });
                return;
            }
            Source.Drop(character);
            IsCompleted = true;
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            goTo = null;
            putBack = null;
            stow = null;
        }
    }

    /// <summary>
    /// Fetches one specific item and puts it into a container (a turret loader, a shelf, the deconstructor), or with
    /// no container wherever vanilla cleanup would; <see cref="RemoveExisting"/> picks the spent box it replaces and
    /// <see cref="Then"/> runs once the item is in (starting the deconstructor).
    /// </summary>
    internal sealed class AIObjectiveStockMove : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp stock move".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;

        public readonly Item Item;
        public readonly ItemContainer To;
        public Func<Item, bool> RemoveExisting;
        public Func<bool> Then;
        public string Failure;
        public Item FailedOn;
        private AIObjectiveGetItem getItem;
        private AIObjectiveContainItem contain;
        private AIObjectiveCleanupItem stow;
        private AIObjectiveGoTo goTo;

        public AIObjectiveStockMove(Character character, AIObjectiveManager objectiveManager, Item item, ItemContainer to)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Item = item;
            To = to;
        }

        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            return Priority;
        }

        public override bool CheckObjectiveState() => IsCompleted;

        private void Fail(string reason, Item on)
        {
            Failure = reason;
            FailedOn = on;
            Abandon = true;
            if (!Item.Removed && Item.IsOwnedBy(character)) { Item.Drop(character); }
        }

        public override void Act(float deltaTime)
        {
            if (Item.Removed) { Fail($"{Item.Name} 不見了", null); return; }
            if (To != null && (To.Item.Removed || To.Item.Condition <= 0f)) { Fail($"{To.Item.Name} 壞了或不見了", To.Item); return; }
            if (To != null && To.Inventory.Contains(Item))
            {
                if (Then == null)
                {
                    IsCompleted = true;
                    return;
                }
                if (!character.CanInteractWith(To.Item, checkLinked: false))
                {
                    TryAddSubObjective(ref goTo,
                        () => new AIObjectiveGoTo(To.Item, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f) { SpeakIfFails = false },
                        onCompleted: () => RemoveSubObjective(ref goTo),
                        onAbandon: () => Fail($"走不到 {To.Item.Name}", To.Item));
                    return;
                }
                if (Then()) { IsCompleted = true; }
                else { Fail($"{To.Item.Name} 啟動不了（沒電？）", To.Item); }
                return;
            }
            if (Item.GetRootInventoryOwner() is Character other && other != character) { Fail($"{Item.Name} 被別人拿走了", Item); return; }
            if (!Item.IsOwnedBy(character))
            {
                TryAddSubObjective(ref getItem,
                    () => new AIObjectiveGetItem(character, Item, objectiveManager, equip: false)
                    {
                        MustBeSpecificItem = true,
                        AllowStealing = false,
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => Fail($"拿不到 {Item.Name}", Item));
                return;
            }
            if (To != null)
            {
                bool loader = RemoveExisting != null;
                TryAddSubObjective(ref contain,
                    () => new AIObjectiveContainItem(character, Item, To, objectiveManager)
                    {
                        RemoveEmpty = loader,
                        RemoveExistingWhenNecessary = loader,
                        RemoveExistingPredicate = RemoveExisting,
                        RemoveMax = loader ? 1 : null
                    },
                    onCompleted: () => RemoveSubObjective(ref contain),
                    onAbandon: () => Fail($"放不進 {To.Item.Name}", To.Item));
                return;
            }
            TryAddSubObjective(ref stow, () => new AIObjectiveCleanupItem(Item, character, objectiveManager),
                onCompleted: () => IsCompleted = true,
                onAbandon: () =>
                {
                    if (Item.IsOwnedBy(character)) { Item.Drop(character); }
                    IsCompleted = true;
                });
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            contain = null;
            stow = null;
            goTo = null;
        }
    }
}
