// 2.22.1 P3: crafting toward the stock targets (SPEC §6.2 step 3, design D5): CraftPlanner on the sub's materials, the
// life-critical reserve, one Craft job per idle fabricator of ours (never a resident's workstation, never one a player
// is at or touched within playerhold), and vanilla's own skill test (client/Fabricator.cs:1405, degree of success ≥ 0.5).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The craft planning and the Craft jobs of the stock targets.</summary>
    internal static partial class StockTargets
    {
        /// <summary>An ingredient counts as whole from here: recipes ask for full condition unless they say otherwise.</summary>
        private const float Whole = 99.9f;
        /// <summary>Vanilla's line between enough skill and too little (client/Fabricator.cs:1405: orange below it).</summary>
        private const float SkillLine = 0.5f;

        /// <summary>What the short life-critical targets' batches need, per material, never more than there is (Reserved).</summary>
        private static Dictionary<Identifier, int> lifeReserve => Mine.lifeReserve;
        /// <summary>The last count's planning pass (the craft jobs and the players' orders use it).</summary>
        private static ref Pass craftPass => ref Mine.craftPass;

        /// <summary>One look at what may be crafted now: our fabricators, the bots at home, the materials they may use, the kit's floors.</summary>
        private sealed class Pass
        {
            /// <summary>Our working fabricators at home (the sub's first; no resident's workstation).</summary>
            public List<Fabricator> Fabs;
            /// <summary>The managed bots at home who could craft.</summary>
            public List<Character> Crafters;
            /// <summary>Whole materials the crafters may use, by item (filled for every material a planned recipe asks for).</summary>
            public readonly Dictionary<Identifier, int> Have = new Dictionary<Identifier, int>();
            /// <summary>What the medical kit keeps of itself (MedicalCrafting.Reserved): never an ingredient here.</summary>
            public readonly Dictionary<Identifier, int> Kit = new Dictionary<Identifier, int>();
            /// <summary>The recipes as the planner sees them, by output.</summary>
            public readonly Dictionary<Identifier, List<CraftPlanner.Recipe>> Recipes = new Dictionary<Identifier, List<CraftPlanner.Recipe>>();
            /// <summary>Items another planner has on its list.</summary>
            public HashSet<Item> Claimed;
        }

        /// <summary>Our working fabricators at home (ItemScan), the sub's first: never a Home &amp; Harbor resident's workstation.</summary>
        internal static List<Fabricator> OurFabs() => ItemScan.Of(ScanBucket.Fabricator).Select(i => i.GetComponent<Fabricator>())
            .Where(f => f != null && !f.Item.Removed && f.Item.Condition > 0f && f.InputContainer != null && f.OutputContainer != null &&
                HomeScope.IsHome(f.Item.Submarine) && !HomeScope.IsHarborMachine(f.Item))
            .OrderBy(f => Fabrication.MachineRank(HomeScope.PlaceOf(f.Item.Submarine))).ToList();

        /// <summary>The managed bots at home who could take a craft (up, not out cold).</summary>
        private static List<Character> Crafters() =>
            Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsIncapacitated && HomeScope.IsAtHome(c) && c.AIController is HumanAIController).ToList();

        /// <summary>
        /// Why the fabricator can't take a craft now (null: it can): busy, unpowered (Powered.HasPower: the grid's voltage, also
        /// while idle), something in its input (2.26.0: but what the crew brought there for a player who has left), a player at it or a
        /// player's touch within playerhold, another bot on its way.
        /// </summary>
        internal static string WhyBusy(Fabricator f, double now, out bool player)
        {
            player = false;
            if (f.fabricatedItem != null) { return "正在做別的東西"; }
            if (!f.HasPower) { return "沒電"; }
            if (!Fabrication.InputFree(f)) { return "輸入格有東西"; }
            if (PlayerAt(f.Item)) { player = true; return "玩家正在用"; }
            if (PlayerTouch.Since(f.Item, now) < Fixes.PlayerHold.Value) { player = true; return "玩家剛用過"; }
            if (Skipped(f.Item, now)) { return "剛才沒做成"; }
            if (Character.CharacterList.Any(c => c.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Any(o => o is AIObjectiveFabricate x && x.Fabricator == f && !x.Started && !x.Abandon)))
            {
                return "有人正要用";
            }
            return null;
        }

        /// <summary>A human player has the machine open (selected) now.</summary>
        internal static bool PlayerAt(Item machine) =>
            machine != null && Character.CharacterList.Any(c => c.IsPlayer && c.IsHuman && !c.IsDead && !c.Removed && (c.SelectedItem == machine || c.SelectedSecondaryItem == machine));

        /// <summary>
        /// The bot can run the recipe at the fabricator: the recipe known and the machine usable (Fabrication.Makers), vanilla's
        /// skill line (FabricationDegreeOfSuccess ≥ 0.5, client/Fabricator.cs:1405) and done in time (MedicalCrafting.WorthStarting).
        /// </summary>
        internal static bool CanMake(Fabricator f, FabricationRecipe recipe, Character bot) =>
            bot != null && Fabrication.Makers(new List<Fabricator> { f }, recipe, bot).Count > 0 &&
            f.FabricationDegreeOfSuccess(bot, recipe.RequiredSkills) >= SkillLine && MedicalCrafting.WorthStarting(f.GetRequiredTime(recipe, bot));

        /// <summary>The items of one material (by identifier; 2.22.7 W6: the item scan's candidates, as ItemIndex gave them).</summary>
        private static List<Item> Materials(Identifier id) => MaterialsOf(id);

        /// <summary>A pass for now (null: nobody at home could craft).</summary>
        private static Pass NewPass()
        {
            var crafters = Crafters();
            if (crafters.Count == 0) { return null; }
            var pass = new Pass { Fabs = OurFabs(), Crafters = crafters, Claimed = Fabrication.ClaimedItems() };
            foreach (var (prefab, keep) in MedicalCrafting.Reserved(MedicalKnowledge.Kit())) { pass.Kit[prefab.Identifier] = keep; }
            return pass;
        }

        /// <summary>The item's recipes as the planner sees them; Able: some bot at home can run it at one of our fabricators.</summary>
        private static List<CraftPlanner.Recipe> RecipesOf(Pass pass, Identifier item)
        {
            if (pass.Recipes.TryGetValue(item, out var list)) { return list; }
            pass.Recipes[item] = list = new List<CraftPlanner.Recipe>();
            if (!ItemPrefab.Prefabs.TryGet(item, out var prefab)) { return list; }
            foreach (var recipe in prefab.FabricationRecipes.Values)
            {
                if (recipe.RequiredMoney > 0 || recipe.HideForNonTraitors) { continue; }
                var needs = recipe.RequiredItems.Select(r => new CraftPlanner.Need { Any = r.ItemPrefabs.Select(p => p.Identifier).ToArray(), Count = r.Amount }).ToList();
                list.Add(new CraftPlanner.Recipe
                {
                    Output = item,
                    Amount = Math.Max(1, recipe.Amount),
                    Needs = needs,
                    Able = needs.All(n => n.Any.Length > 0) && pass.Crafters.Any(b => pass.Fabs.Any(f => CanMake(f, recipe, b))),
                    Tag = recipe,
                });
            }
            return list;
        }

        /// <summary>
        /// The planner's world for one product: its recipes and its ingredients' own, the whole materials the first crafter may
        /// use (not claimed, not a player's fresh output), and the floors given (no salvage: deconstructing is the bin's only);
        /// <paramref name="keep"/>: the floor of every material (<see cref="SeaKeep"/>).
        /// </summary>
        private static CraftPlanner.World WorldFor(Pass pass, Identifier product, IReadOnlyDictionary<Identifier, int> floors, int keep = 0)
        {
            var w = new CraftPlanner.World { Chains = true, Salvage = false, Have = pass.Have };
            w.Recipes[product] = RecipesOf(pass, product);
            var ids = new HashSet<Identifier>(w.Recipes[product].SelectMany(r => r.Needs).SelectMany(n => n.Any));
            foreach (var id in ids.ToList())
            {
                var down = RecipesOf(pass, id);
                if (down.Count == 0) { continue; }
                w.Recipes[id] = down;
                ids.UnionWith(down.SelectMany(r => r.Needs).SelectMany(n => n.Any));
            }
            var crafter = pass.Crafters[0];
            foreach (var id in ids.Where(id => !pass.Have.ContainsKey(id)))
            {
                pass.Have[id] = Materials(id).Count(i => !i.Removed && i.ConditionPercentage >= Whole && !pass.Claimed.Contains(i) && !Fabrication.PlayerMade(i) && Fabrication.Usable(i, crafter));
            }
            if (keep > 0) { foreach (var id in ids) { if (id != product) { w.Floor[id] = SeaFloor(keep, id, pass.Have[id]); } } }
            foreach (var (id, n) in pass.Kit) { if (id != product) { w.Floor[id] = Math.Max(w.Floor.GetValueOrDefault(id), n); } }
            if (floors != null) { foreach (var (id, n) in floors) { if (id != product) { w.Floor[id] = Math.Max(w.Floor.GetValueOrDefault(id), n); } } }
            return w;
        }

        /// <summary>
        /// Plans every open craft target after a count: the life-critical ones first by value (each leaves alone what the ones
        /// before it need, CraftPlanner.Reserve), their batches' materials become the life reserve; then the others, which may
        /// not touch that reserve. Fills each gap's Craftable and Lack. 2.22.7 (K1): over the rows given (docked: this module's;
        /// at sea: the stock ledger's, StockLedger.Crafts, whose gaps are its reorder gaps), so one planner serves both.
        /// </summary>
        internal static void PlanAll(List<Row> list, double now)
        {
            craftPass = null;
            var open = list.Where(r => r.Target.Side == HomeSide.Sub && r.Target.Craft && r.Gap.Missing > 0 && r.Target.MakeId.Length > 0)
                .OrderByDescending(r => HomeValue.OfStock(HomeTask.Craft, r.Target.Kind, r.Gap.Have, r.Gap.Want)).ToList();
            // A make whose every recipe comes out unusable for the target (vanilla's oxygen tank is made empty, outcondition 0)
            // would never close the gap: not crafted, said once in the gap's lack (2.22.1 review).
            foreach (var row in open.Where(r => !MakesUsable(r.Target)).ToList())
            {
                row.Gap = WithCraft(row, 0, "做出來是空的，要另外充");
                open.Remove(row);
            }
            if (open.Count == 0) { return; }
            var pass = craftPass = NewPass();
            var fabs = pass?.Fabs ?? OurFabs();
            foreach (var row in open) { row.Making = Fabrication.Making(fabs, row.Target.MakeId.ToIdentifier()); }
            if (pass == null)
            {
                foreach (var row in open) { row.Gap = WithCraft(row, 0, "在家沒有能做的人"); }
                return;
            }
            // The life-critical targets first: each leaves alone what the ones before it need for one batch.
            var planned = new List<(float Urgency, CraftPlanner.Plan Plan)>();
            var needed = new Dictionary<Identifier, int>();
            float urgency = open.Count;
            foreach (var row in open.Where(r => r.Target.LifeCritical))
            {
                var final = PlanRow(pass, row, CraftPlanner.Reserve(urgency, planned));
                if (final == null) { continue; }
                planned.Add((urgency--, row.Plan));
                int batches = (int)Math.Ceiling(row.Gap.Missing / (double)final.Amount);
                foreach (var need in final.Needs) { needed[need.Any[0]] = needed.GetValueOrDefault(need.Any[0]) + need.Count * batches; }
            }
            foreach (var (id, n) in needed) { lifeReserve[id] = StockRules.Reserve(n, pass.Have.GetValueOrDefault(id)); }
            // Then the others, which never touch the life reserve.
            foreach (var row in open.Where(r => !r.Target.LifeCritical)) { PlanRow(pass, row, lifeReserve); }
        }

        /// <summary>
        /// Some fabricator recipe of the target's make (no money) turns out an item <see cref="Usable"/> counts: half full or
        /// better for oxygen tanks and cells, not empty for the rest.
        /// </summary>
        internal static bool MakesUsable(StockTarget t)
        {
            if (!ItemPrefab.Prefabs.TryGet(t.MakeId.ToIdentifier(), out var prefab)) { return false; }
            float least = t.Kind is StockKind.O2Tanks or StockKind.Cells ? 0.5f : 0.001f;
            return prefab.FabricationRecipes.Values.Any(r => r.RequiredMoney <= 0 && !r.HideForNonTraitors && r.OutCondition >= least);
        }

        /// <summary>Plans one target over the floors given; fills its gap's Craftable and Lack; returns the final recipe (null: no plan).</summary>
        private static CraftPlanner.Recipe PlanRow(Pass pass, Row row, IReadOnlyDictionary<Identifier, int> floors)
        {
            var world = WorldFor(pass, row.Target.MakeId.ToIdentifier(), floors, SeaKeep(row.Target));
            var plan = row.Plan = CraftPlanner.Make(row.Target.MakeId.ToIdentifier(), world);
            if (!plan.Ok)
            {
                int keep = SeaKeep(row.Target);
                row.Gap = WithCraft(row, 0, CraftPlanner.DescribeLack(plan, Name, "在家的人") + (keep > 0 ? $"（海上每種材料留 {keep} 個不用）" : ""));
                return null;
            }
            var final = plan.Steps[plan.Steps.Count - 1].Recipe;
            row.Gap = WithCraft(row, final.Amount * Math.Max(1, DirectBatches(final, world)), "");
            return final;
        }

        /// <summary>The floors a run takes its ingredients above: a player's order none (the player wins), a stock target the kit's, a non-life one the life reserve too, and at sea <see cref="SeaKeep"/>.</summary>
        private static Dictionary<Identifier, int> FloorsFor(StockJob job)
        {
            var floors = new Dictionary<Identifier, int>();
            if (job.Order != null) { return floors; }
            if (SeaKeep(job.Target) is int keep and > 0) { foreach (var id in job.Recipe.RequiredItems.SelectMany(r => r.ItemPrefabs)) { floors[id.Identifier] = SeaFloor(keep, id.Identifier, craftPass?.Have.GetValueOrDefault(id.Identifier) ?? 0); } }
            if (craftPass != null) { foreach (var (id, n) in craftPass.Kit) { floors[id] = Math.Max(floors.GetValueOrDefault(id), n); } }
            if (!job.Target.LifeCritical) { foreach (var (id, n) in lifeReserve) { floors[id] = Math.Max(floors.GetValueOrDefault(id), n); } }
            return floors;
        }

        /// <summary>How many batches of the recipe the materials there are make outright (above the floors).</summary>
        private static int DirectBatches(CraftPlanner.Recipe recipe, CraftPlanner.World w) =>
            recipe.Needs.Count == 0 ? 1 : recipe.Needs.Min(n => n.Any.Sum(id => Math.Max(0, w.Have.GetValueOrDefault(id) - w.Floor.GetValueOrDefault(id))) / Math.Max(1, n.Count));

        /// <summary>The row's gap with what a craft can add and what it lacks.</summary>
        private static StockGap WithCraft(Row row, int craftable, string lack) =>
            new StockGap(row.Target, row.Gap.Have, row.Gap.Want, row.Gap.Drawable, craftable, lack);

        /// <summary>
        /// Step 3 (SPEC §6.2): for each open craft target still short after the moves, the draws and what is being made, one
        /// run of its plan's first step at an idle fabricator of ours (one job per fabricator; one step at a time per target).
        /// </summary>
        private static void PublishCrafts(double now)
        {
            var pass = craftPass;
            if (pass == null) { return; }
            var free = pass.Fabs.Where(f => !jobs.ContainsKey(CraftKey(f)) && WhyBusy(f, now, out _) == null).ToList();
            foreach (var row in rows.Where(r => r.Target.Side == HomeSide.Sub && r.Target.Craft && r.Plan?.Ok == true && r.Gap.Missing > 0)
                .OrderByDescending(r => r.Target.LifeCritical).ThenByDescending(r => HomeValue.OfStock(HomeTask.Craft, r.Target.Kind, r.Gap.Have, r.Gap.Want)).ToList())
            {
                var mine = jobs.Values.Where(j => j.Task == HomeTask.Craft && j.TargetKey == row.Target.Key).ToList();
                if (mine.Any(j => !j.Final)) { continue; }
                int making = row.Making + mine.Sum(j => Math.Max(1, j.Recipe.Amount));
                if (StockRules.ToCraft(row.Gap.Missing, row.Loose.Count, row.Gap.Drawable, making) <= 0) { continue; }
                var step = row.Plan.Steps[0];
                var recipe = (FabricationRecipe)step.Recipe.Tag;
                var fab = IdleFor(free, recipe, pass);
                if (fab == null)
                {
                    row.Why = free.Count == 0 ? "加工台都在忙或玩家在用" : "空著的加工台做不了（輸出格滿、配方或技能）";
                    row.Wait = true;
                    continue;
                }
                bool final = step.Item == row.Target.MakeId.ToIdentifier();
                var job = new StockJob { Key = CraftKey(fab), Task = HomeTask.Craft, TargetKey = row.Target.Key, Target = row.Target, Fab = fab, Recipe = recipe, Final = final };
                if (OfferCraft(job, HomeValue.OfStock(HomeTask.Craft, row.Target.Kind, row.Gap.Have, row.Gap.Want), () => RowOpen(row.Target.Key))) { free.Remove(fab); }
            }
        }

        /// <summary>The Craft key of a fabricator (one craft job per fabricator).</summary>
        private static WorkKey CraftKey(Fabricator f) => new WorkKey(WorkKind.Restock, f.Item.ID, (int)HomeTask.Craft);

        /// <summary>
        /// Offers one run at the fabricator: its cost is the walk plus the run's time for that bot (+∞ when the bot can't run it),
        /// it pauses (not present) while a player is at the machine, and it is wanted while its target or order still is.
        /// </summary>
        private static bool OfferCraft(StockJob job, float value, Func<bool> stillWanted)
        {
            var fab = job.Fab;
            var recipe = job.Recipe;
            string label = $"用{fab.Item.Name}做{recipe.TargetItem.Name}";
            return Offer(job, label, value, fab.Item.CurrentHull, HomeScope.PlaceOf(fab.Item.Submarine) == HomePlace.Station ? HomePlace.Station : HomePlace.Sub,
                bot => CanMake(fab, recipe, bot) ? Walk(bot, fab.Item) + fab.GetRequiredTime(recipe, bot) : float.PositiveInfinity,
                bot => StartCraft(job, bot),
                lease => job.Objective is AIObjectiveFabricate o && !o.Abandon && !PlayerAt(fab.Item),
                () => job.Bot != null ? job.Objective is AIObjectiveFabricate o && !o.Started && !o.Abandon
                    : !fab.Item.Removed && WhyBusy(fab, GameClock.Now, out _) == null && stillWanted());
        }

        /// <summary>The bot's seconds to walk to the machine's room (the hull chart; its straight line when the chart has none).</summary>
        private static float Walk(Character bot, Item machine)
        {
            float s = HullChart.Seconds(bot, machine.CurrentHull);
            return float.IsNaN(s) || float.IsInfinity(s) ? Vector2.Distance(bot.WorldPosition, machine.WorldPosition) / 100f : s;
        }

        /// <summary>
        /// Granted: the ingredients from what the bot may use above the floors (a player's order: no floor, the player wins),
        /// each passed by the take gate, then one batch with AIObjectiveFabricate at the home job's priority; the run's line.
        /// </summary>
        private static AIObjective StartCraft(StockJob job, Character bot)
        {
            if (bot.AIController is not HumanAIController ai) { return null; }
            var manager = ai.ObjectiveManager;
            var objective = BuildCraft(job, bot, manager);
            if (objective == null) { return null; }
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Craft, $"做{job.Recipe.TargetItem.Name}", Fixes.HomeJobPriority.Value, Cond.Peace));
            if (!manager.Objectives.Contains(objective)) { return null; }
            SayCraft(job, bot);
            return objective;
        }

        /// <summary>
        /// 2.22.7 (K1, split from StartCraft so the ledger's sea crafts run it as a board job's objective): the run's objective,
        /// not added to the bot's list (null: the machine is busy, the bot can't run it, an ingredient is missing or the take
        /// gate refuses one; the missing ones are said and the machine waits).
        /// </summary>
        internal static AIObjectiveFabricate BuildCraft(StockJob job, Character bot, AIObjectiveManager manager)
        {
            var fab = job.Fab;
            var recipe = job.Recipe;
            double now = GameClock.Now;
            if (bot == null || manager == null || WhyBusy(fab, now, out _) != null || !CanMake(fab, recipe, bot)) { return null; }
            var claimed = Fabrication.ClaimedItems();
            if (job.Order == null) { AddOrderClaims(claimed, null); }
            var pool = PoolFor(bot, recipe, FloorsFor(job), claimed);
            var missing = Fabrication.Gather(recipe, pool, claimed, out var items);
            if (missing.Count > 0)
            {
                Skip(fab.Item, now);
                Note($"{bot.Name} 在 {fab.Item.Name} 做不了 {recipe.TargetItem.Name}：缺 {string.Join("、", missing.Select(m => m.FirstMatchingPrefab?.Name.Value ?? "?").Distinct().Take(3))}");
                return null;
            }
            if (items.Any(i => i.GetRootInventoryOwner() != bot && !TakeGate.May(i, bot, Audit.Mechanism.Stock))) { return null; }
            return new AIObjectiveFabricate(bot, manager, fab, recipe, items);
        }

        /// <summary>The run's line and, for a stock target's own product, the bot's stock.craft (chatter).</summary>
        internal static void SayCraft(StockJob job, Character bot)
        {
            var fab = job.Fab;
            var recipe = job.Recipe;
            int amount = Math.Max(1, recipe.Amount);
            string what = job.Order != null ? $"{job.Order.Player.Name} 要的 {job.Order.Prefab.Name}" : job.Target.Label;
            Note($"{bot.Name} 去 {fab.Item.Name} 做 {recipe.TargetItem.Name} ×{amount}（{(job.Final ? "" : "材料，")}{what}{(job.Order == null ? $" 不夠" : "")}）");
            if (job.Final && job.Order == null)
            {
                Speech.Say(bot, Talk.Chatter, Topic.Work, Lines.Get("stock.craft", "[item] 不夠，我用[machine]做 [n] 個。",
                    // 2.22.7 review (experience-3): the made item's own name (the players' language), not the target's zh-TW label.
                    ("item", recipe.TargetItem.Name.Value), ("machine", fab.Item.Name), ("n", amount.ToString())), "cwpstockcraft", 120f);
            }
            if (job.Final && job.Order != null) { Fabrication.Order(fab, job.Order.Player, recipe.TargetItem.Identifier); }
        }

        /// <summary>
        /// The ingredients the bot may use for the recipe (ItemIndex, Fabrication.Usable, not a player's fresh output, the take
        /// gate free), its own and the nearest first, at most what lies above each material's floor.
        /// </summary>
        private static List<Item> PoolFor(Character bot, FabricationRecipe recipe, IReadOnlyDictionary<Identifier, int> floors, HashSet<Item> claimed, bool gear = false)
        {
            var list = new List<Item>();
            foreach (var id in recipe.RequiredItems.SelectMany(r => r.ItemPrefabs).Select(p => p.Identifier).Distinct())
            {
                var usable = Materials(id).Where(i => !i.Removed && !claimed.Contains(i) && Fabrication.Usable(i, bot) && !Fabrication.PlayerMade(i) &&
                    TakeGate.Judge(i) == PlayerFirstVerdict.Free && (!gear || GearPart(i, bot, false)))
                    .OrderBy(i => i.GetRootInventoryOwner() == bot ? 0 : 1).ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, bot.WorldPosition)).ToList();
                int floor = floors?.GetValueOrDefault(id) ?? 0;
                list.AddRange(floor > 0 ? usable.Take(Math.Max(0, usable.Count - floor)) : usable);
            }
            return list;
        }

        /// <summary>A craft ended: started (the run goes on in the machine, an order counts it), or not (the machine waits a while; why is said).</summary>
        private static void CraftEnded(StockJob job, LeaseEnd end, string why, double now)
        {
            if (job.Objective is AIObjectiveFabricate o && o.Started)
            {
                if (job.Final && job.Order != null) { job.Order.Left--; }
                if (job.Order == null) { StockLedger.NoteMaterials(o); }
                return;
            }
            if (job.Bot == null) { return; }
            SkipAfter(end, job.Fab.Item, now);
            string reason = (job.Objective as AIObjectiveFabricate)?.Failure ?? (string.IsNullOrEmpty(why) ? end.ToString() : why);
            Note($"{job.Bot.Name} 在 {job.Fab.Item.Name} 做 {job.Recipe.TargetItem.Name} 沒開工（{reason}）{(end == LeaseEnd.Relieved ? "" : $"，這台 {SkipFor / 60:0} 分鐘內不再排")}");
        }
    }
}
