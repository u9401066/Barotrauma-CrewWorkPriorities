using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// From the game to <see cref="CraftPlanner"/> and back (2.20.5): one look at what is aboard per pass (what the
    /// medic may use as an ingredient, what may be salvaged), the recipes of the medicines that are short and of their
    /// ingredients, the floors (the kit's own counts, the last units a more urgent medicine needs), then the plan's
    /// first step as a job: a batch at a fabricator, or a salvage run (MedicalCrafting.Salvage.cs). Also the plan in
    /// words for the missing-medicine report.
    /// </summary>
    internal static partial class MedicalCrafting
    {
        /// <summary>An ingredient counts as whole from here: recipes ask for full condition unless they say otherwise.</summary>
        private const float Whole = 99.9f;

        /// <summary>One planning pass: what is aboard, looked at once for all the medicines that are short.</summary>
        private sealed class Pass
        {
            public readonly Character Medic;
            public readonly List<Fabricator> Fabs;
            public readonly List<Deconstructor> Decons;
            public readonly List<Target> Targets;
            /// <summary>Whole ones the medic may use, and all of ours whatever their state (a kind's keep count).</summary>
            public readonly Dictionary<Identifier, int> Have = new Dictionary<Identifier, int>(), All = new Dictionary<Identifier, int>();
            /// <summary>What may be deconstructed now.</summary>
            public readonly List<Item> Expendable = new List<Item>();
            /// <summary>Of the kit items that are ingredients here: how many must stay within the medic's reach (<see cref="Reserved"/>).</summary>
            private readonly Dictionary<Identifier, int> floors = new Dictionary<Identifier, int>();
            private readonly Dictionary<Identifier, List<CraftPlanner.Recipe>> recipes = new Dictionary<Identifier, List<CraftPlanner.Recipe>>();
            private readonly Dictionary<Identifier, CraftPlanner.World> worlds = new Dictionary<Identifier, CraftPlanner.World>();
            private readonly Dictionary<Identifier, CraftPlanner.Plan> plans = new Dictionary<Identifier, CraftPlanner.Plan>();
            private List<CraftPlanner.Source> sources;

            public Pass(Character medic, List<Fabricator> fabs, List<Deconstructor> decons, List<Target> targets, double now)
            {
                Medic = medic;
                Fabs = fabs;
                Targets = targets;
                Decons = MedicalKnowledge.Settings.Salvage ? decons : new List<Deconstructor>();
                var missionGoods = MissionGoods();
                var stock = new Dictionary<Identifier, int>();
                // Only what a recipe of these medicines (or of one of their ingredients) asks for, and what is listed as expendable.
                var wanted = new HashSet<Identifier>();
                foreach (var id in targets.SelectMany(t => Ingredients(t.Item)).ToList())
                {
                    wanted.Add(id);
                    wanted.UnionWith(Ingredients(id));
                }
                foreach (var item in Item.ItemList)
                {
                    if (item.Removed) { continue; }
                    var id = item.Prefab.Identifier;
                    // A banned item (medical.xml <Ban>, 2.20.5) is never an ingredient, but it may be salvaged as if listed (keep 0).
                    bool banned = ItemBans.Banned(item.Prefab);
                    bool ingredient = wanted.Contains(id) && !banned, listed = Decons.Count > 0 && ItemBans.Expendable(MedicalKnowledge.SalvageRowOf(item) != null, banned);
                    if (!ingredient && !listed) { continue; }
                    if (MedicalKnowledge.Ours(item)) { All[id] = All.GetValueOrDefault(id) + 1; }
                    if (ingredient && MedicalKnowledge.InStock(item)) { stock[id] = stock.GetValueOrDefault(id) + 1; }
                    if (!Fabrication.Usable(item, medic, salvage: banned)) { continue; }
                    if (ingredient && item.ConditionPercentage >= Whole) { Have[id] = Have.GetValueOrDefault(id) + 1; }
                    if (listed && WhyKept(item, medic, now, missionGoods) == null) { Expendable.Add(item); }
                }
                // A kit item's need counts the whole stock; what of it isn't within the medic's reach (in a crewmate's
                // pockets, worn down) already stands for part of that need.
                foreach (var (prefab, need) in Reserved(MedicalKnowledge.Kit()))
                {
                    var id = prefab.Identifier;
                    if (!wanted.Contains(id)) { continue; }
                    floors[id] = need == int.MaxValue ? need : Math.Max(0, need - (stock.GetValueOrDefault(id) - Have.GetValueOrDefault(id)));
                }
            }

            private IEnumerable<Identifier> Ingredients(Identifier item) => RecipesOf(item).SelectMany(r => r.Needs).SelectMany(n => n.Any);

            /// <summary>
            /// The item's recipes as the planner sees them. Able: a fabricator aboard makes it for this medic and would be
            /// done in time at the medic's skill (busy now or not).
            /// </summary>
            public List<CraftPlanner.Recipe> RecipesOf(Identifier item)
            {
                if (recipes.TryGetValue(item, out var list)) { return list; }
                recipes[item] = list = new List<CraftPlanner.Recipe>();
                if (!ItemPrefab.Prefabs.TryGet(item, out var prefab)) { return list; }
                foreach (var recipe in prefab.FabricationRecipes.Values)
                {
                    var needs = recipe.RequiredItems.Select(r => new CraftPlanner.Need { Any = r.ItemPrefabs.Select(p => p.Identifier).ToArray(), Count = r.Amount }).ToList();
                    list.Add(new CraftPlanner.Recipe
                    {
                        Output = item,
                        Amount = Math.Max(1, recipe.Amount),
                        Needs = needs,
                        Able = needs.All(n => n.Any.Length > 0) && Fabrication.Makers(Fabs, recipe, Medic).Any(f => WorthStarting(f.GetRequiredTime(recipe, Medic))),
                        Tag = recipe,
                    });
                }
                return list;
            }

            /// <summary>The kinds that may be salvaged now, each with what one gives at a deconstructor aboard.</summary>
            private List<CraftPlanner.Source> Sources()
            {
                if (sources != null) { return sources; }
                sources = new List<CraftPlanner.Source>();
                foreach (var kind in Expendable.GroupBy(i => i.Prefab))
                {
                    var best = kind.OrderByDescending(i => Yields(i, Decons).Values.Sum()).First();
                    var yields = Yields(best, Decons);
                    int total = yields.Values.Sum();
                    if (total == 0) { continue; }
                    sources.Add(new CraftPlanner.Source
                    {
                        Item = kind.Key.Identifier,
                        Yields = yields,
                        Value = Worth(kind.Key),
                        Keep = MedicalKnowledge.SalvageRowOf(best)?.Keep ?? 0,
                        Aboard = All.GetValueOrDefault(kind.Key.Identifier),
                        Count = kind.Count(i => Yields(i, Decons).Values.Sum() == total),
                    });
                }
                return sources;
            }

            /// <summary>The plan for this medicine in this pass (made once: the more urgent ones' plans decide what the others leave alone).</summary>
            public CraftPlanner.Plan Plan(Target t)
            {
                if (!plans.TryGetValue(t.Item, out var plan)) { plans[t.Item] = plan = CraftPlanner.Make(t.Item, World(t)); }
                return plan;
            }

            /// <summary>
            /// What the planner works on for this medicine: its recipes and its ingredients' own, what is aboard, and the
            /// floors: the kit's own counts and the blood packs (<see cref="Reserved"/>), and what the more urgent
            /// medicines that are short and can be made reserve (<see cref="CraftPlanner.Reserve"/>; their plans are
            /// made first, and only ever ask for those more urgent still).
            /// </summary>
            public CraftPlanner.World World(Target t)
            {
                if (worlds.TryGetValue(t.Item, out var w)) { return w; }
                worlds[t.Item] = w = new CraftPlanner.World
                {
                    Chains = MedicalKnowledge.Settings.Chains,
                    Salvage = MedicalKnowledge.Settings.Salvage && Decons.Count > 0,
                    Have = Have,
                    Sources = Sources(),
                };
                w.Recipes[t.Item] = RecipesOf(t.Item);
                foreach (var id in Ingredients(t.Item).Distinct().ToList())
                {
                    if (RecipesOf(id).Count > 0) { w.Recipes[id] = RecipesOf(id); }
                }
                foreach (var (id, floor) in floors)
                {
                    if (id != t.Item) { w.Floor[id] = floor; }
                }
                var reserve = CraftPlanner.Reserve(t.Urgency, Targets.Where(u => u.Item != t.Item && u.Urgency > t.Urgency).Select(u => (u.Urgency, Plan(u))).ToList());
                foreach (var (id, n) in reserve) { w.Floor[id] = Math.Max(w.Floor.GetValueOrDefault(id), n); }
                return w;
            }

            /// <summary>The floors as <see cref="Fabrication.Pool"/> takes them: at most this many of an ingredient.</summary>
            public Dictionary<ItemPrefab, int> Limits(Target t)
            {
                var limits = new Dictionary<ItemPrefab, int>();
                foreach (var (id, floor) in World(t).Floor)
                {
                    if (floor > 0 && ItemPrefab.Prefabs.TryGet(id, out var prefab)) { limits[prefab] = floor == int.MaxValue ? 0 : Math.Max(0, Have.GetValueOrDefault(id) - floor); }
                }
                return limits;
            }
        }

        /// <summary>
        /// Plans this medicine and starts the plan's first step. No plan, or a step that can't start: the medicine waits
        /// (a machine in use a minute, anything else five), and why is logged once per reason. A plan the medic's
        /// present duty doesn't leave time for (<see cref="Takes"/>) just isn't started: it is looked at again in a minute.
        /// </summary>
        private static bool TryStart(Target t, Pass pass, HumanAIController ai, Duty duty, double now)
        {
            var plan = pass.Plan(t);
            if (plan.Ok && !Takes(duty, t.Patient, plan.Indirect))
            {
                skip[t.Item] = now + ShortRetry;
                return false;
            }
            bool busy = false;
            string why = plan.Ok ? null : CraftPlanner.DescribeLack(plan, Name);
            if (plan.Ok)
            {
                var step = plan.Steps[0];
                why = step.Kind == CraftPlanner.StepKind.Salvage ? StartSalvage(t, plan, step, pass, ai, now, out busy) : StartBatch(t, plan, step, pass, ai, now, out busy);
                if (why == null)
                {
                    lacks.Remove(t.Item);
                    return true;
                }
            }
            lastShort = $"{t.Name}：{why}";
            skip[t.Item] = now + (busy ? ShortRetry : RetryAfter);
            if (!lacks.TryGetValue(t.Item, out string said) || said != why)
            {
                lacks[t.Item] = why;
                Log.Line($"[CWP 醫療] {t.Name} 不夠（船上 {t.Have}/{t.Need}{(t.Patient ? "，有傷患要用" : "")}），現在做不了：{why}", Color.Orange);
            }
            return false;
        }

        /// <summary>
        /// One batch of the step's recipe at the nearest fabricator that is free: the medicine itself, or an ingredient
        /// for it. Returns why it couldn't start (null: the medic is on its way). 2.26.0: not at a machine somebody has open, nor with what a
        /// player has his hand on (the parts just put into it for him); a crisis has its own rule (<see cref="Untouched"/>).
        /// </summary>
        private static string StartBatch(Target t, CraftPlanner.Plan plan, CraftPlanner.Step step, Pass pass, HumanAIController ai, double now, out bool busy,
            bool crisis = false, Character patient = null)
        {
            busy = false;
            var medic = pass.Medic;
            var recipe = (FabricationRecipe)step.Recipe.Tag;
            var makers = Fabrication.Makers(pass.Fabs, recipe, medic).Where(f => WorthStarting(f.GetRequiredTime(recipe, medic))).ToList();
            var free = makers.Where(f => f.fabricatedItem == null && (crisis || !Fabrication.Selected(f))).ToList();
            if (free.Count == 0)
            {
                busy = makers.Count > 0;
                return Fabrication.WhyNot(pass.Fabs, recipe, medic) ?? "沒有能用的製造機";
            }
            var claimed = Fabrication.ClaimedItems();
            StockTargets.AddOrderClaims(claimed);
            var mission = MissionGoods();
            var pool = Fabrication.Pool(medic, recipe.RequiredItems.SelectMany(r => r.ItemPrefabs).ToHashSet(), pass.Limits(t),
                i => !claimed.Contains(i) && FreeIngredient(i, medic, mission));
            if (!crisis && t.Patient && surgeryWanted.TryGetValue(t.Item, out var surgery)) { patient = surgery.Patient; }
            foreach (var fab in free)
            {
                // Prefer public stock during a rescue. Among equals, empty the output first to make room for the batch.
                var ordered = pool.OrderBy(i => crisis && !PublicStock(i) ? 1 : 0)
                    .ThenBy(i => i.ParentInventory == fab.OutputContainer.Inventory ? 0 : 1).ToList();
                var missing = Fabrication.Gather(recipe, ordered, new HashSet<Item>(), out var items);
                if (missing.Count > 0) { return $"缺 {string.Join("、", missing.Select(m => m.FirstMatchingPrefab?.Name.Value ?? "?").Distinct().Take(3))}（耐久不符，或剛被拿走）"; }
                if (Fabrication.OutputBlocked(fab, recipe, items))
                {
                    Fabrication.Want(fab);
                    busy = true;
                    continue;
                }
                bool final = step.Item == t.Item;
                var manager = ai.ObjectiveManager;
                var objective = new AIObjectiveFabricate(medic, manager, fab, recipe, items);
                if (t.Patient)
                {
                    var request = new MedicineRequest(t.Item, step.Item, patient, medic, fab, recipe, items, pool, crisis);
                    if (!AllowPatientBatch(request, now, out string reason)) { busy = true; return reason; }
                    objective.AuthorizeStart = request.AtMachine;
                }
                else { objective.AuthorizeStart = () => PartsStillFree(medic, items); }
                if (!Assign(manager, objective, Name(step.Item), crisis)) { return "醫官現在接不了這件事"; }
                carrier = null;
                job = new Job
                {
                    Bot = medic,
                    Objective = objective,
                    Kind = final ? JobKind.Batch : JobKind.Ingredient,
                    Target = t.Item,
                    Item = step.Item,
                    Started = now,
                    // 2.22.4 review (runtime-1): counted live, as the batch's settle counts it.
                    Before = final ? MedicalKnowledge.CountAboardDirect(t.Item) : CountOurs(step.Item),
                    Patient = t.Patient,
                };
                string stock = $"船上 {t.Have}/{t.Need}{(t.Patient ? "，有傷患要用" : "")}";
                if (final)
                {
                    Log.Detail(LogArea.Medical, $"[CWP 醫療] {medic.Name} 去 {fab.Item.Name} 做 {t.Name}（{stock}，用來治 {t.For}）", Color.LightBlue);
                    // 2.22.6: a crisis craft says its own Life line (care.craft.crisis, MedicalCrafting.Board.cs), not the chatter.
                    if (!crisis) { Speech.Say(medic, Talk.Chatter, Topic.Medic, $"{t.Name}不夠，我去做一個。", "cwpmedcraft", 120f); }
                }
                else
                {
                    Log.Detail(LogArea.Medical, $"[CWP 醫療] {medic.Name} 去 {fab.Item.Name} 做 {Name(step.Item)}：{t.Name} 不夠（{stock}）又缺這個材料 → {CraftPlanner.Describe(plan, Name)}", Color.LightBlue);
                    Speech.Say(medic, Talk.Chatter, Topic.Medic, $"{t.Name}缺{Name(step.Item)}，我先做{Name(step.Item)}。", "cwpmedcraft", 120f);
                }
                return null;
            }
            return "製造機輸出格滿了（等人取出）";
        }

        /// <summary>One report asks about each missing medicine in turn: they share one look at what is aboard.</summary>
        private const double PlanKeep = 2.0;
        private static ref Pass planPass => ref Mine.planPass;
        private static ref double planPassAt => ref Mine.planPassAt;

        /// <summary>
        /// For the missing-medicine report: what the medic will do about it ("拿 Y 去拆出 Z，再合成"), or null when
        /// nothing aboard helps, nobody is there to do it, or making medicine is off. Plans as the medic's own pass does,
        /// for the best medic aboard whether busy or not. Only what the medic really has among its medicines to make is
        /// promised: the kit, and what the report's missing list hands it (<see cref="MedBrief.MissingNow"/>; with the
        /// report off nothing does, and the radio said "the medic makes it when free" of a medicine it never made).
        /// </summary>
        internal static string PlanText(Identifier item)
        {
            if (!MedicalKnowledge.Settings.Craft || !Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return null; }
            if (!ItemPrefab.Prefabs.TryGet(item, out var prefab) || prefab.FabricationRecipes.Count == 0) { return null; }
            double now = GameClock.Now;
            // 2.22.2 (snapshot, SPEC §3.3): never planned inside the report's call; the last plan up to 10 s old, else the
            // medic's own beat plans it (PlanStep) and the report says it is being worked out.
            if (ItemScan.Snapshot)
            {
                if (planTexts.TryGetValue(item, out var known) && now >= known.At && now - known.At <= PlanAsyncKeep) { return known.Text; }
                planWanted.Add(item);
                return PlanPending;
            }
            return PlanNow(item, prefab, now);
        }

        /// <summary>
        /// 2.22.7 review (ledger-9): the medic makes this medicine aboard as far as known now: making medicine on, a recipe, a
        /// medic of ours alive aboard, and no lack logged at its last try (a lack is cleared when a batch starts). The stock
        /// ledger then does not advise buying it. Approximate (A-7.16): a medicine never tried yet counts as makeable.
        /// </summary>
        internal static bool MakesAboard(Identifier item)
        {
            if (!MedicalKnowledge.Settings.Craft || !Config.Enabled || lacks.ContainsKey(item)) { return false; }
            if (!ItemPrefab.Prefabs.TryGet(item, out var prefab) || prefab.FabricationRecipes.Count == 0) { return false; }
            foreach (var c in Character.CharacterList)
            {
                if (c.IsMedic && !c.IsDead && Config.IsManagedBot(c) && HomeScope.IsHome(c.Submarine)) { return true; }
            }
            return false;
        }

        /// <summary>The plans the report asked for, up to <see cref="PlanAsyncKeep"/> seconds old (text null: nothing to do).</summary>
        private static Dictionary<Identifier, (string Text, double At)> planTexts => Mine.planTexts;
        /// <summary>The items the report asked for and no plan is fresh for.</summary>
        private static HashSet<Identifier> planWanted => Mine.planWanted;
        /// <summary>The frame of the last plan made on the beat (one per frame).</summary>
        private static ref double planStepAt => ref Mine.planStepAt;
        private const double PlanAsyncKeep = 10.0;
        /// <summary>What the report says while the plan is being worked out.</summary>
        internal const string PlanPending = "（製作規劃計算中）";

        /// <summary>On the medic's beat: one asked-for plan per frame.</summary>
        private static void PlanStep(double now)
        {
            if (planWanted.Count == 0 || now == planStepAt) { return; }
            planStepAt = now;
            var item = planWanted.First();
            planWanted.Remove(item);
            if (planTexts.Count > 64) { planTexts.Clear(); }
            planTexts[item] = (ItemPrefab.Prefabs.TryGet(item, out var prefab) ? PlanNow(item, prefab, now) : null, now);
        }

        /// <summary>The plan for one item, worked out now (the shared pass is reused for <see cref="PlanKeep"/> seconds).</summary>
        private static string PlanNow(Identifier item, ItemPrefab prefab, double now)
        {
            var pass = planPass != null && now >= planPassAt && now - planPassAt < PlanKeep ? planPass : null;
            var target = pass?.Targets.FirstOrDefault(t => t.Item == item);
            if (target == null)
            {
                var medic = Character.CharacterList.Where(c => c.IsMedic && Config.IsManagedBot(c) && HomeScope.IsHome(c.Submarine))
                    .OrderByDescending(c => c.GetSkillLevel(Tags.MedicalSkill)).FirstOrDefault();
                if (medic == null) { return null; }
                var (fabs, decons) = Fabrication.Machines();
                var targets = Targets(fabs);
                target = targets.FirstOrDefault(t => t.Item == item);
                if (target == null)
                {
                    // Not on the medic's list yet: it will be once the report's next look hands it over.
                    if (!MedBrief.Settings.Enabled) { return null; }
                    target = new Target { Item = item, Name = prefab.Name.Value, For = "現在的傷患", Need = 1, Patient = true, Urgency = CraftPlanner.Urgency(1, 0, true) };
                    targets.Add(target);
                }
                planPass = pass = new Pass(medic, fabs, decons, targets, now);
                planPassAt = now;
            }
            return CraftPlanner.Describe(pass.Plan(target), Name);
        }
    }
}
