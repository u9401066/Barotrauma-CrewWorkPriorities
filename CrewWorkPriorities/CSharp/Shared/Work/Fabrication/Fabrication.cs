using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 製造管理 (the fabricators). The husk cure, ammo boxes and the medical kit are made the same way: which
    /// fabricators are ours, which one can make a recipe for this bot right now (not busy, room in the output), what the
    /// bot may use (its own, stored aboard, and whatever was left in a fabricator, the player's too), one batch with
    /// <see cref="AIObjectiveFabricate"/>. Why a batch couldn't start is said in the log. Finished items nobody took out
    /// block the next batch: once a job wants that fabricator and they've sat there a while with nobody at it, a free
    /// bot takes them out and tidying puts them away. The deconstructors are ours the same way (2.20.5: what a batch
    /// lacks is salvaged with <see cref="AIObjectiveSalvage"/>), and what one has put out may be used like anything
    /// stored aboard. Docked at our own station (2.20.6) its fabricators are a fallback after the sub's: what the crew makes
    /// in one is the crew's (recorded as the sub's while it sits in the output) and is taken out soon, so it doesn't stay
    /// behind; the station's deconstructors are not used (what one puts out would be the station's).
    /// </summary>
    internal static partial class Fabrication
    {
        internal static Module Register() => new Module("製造管理") { Tick = (m, c) => Update(), Reset = Reset };

        private static readonly Identifier DontTakeItems = "donttakeitems".ToIdentifier();
        private const double UpdateInterval = 5.0;
        /// <summary>Finished items are left alone this long (the player may come for them).</summary>
        private const double LeftFor = 30.0;
        /// <summary>A job wanted the fabricator this recently.</summary>
        private const double WantedFor = 120.0;
        private const float ClearPriority = 30f;
        private const double ClearTimeout = 90.0;

        private sealed class Clearing
        {
            public Character Bot;
            public AIObjectiveGetItem Objective;
            public Item Item;
            public double Started;
        }

        private static readonly Dictionary<Fabricator, double> wanted = new Dictionary<Fabricator, double>();
        private static readonly Dictionary<Item, double> seenInOutput = new Dictionary<Item, double>();
        /// <summary>
        /// Our station's fabricators with a batch the crew started (2.20.6): what was in the output before, and what the crew's
        /// batches make there (only that, coming out after, is the crew's).
        /// </summary>
        private static readonly Dictionary<Fabricator, (HashSet<Item> Before, HashSet<Identifier> Makes)> crewBatches =
            new Dictionary<Fabricator, (HashSet<Item>, HashSet<Identifier>)>();
        /// <summary>The crew's batch in our station's fabricator is taken out after this long (nobody else comes for it).</summary>
        private const double StationLeftFor = 10.0;
        private static Clearing clearing;
        private static double nextUpdate, nextStamp;
        private static int cleared;

        public static void Reset()
        {
            wanted.Clear();
            seenInOutput.Clear();
            crewBatches.Clear();
            clearing = null;
            nextUpdate = nextStamp = 0;
            cleared = 0;
            ResetPlayers();
        }

        internal static bool InFabricator(Item item) => item.Container?.GetComponent<Fabricator>() != null;

        /// <summary>Working fabricators at home: the sub's, then our station's while it is joined.</summary>
        internal static List<Fabricator> Fabricators() => Machines().Fabs;

        /// <summary>
        /// Working fabricators and deconstructors at home, in one look at the items (the medic asks for both every ten
        /// seconds): the sub's, then (2.20.6) our station's fabricators while it is joined (<see cref="HomeScope.IsHome"/>).
        /// Deconstructors only the sub's.
        /// </summary>
        internal static (List<Fabricator> Fabs, List<Deconstructor> Decons) Machines()
        {
            var fabs = new List<Fabricator>();
            var stationFabs = new List<Fabricator>();
            var decons = new List<Deconstructor>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Condition <= 0f) { continue; }
                bool sub = WorldState.IsCrewSub(item.Submarine);
                if (!sub && !HomeScope.IsHome(item.Submarine)) { continue; }
                if (item.GetComponent<Fabricator>() is Fabricator fab && fab.InputContainer != null && fab.OutputContainer != null) { (sub ? fabs : stationFabs).Add(fab); }
                else if (sub && item.GetComponent<Deconstructor>() is Deconstructor d && d.InputContainer != null && d.OutputContainer != null) { decons.Add(d); }
            }
            fabs.AddRange(stationFabs);
            return (fabs, decons);
        }

        /// <summary>Which machines go first (lower first; checked by cwp:selftest): the sub's, then our station's, then by distance.</summary>
        internal static int MachineRank(HomePlace place) => place == HomePlace.Station ? 1 : 0;

        /// <summary>
        /// The crew's to take out of a machine (or use) at home: anything on the crew sub, and in our station joined to it
        /// what the crew made there (recorded as the sub's, <see cref="NoteBatch"/>).
        /// </summary>
        internal static bool Ours(Item item) =>
            item != null && (WorldState.IsCrewSub(item.Submarine) || (HomeScope.IsHome(item.Submarine) && HomeScope.Origin(item, quiet: true) == HomePlace.Sub));

        /// <summary>
        /// A batch the crew started (<see cref="AIObjectiveFabricate"/>): in our station's fabricator, what it makes is recorded
        /// as the crew's when it comes out. What already sat in the output (a dweller's, a player's) is the station's and
        /// recorded so now.
        /// </summary>
        internal static void NoteBatch(Fabricator fab, FabricationRecipe recipe)
        {
            if (fab?.Item == null || recipe?.TargetItem == null || HomeScope.PlaceOf(fab.Item.Submarine) != HomePlace.Station) { return; }
            if (!crewBatches.TryGetValue(fab, out var batch))
            {
                batch = (new HashSet<Item>(), new HashSet<Identifier>());
                foreach (var item in fab.OutputContainer.Inventory.AllItems)
                {
                    batch.Before.Add(item);
                    if (!HomeScope.Recorded(item, out _)) { HomeScope.Record(item, HomePlace.Station); }
                }
                crewBatches[fab] = batch;
            }
            batch.Makes.Add(recipe.TargetItem.Identifier);
        }

        /// <summary>
        /// A thing in the output of our station's fabricator is the crew's batch (checked by cwp:selftest): no record yet, not
        /// there when the crew started, and what the crew's batches make.
        /// </summary>
        internal static bool CrewMade(bool recorded, bool wasThere, bool madeByBatch) => !recorded && !wasThere && madeByBatch;

        /// <summary>
        /// Once a second: what the crew's batches put out in our station's fabricators is recorded as the sub's (the
        /// ownership boundary would otherwise make it the station's when taken out) and wanted out soon. A machine is
        /// forgotten once it is idle and empty.
        /// </summary>
        private static void StampBatches(double now)
        {
            if (crewBatches.Count == 0 || now < nextStamp) { return; }
            nextStamp = now + 1.0;
            foreach (var pair in crewBatches.ToList())
            {
                var fab = pair.Key;
                if (fab.Item.Removed) { crewBatches.Remove(fab); continue; }
                var output = fab.OutputContainer.Inventory.AllItems.ToList();
                if (fab.fabricatedItem == null && output.Count == 0) { crewBatches.Remove(fab); continue; }
                foreach (var item in output)
                {
                    if (!CrewMade(HomeScope.Recorded(item, out _), pair.Value.Before.Contains(item), pair.Value.Makes.Contains(item.Prefab.Identifier))) { continue; }
                    HomeScope.Record(item, HomePlace.Sub);
                    seenInOutput[item] = now - (LeftFor - StationLeftFor);
                }
                if (output.Any(Ours) && HomeScope.IsHome(fab.Item.Submarine)) { Want(fab); }
            }
        }

        /// <summary>The output can't take what this recipe makes (finished items left in it).</summary>
        internal static bool OutputBlocked(Fabricator fab, FabricationRecipe recipe) =>
            !fab.OutputContainer.Inventory.CanProbablyBePut(recipe.TargetItem, recipe.OutCondition * recipe.TargetItem.Health);

        /// <summary>
        /// The output still can't take the batch once these ingredients are taken out of it (2.20.5: an ingredient the
        /// medic made first sits in the very output its next batch needs, and would block that batch for good).
        /// </summary>
        internal static bool OutputBlocked(Fabricator fab, FabricationRecipe recipe, ICollection<Item> leaving) =>
            OutputBlocked(fab, recipe) && fab.OutputContainer.Inventory.AllItems.Any(i => !leaving.Contains(i));

        /// <summary>
        /// The fabricators that make this recipe for this bot at all (the recipe known, not used up, the machine usable),
        /// the sub's first (<see cref="MachineRank"/>), nearest first; busy ones too.
        /// </summary>
        internal static List<Fabricator> Makers(List<Fabricator> fabs, FabricationRecipe recipe, Character bot)
        {
            if (recipe.RequiredMoney > 0 || recipe.HideForNonTraitors) { return new List<Fabricator>(); }
            return fabs.Where(f => f.fabricationRecipes.ContainsKey(recipe.RecipeHash) && !f.MissingRequiredRecipe(recipe, bot) && f.Item.IsInteractable(bot) &&
                !(f.fabricationLimits.TryGetValue(recipe.RecipeHash, out int left) && left <= 0))
                .OrderBy(f => MachineRank(HomeScope.PlaceOf(f.Item.Submarine))).ThenBy(f => Vector2.DistanceSquared(f.Item.WorldPosition, bot.WorldPosition)).ToList();
        }

        /// <summary>A job wants this fabricator but its output is full: its finished items get taken out.</summary>
        internal static void Want(Fabricator fab) => wanted[fab] = Timing.TotalTime;

        /// <summary>
        /// The nearest fabricator that makes this recipe for this bot and could start it now: not busy, room in the output.
        /// One that only fails on its output is noted, so its finished items get taken out.
        /// </summary>
        internal static Fabricator FabricatorFor(List<Fabricator> fabs, FabricationRecipe recipe, Character bot)
        {
            var able = Makers(fabs, recipe, bot).Where(f => f.fabricatedItem == null).ToList();
            var free = able.FirstOrDefault(f => !OutputBlocked(f, recipe));
            if (free == null && able.Count > 0) { Want(able[0]); }
            return free;
        }

        /// <summary>Why no fabricator can start this recipe now (for the log), or null.</summary>
        internal static string WhyNot(List<Fabricator> fabs, FabricationRecipe recipe, Character bot)
        {
            var makers = fabs.Where(f => f.fabricationRecipes.ContainsKey(recipe.RecipeHash)).ToList();
            if (makers.Count == 0) { return "船上沒有能做的製造機"; }
            if (makers.All(f => f.MissingRequiredRecipe(recipe, bot))) { return "還沒學會配方"; }
            if (makers.All(f => !f.Item.IsInteractable(bot))) { return "製造機不能用"; }
            if (makers.All(f => f.fabricatedItem != null)) { return "製造機正在做別的東西"; }
            if (makers.Any(f => f.fabricatedItem == null && OutputBlocked(f, recipe))) { return "製造機輸出格滿了（等人取出）"; }
            return null;
        }

        /// <summary>
        /// Ingredients the bot may use: its own, or loose/stored on our sub and not locked away, own and nearest first.
        /// <paramref name="limit"/>: at most this many of a prefab (0: none; the medical kit keeps what it needs itself).
        /// </summary>
        internal static List<Item> Pool(Character bot, HashSet<ItemPrefab> wanted, IReadOnlyDictionary<ItemPrefab, int> limit = null)
        {
            var list = new List<Item>();
            foreach (var item in Item.ItemList)
            {
                if (wanted.Contains(item.Prefab) && Usable(item, bot)) { list.Add(item); }
            }
            var sorted = list
                .OrderBy(i => i.GetRootInventoryOwner() == bot ? 0 : 1)
                .ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, bot.WorldPosition))
                .ToList();
            if (limit == null || limit.Count == 0) { return sorted; }
            var taken = new Dictionary<ItemPrefab, int>();
            return sorted.Where(i =>
            {
                if (!limit.TryGetValue(i.Prefab, out int most)) { return true; }
                int n = taken.GetValueOrDefault(i.Prefab) + 1;
                taken[i.Prefab] = n;
                return n <= most;
            }).ToList();
        }

        /// <summary>
        /// The bot may use this item as an ingredient: its own, or ours to take aboard and not locked away. What was left
        /// in a fabricator (the player's too) or put out by a deconstructor may be used, though vanilla tags both machines
        /// as not to be taken from. A banned item (medical.xml &lt;Ban&gt;, 2.20.5) never, except to be deconstructed
        /// (<paramref name="salvage"/>: the medic's salvage run, its own rules decide).
        /// </summary>
        internal static bool Usable(Item item, Character bot, bool salvage = false)
        {
            if (item.Removed || item.ParentInventory?.Locked == true || (!salvage && ItemBans.Banned(item.Prefab))) { return false; }
            // The station's property is never an ingredient nor deconstructed (2.20.6 ownership), even carried aboard.
            if (!HomeScope.MaySalvage(HomeScope.SalvageOrigin(item))) { return false; }
            if (item.GetRootInventoryOwner() == bot) { return true; }
            if (!InFabricator(item) && !Salvaged(item) && (!Loadout.IsRestockSource(item, bot, evenBanned: salvage) || Armory.IsLocked(item, bot) || NoTake(item))) { return false; }
            // Stored or lying aboard; in our station only what the crew made in its fabricator (2.20.6).
            return WorldState.IsCrewSub(item.Submarine ?? item.GetRootInventoryOwner()?.Submarine) || (InFabricator(item) && Ours(item));
        }

        /// <summary>In a deconstructor's output: what it made of something.</summary>
        internal static bool Salvaged(Item item) =>
            item.Container?.GetComponent<Deconstructor>() is Deconstructor d && item.ParentInventory == d.OutputContainer?.Inventory;

        /// <summary>
        /// Vanilla's search for an item by identifier or tag skips this one: it sits directly in a container tagged as not
        /// to be taken from (AIObjectiveGetItem.FindTargetItem; every fabricator and deconstructor is tagged so). First
        /// aid, restocking and the blood draw all search that way, so medicine in a machine's output is out of their
        /// reach until someone takes it out by hand (review of 2.20.5: the thiamine the medic had just made stayed in
        /// the medical fabricator while first aid gave up on the patient every minute). The emergency-only tag counts
        /// too: those searches don't steal.
        /// </summary>
        internal static bool NotForTaking(Item item) =>
            item.Container is Item holder && (holder.HasTag(Tags.DontTakeItems) || holder.HasTag(Tags.DontTakeItemsUnlessEmergency));

        private static bool NoTake(Item item)
        {
            for (var parent = item.Container; parent != null; parent = parent.Container)
            {
                if (parent.HasTag(DontTakeItems)) { return true; }
            }
            return false;
        }

        /// <summary>Picks ingredients for one batch; on success they are reserved. Returns the requirements that can't be met.</summary>
        internal static List<FabricationRecipe.RequiredItem> Gather(FabricationRecipe recipe, List<Item> pool, HashSet<Item> reserved, out List<Item> items)
        {
            items = new List<Item>();
            var missing = new List<FabricationRecipe.RequiredItem>();
            var taken = new HashSet<Item>(reserved);
            foreach (var req in recipe.RequiredItems)
            {
                for (int n = 0; n < req.Amount; n++)
                {
                    var item = pool.FirstOrDefault(i => !taken.Contains(i) && req.MatchesItem(i) && req.IsConditionSuitable(i.ConditionPercentage));
                    if (item == null)
                    {
                        missing.Add(req);
                        break;
                    }
                    taken.Add(item);
                    items.Add(item);
                }
            }
            if (missing.Count == 0) { reserved.UnionWith(items); }
            return missing;
        }

        /// <summary>
        /// Another planner's batch or salvage run has this item on its list (2.20.7: the empties' recycling reserves its
        /// materials the same way): a bot's live <see cref="AIObjectiveFabricate"/> with it among its ingredients, or an
        /// <see cref="AIObjectiveSalvage"/> taking it to the deconstructor.
        /// </summary>
        internal static bool Claimed(Item item) => item != null && ClaimedItems().Contains(item);

        /// <summary>Every item <see cref="Claimed"/> now (a new set: the caller may add to it).</summary>
        internal static HashSet<Item> ClaimedItems()
        {
            var claimed = new HashSet<Item>();
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || c.AIController is not HumanAIController ai) { continue; }
                foreach (var objective in ai.ObjectiveManager.Objectives)
                {
                    if (objective is AIObjectiveFabricate f && !f.Started && !f.Abandon) { claimed.UnionWith(f.Ingredients); }
                    if (objective is AIObjectiveSalvage s && !s.Abandon && s.Source != null) { claimed.Add(s.Source); }
                }
            }
            return claimed;
        }

        /// <summary>How many of this item fabricators aboard are making right now.</summary>
        internal static int Making(Identifier item) => Making(Fabricators(), item);

        /// <summary>How many of this item these fabricators are making right now (the list already in hand).</summary>
        internal static int Making(List<Fabricator> fabs, Identifier item) => fabs.Count(f => f.fabricatedItem?.TargetItem?.Identifier == item);

        // ---------------------------------------------------------------- clearing a blocked output

        private static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = Timing.TotalTime;
            StampBatches(now);
            Listen(now);
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            Follow(now);
            if (clearing != null || !WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded) { return; }
            foreach (var (fab, at) in wanted.ToList())
            {
                if (now - at > WantedFor || fab.Item.Removed) { wanted.Remove(fab); continue; }
                if (fab.fabricatedItem != null || Character.CharacterList.Any(c => c.SelectedItem == fab.Item)) { continue; }
                var item = fab.OutputContainer.Inventory.AllItems.FirstOrDefault();
                // Our station's own things in its fabricator stay where they are (the crew takes out only what it made there).
                if (item == null || !Ours(item)) { wanted.Remove(fab); continue; }
                if (!seenInOutput.TryGetValue(item, out double since)) { seenInOutput[item] = since = now; }
                if (now - since < LeftFor) { continue; }
                if (TryClear(fab, item, now)) { return; }
            }
        }

        private static bool TryClear(Fabricator fab, Item item, double now)
        {
            // 2.21: the common part (available, busy at the clearing's rank or above) through the roster, the machine's room as the site.
            var need = FreeNeed.Legacy(ClearPriority, FreeClaims.None, FreeFlags.MainSub | FreeFlags.AllowOrdered, fab.Item.CurrentHull);
            var bot = Character.CharacterList
                .Where(c => c.IsBot && Config.IsManagedBot(c) && c.AIController is HumanAIController ai &&
                    RosterSweep.Free(c, need, "Fabrication.TryClear", WorldState.IsAvailable(c) &&
                        (ai.ObjectiveManager.CurrentObjective is not AIObjective o || o is AIObjectiveIdle || o.Priority < ClearPriority)) &&
                    Loadout.AtHome(c) && c.CurrentHull != null && HomeScope.WhyNotAt(c, fab.Item.Submarine, HomeWork.Upkeep, false, quiet: true) == null &&
                    c.Inventory is CharacterInventory inv && inv.CanBePut(item) && fab.Item.IsInteractable(c))
                .OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, fab.Item.WorldPosition)).FirstOrDefault();
            // 2.22.1: never a player's fresh output (the logged 60-s grab of a player's gel): the take gate decides (TakeGate.May).
            if (bot?.AIController is not HumanAIController bai || !TakeGate.May(item, bot, Audit.Mechanism.Stock)) { return false; }
            var manager = bai.ObjectiveManager;
            var objective = new AIObjectiveGetItem(bot, item, manager, equip: false) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false };
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Craft, $"取出{item.Name}", ClearPriority, Cond.Peace));
            if (!manager.Objectives.Contains(objective)) { return false; }
            var started = new Clearing { Bot = bot, Objective = objective, Item = item, Started = now };
            clearing = started;
            // 2.21: an Errand lease; its expiry is the clearing's own timeout, now.
            RosterSweep.Claim(bot, ErrandSource.Clearing, fab.Item.ID, $"清製造機@{fab.Item.Name}", "Fabrication", WorkClass.Upkeep, fab.Item.CurrentHull, objective,
                held: () => clearing == started, lapse: () => started.Started = double.NegativeInfinity);
            DebugConsole.NewMessage($"[CWP 製造] {bot.Name}：{fab.Item.Name} 的輸出格放著 {item.Name} {now - seenInOutput[item]:0} 秒沒人拿，擋住要做的東西 → 取出來收好", Color.LightBlue);
            return true;
        }

        private static void Follow(double now)
        {
            if (clearing == null) { return; }
            var c = clearing;
            var manager = (c.Bot.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && !c.Bot.IsDead && manager.Objectives.Contains(c.Objective) && !c.Objective.IsCompleted && !c.Objective.Abandon;
            if (running && now - c.Started < ClearTimeout) { return; }
            if (running) { manager.Objectives.Remove(c.Objective); }
            bool got = !c.Item.Removed && c.Item.GetRootInventoryOwner() == c.Bot;
            if (got) { cleared++; }
            seenInOutput.Remove(c.Item);
            DebugConsole.NewMessage($"[CWP 製造] {c.Bot.Name}：{(got ? $"取出 {c.Item.Name}，等一下收進櫃子" : $"沒取出 {c.Item.Name}")}", got ? Color.LightGreen : Color.Orange);
            clearing = null;
        }

        public static string Summary() =>
            $"製造管理：清出輸出格 {cleared} 次{(clearing != null ? $"｜{clearing.Bot.Name} 正在取出 {clearing.Item.Name}" : "")}{(wanted.Count > 0 ? $"｜等清空的製造機 {wanted.Count} 台" : "")}";
    }
}
