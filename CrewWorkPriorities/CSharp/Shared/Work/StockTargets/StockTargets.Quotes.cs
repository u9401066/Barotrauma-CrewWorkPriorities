using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Match equipment to the owner's profile, then price one feasible batch above all protected stock.</summary>
    internal static partial class StockTargets
    {
        private static int Value(ItemPrefab p, int quality) => (p.DefaultPrice?.Price ?? 0) + 50 * quality;
        private static int Rank(GearEntry e, ItemPrefab p) => Array.FindIndex(e.Items, id => p.Identifier == id || p.Tags.Contains(id));

        /// <summary>Compare only a guaranteed base quality, never the possible talent roll.</summary>
        internal static bool Better(bool same, bool byValue, int rank, int oldRank, int value, int oldValue, int quality, int oldQuality)
            => same ? quality > oldQuality : byValue ? value > oldValue : rank >= 0 && rank < oldRank;

        internal static bool Improves(GearEntry e, Item old, ItemPrefab candidate, int quality, Character owner)
        {
            if (!e.FitsTool(candidate)) { return false; }
            if (old == null) { return true; }
            if (!e.Upgrade) { return false; }
            if (e.ReferenceWork != 0f)
            {
                return Loadout.ToolScore(e, candidate, quality) > Loadout.ScoreItem(e, old, owner) + 0.01f;
            }
            if (!e.PreferValue && Toolkit.IsFor(e) && Rank(e, candidate) == Rank(e, old.Prefab))
            {
                return Toolkit.Extra(owner, candidate) > Toolkit.Extra(owner, old.Prefab) + 0.01f;
            }
            return Better(old.Prefab == candidate, e.PreferValue, Rank(e, candidate), Rank(e, old.Prefab),
                Value(candidate, quality), Value(old.Prefab, old.Quality), quality, old.Quality);
        }

        private static bool GearCandidate(GearEntry e, ItemPrefab prefab)
        {
            var f = ItemCatalog.Of(prefab);
            if (!e.FitsTool(prefab) || (Precious.IsProtectedType(prefab) && !e.Items.Contains(prefab.Identifier)) ||
                f == null || f.IsMedicine || f.Poisonous || f.Battery || f.Oxygen || f.WeldingFuel || f.TurretAmmo ||
                f.Diving || ItemBans.Banned(prefab) || prefab.FabricationRecipes.Count == 0) { return false; }
            return e is WearEntry || f.ToolTags.Count > 0 || f.Weapon?.IsWeapon == true || f.MeleeHit > 0 ||
                e.Fill.Length > 0 || e.Upgrade;
        }

        /// <summary>Look up mod tools by their configured tag once per catalogue, even when none exist aboard.</summary>
        private static IEnumerable<ItemPrefab> Choices(GearEntry e)
        {
            var p = Mine.production;
            if (p.Catalog != ItemCatalog.Version)
            {
                p.Catalog = ItemCatalog.Version;
                p.ByTag.Clear();
            }
            var seen = new HashSet<ItemPrefab>();
            foreach (var id in e.Items)
            {
                if (ItemPrefab.Prefabs.TryGet(id, out var direct) && seen.Add(direct) && GearCandidate(e, direct)) { yield return direct; }
                if (!p.ByTag.TryGetValue(id, out var choices))
                {
                    p.ByTag[id] = choices = ItemCatalog.All.Select(f => f.Prefab).Where(i => i.Tags.Contains(id) && i.FabricationRecipes.Count > 0).ToList();
                }
                foreach (var prefab in choices)
                {
                    if (seen.Add(prefab) && GearCandidate(e, prefab)) { yield return prefab; }
                }
            }
        }

        /// <summary>Equipment only. The ordinary loadout and exchange paths have first refusal on usable stock.</summary>
        private static bool NeedGear(Character owner, GearEntry e, out Item old)
        {
            old = null;
            if (e.Items.Length == 0 || e.Treats.Length != 0 || e.Priority <= 0 || !WorldState.Holds(e.When)) { return false; }
            var worn = e as WearEntry;
            if (worn != null)
            {
                var current = Loadout.WornItem(owner, worn);
                if (current != null && (Tidy.IsGiven(current, owner) || Pockets.ReservedForDuty(owner, current))) { return false; }
                if (current != null && (DivingGear.IsDivingGear(current) || current.OwnInventory != null || (!e.Matches(current) && !worn.Replace))) { return false; }
                if (e.Matches(current)) { old = current; }
                if (owner.Inventory.FindAllItems(e.Matches, recursive: true).Any(i => i != current && i.Condition > 0 && worn.FitsSlot(i))) { return false; }
            }
            else
            {
                if (e is not CarryEntry c || c.Count != 1) { return false; }
                old = owner.Inventory.FindAllItems(e.Matches, recursive: true).Where(i => i.Condition > 0)
                    .OrderByDescending(i => Loadout.ScoreItem(e, i, owner)).ThenByDescending(i => i.Quality).FirstOrDefault();
            }
            if (old != null && (!e.Upgrade || Tidy.IsGiven(old, owner) ||
                (worn == null && !Pockets.CanOffer(owner, old)))) { return false; }
            var items = new List<Item>();
            ItemScan.For(e, false, items);
            foreach (var i in items)
            {
                if (!e.Matches(i) || i.Condition <= 0 || i.GetRootInventoryOwner() == owner || (worn != null && !worn.FitsSlot(i))) { continue; }
                if (SupplySource.Claimed(i, out _) || Pockets.ReservedForDuty(owner, i)) { continue; }
                if (Loadout.UnsafeLoad(i) || (Precious.IsPrecious(i) && !e.Items.Contains(i.Prefab.Identifier))) { continue; }
                if (Improves(e, old, i.Prefab, i.Quality, owner) && Loadout.MayFetch(i, owner, exchange: true) && !BulkHaul.Claims(i) &&
                    !Outfit.IsReserved(i, owner) && !Armory.IsLocked(i, owner) && !Fabrication.PlayerMade(i) && TakeGate.Judge(i) == PlayerFirstVerdict.Free) { return false; }
            }
            return true;
        }

        internal static Batch Equipment(Character owner, List<Character> crew, double now)
        {
            if (!GearOn || !Aboard(owner) || Occupied(owner) || Config.GetProfile(owner) is not Profile profile) { return null; }
            var wishes = Mine.production.Wishes;
            var fabs = OurFabs();
            var free = FreeMachines(fabs);
            if (free.Count == 0) { return null; }
            foreach (var entry in profile.Carry.Cast<GearEntry>().Concat(profile.Wear).OrderByDescending(e => e.Priority))
            {
                var q = new Batch { Owner = owner, Entry = entry };
                if (!wishes.Ready(owner.ID, entry.Key, null, now) || !NeedGear(owner, entry, out q.Old)) { continue; }
                var options = Choices(entry);
                if (entry.ReferenceWork != 0f) { options = options.OrderByDescending(p => Loadout.ToolScore(entry, p, 0)); }
                else if (entry.PreferValue) { options = options.OrderByDescending(p => Value(p, 0)); }
                foreach (var product in options)
                {
                    // A lower-ranked substitute must not bypass a declined item or a preferred item already on its way.
                    if (!wishes.Ready(owner.ID, entry.Key, product.Identifier.Value, now) ||
                        wishes.Listed(product.Identifier.Value) || SupplyPending(product, now)) { break; }
                    foreach (var recipe in product.FabricationRecipes.Values)
                    {
                        q.Recipe = recipe;
                        if (!IndependentRuns(q, fabs)) { break; }
                        if (Quote(q, free, crew, null)) { return q; }
                    }
                }
            }
            return null;
        }

        private static List<Fabricator> FreeMachines(List<Fabricator> fabs) =>
            fabs.Where(f => !Mine.production.Active.Any(a => a.Fab == f) && WorldState.IsCrewSub(f.Item.Submarine) && !jobs.ContainsKey(CraftKey(f)) && WhyBusy(f, GameClock.Now, out _) == null).ToList();

        /// <summary>Unknown production might already cover this need. Only discount an identified, single-piece run for someone else.</summary>
        private static bool IndependentRuns(Batch q, List<Fabricator> fabs)
        {
            foreach (var fab in fabs)
            {
                if (fab.fabricatedItem is not FabricationRecipe recipe || recipe.TargetItem != q.Product) { continue; }
                if (!SingleGear(q) || fab.amountRemaining > 1 || !Mine.production.Active.Any(a =>
                    a.Owner != q.Owner && a.Fab == fab && a.Recipe == recipe && a.Maker == fab.user &&
                    a.Run?.Started == true && a.Output == null && SingleGear(a) && a.Version == Config.Version && GameClock.Now < a.Until))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool Eligible(Batch q, Character bot)
        {
            if (!Aboard(bot) || (q.Medical && !MedicalCrafting.CanReview(bot)) || !CanMake(q.Fab, q.Recipe, bot)) { return false; }
            return q.Entry == null || Fabricator.GetFabricatedItemQuality(q.Recipe, bot).Quality >= q.Quality;
        }

        private static bool Quote(Batch q, List<Fabricator> free, IEnumerable<Character> crew, Dictionary<ItemPrefab, int> limits)
        {
            if (q.Recipe.OutCondition <= 0 || q.Recipe.RequiredMoney > 0 || q.Recipe.HideForNonTraitors || ItemBans.Banned(q.Product)) { return false; }
            foreach (var fab in free)
            {
                q.Fab = fab;
                q.Quality = 0;
                if (!Vacant(Mine.production, q) || !fab.fabricationRecipes.ContainsKey(q.Recipe.RecipeHash)) { continue; }
                foreach (var bot in crew.OrderByDescending(b => b == q.Owner))
                {
                    if (!Eligible(q, bot)) { continue; }
                    int quality = q.Entry == null ? 0 : Fabricator.GetFabricatedItemQuality(q.Recipe, bot).Quality;
                    if (q.Entry != null && !Improves(q.Entry, q.Old, q.Product, quality, q.Owner)) { continue; }
                    var items = PartsFor(q, bot, limits);
                    if (items == null || !CanFollowWithGun(q, items, crew)) { continue; }
                    q.Quality = quality;
                    q.Parts = items.GroupBy(i => i.Prefab).ToDictionary(g => g.Key, g => g.Count());
                    return true;
                }
            }
            return false;
        }

        /// <summary>Protect medical, mission and life-critical supplies. A yes never grants the player-order exemptions.</summary>
        private static List<Item> PartsFor(Batch q, Character bot, Dictionary<ItemPrefab, int> limits, List<Item> exclude = null)
        {
            int keep = !q.Medical && StockLedger.PlansAtSea ? (int)Math.Round(Fixes.SeaKeep.Value) : 0;
            var floors = new Dictionary<Identifier, int>(lifeReserve);
            foreach (var (p, n) in MedicalCrafting.Reserved(MedicalKnowledge.Kit()))
            {
                floors[p.Identifier] = Math.Max(floors.GetValueOrDefault(p.Identifier), n);
            }
            foreach (var id in q.Recipe.RequiredItems.SelectMany(r => r.ItemPrefabs).Select(p => p.Identifier))
            {
                floors[id] = Math.Max(floors.GetValueOrDefault(id), keep);
            }
            var claimed = Fabrication.ClaimedItems();
            AddOrderClaims(claimed, q);
            if (exclude != null) { claimed.UnionWith(exclude); }
            var pool = PoolFor(bot, q.Recipe, floors, claimed, q.Entry != null);
            var missionGoods = MedicalCrafting.MissionGoods();
            pool.RemoveAll(i => MedicalCrafting.MissionItem(i.Illegitimate, i.IgnoreByAI(bot), missionGoods.Contains(i.Prefab.Identifier)) ||
                q.Unreachable.Contains(i) || i == q.Old || Outfit.IsReserved(i, bot) || bot.HasEquippedItem(i) || Armory.IsLocked(i, bot));
            if (q.Armament != null) { pool.RemoveAll(i => !ArmoryPart(i, bot)); }
            if (limits != null) { pool = pool.GroupBy(i => i.Prefab).SelectMany(g => g.Take(limits.GetValueOrDefault(g.Key, int.MaxValue))).ToList(); }
            if (q.Parts != null) { pool.RemoveAll(i => !q.Parts.ContainsKey(i.Prefab)); }
            var missing = Fabrication.Gather(q.Recipe, pool, claimed, out var items);
            if (missing.Count != 0 || items.Count == 0 || Fabrication.OutputBlocked(q.Fab, q.Recipe, items)) { return null; }
            if (q.Parts != null && q.Parts.Any(k => items.Count(i => i.Prefab == k.Key) != k.Value)) { return null; }
            return items;
        }

        private static bool Unchanged(Batch q, out Dictionary<ItemPrefab, int> limits, Character maker = null)
        {
            limits = null;
            if (!Current(q) || q.Fab.Item.Removed || q.Fab.Item.Condition <= 0 || !WorldState.IsCrewSub(q.Fab.Item.Submarine) ||
                WhyBusy(q.Fab, GameClock.Now, out _) != null || jobs.ContainsKey(CraftKey(q.Fab))) { return false; }
            var fabs = OurFabs();
            if (!IndependentRuns(q, fabs)) { return false; }
            if (q.Armament != null) { return StillNeedsArms(q); }
            if (!q.Medical)
            {
                return !SupplyPending(q.Product, GameClock.Now) && GearNeeded(q);
            }
            var match = MedicalCrafting.PortBatches(maker ?? q.Owner, fabs, q.Product).FirstOrDefault(t => t.Recipe.RecipeHash == q.Recipe.RecipeHash);
            limits = match.Limits;
            return limits != null && match.Need == q.Need && match.Have == q.Have;
        }

        /// <summary>Demand and reserves can change during the walk. Ignore this trip's own claim, never another batch's.</summary>
        private static bool AtMachine(Batch q, Character bot, List<Item> items)
        {
            if (PlayerAt(q.Fab.Item) || PlayerTouch.Since(q.Fab.Item, GameClock.Now) < Fixes.PlayerHold.Value ||
                !Fabrication.InputFree(q.Fab) || !q.Fab.HasPower || !WorldState.IsCrewSub(q.Fab.Item.Submarine)) { return false; }
            var fabs = OurFabs();
            if (!IndependentRuns(q, fabs)) { return false; }
            if (q.Medical)
            {
                var stock = MedicalCrafting.PortKit(fabs).FirstOrDefault(t => t.Item == q.Product.Identifier);
                if (stock.Have != q.Have || stock.Need != q.Need) { return false; }
            }
            else if (q.Armament != null)
            {
                if (!StillNeedsArms(q) || items.Any(i => i.Removed || i.Illegitimate || i.IsSalvageMissionItem ||
                    i.GetRootInventoryOwner() != bot || i.OrderedToBeIgnored || SupplySource.Claimed(i, out _) ||
                    Fabrication.PlayerMade(i) || Outfit.IsReserved(i, bot) || Armory.IsLocked(i, bot))) { return false; }
            }
            else
            {
                if (SupplyPending(q.Product, GameClock.Now) || !GearNeeded(q)) { return false; }
                var mission = MedicalCrafting.MissionGoods();
                if (q.Maker != bot || q.Run == null || items.Any(i => !GearPart(i, bot, true, q.Run) || MedicalCrafting.MissionItem(i.Illegitimate,
                    i.OrderedToBeIgnored, mission.Contains(i.Prefab.Identifier)))) { return false; }
            }
            var claimed = Fabrication.ClaimedItems();
            claimed.ExceptWith(items);
            AddOrderClaims(claimed, q);
            var kit = MedicalCrafting.Reserved(MedicalKnowledge.Kit());
            foreach (var (p, n) in q.Parts)
            {
                int reserve = Math.Max(kit.GetValueOrDefault(p), lifeReserve.GetValueOrDefault(p.Identifier));
                if (!q.Medical && StockLedger.PlansAtSea) { reserve = Math.Max(reserve, (int)Math.Round(Fixes.SeaKeep.Value)); }
                if (reserve <= 0) { continue; }
                int left = Materials(p.Identifier).Count(i => !items.Contains(i) && !claimed.Contains(i) && Fabrication.Usable(i, bot) &&
                    TakeGate.Judge(i) == PlayerFirstVerdict.Free && !Fabrication.PlayerMade(i) &&
                    (q.Entry == null || GearPart(i, bot, false)));
                if (left < reserve) { return false; }
            }
            return Fabrication.Gather(q.Recipe, items, claimed, out var actual).Count == 0 && actual.Count == items.Count;
        }

        /// <summary>Routine planners can exclude the concrete items pledged between approval and pickup.</summary>
        internal static void AddOrderClaims(HashSet<Item> claimed) => AddOrderClaims(claimed, null);

        /// <summary>Cover the gap between approval and a worker's first trip. The next worker may substitute equivalent free parts.</summary>
        private static void AddOrderClaims(HashSet<Item> claimed, Batch except)
        {
            foreach (var order in Mine.production.Active)
            {
                if (order == except) { continue; }
                if (order.Output != null)
                {
                    claimed.Add(order.Output);
                    claimed.UnionWith(order.Outputs);
                }
                else if (order.Pledged != null) { claimed.UnionWith(order.Pledged); }
            }
        }

        private static bool Confirm(Batch q, bool approve = false)
        {
            if (!Unchanged(q, out var limits)) { return false; }
            var crew = Crafters();
            foreach (var bot in crew)
            {
                if ((q.Medical && bot != q.Owner) || !Eligible(q, bot)) { continue; }
                var items = PartsFor(q, bot, limits);
                if (items == null || !CanFollowWithGun(q, items, crew)) { continue; }
                if (approve) { q.Pledged = items; }
                return true;
            }
            return false;
        }
    }
}
