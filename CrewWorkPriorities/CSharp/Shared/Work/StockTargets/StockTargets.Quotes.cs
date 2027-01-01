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

        private static bool Improves(GearEntry e, Item old, ItemPrefab candidate, int quality) =>
            old == null || (e.Upgrade && Better(old.Prefab == candidate, e.PreferValue, Rank(e, candidate), Rank(e, old.Prefab),
                Value(candidate, quality), Value(old.Prefab, old.Quality), quality, old.Quality));

        private static bool GearCandidate(GearEntry e, ItemPrefab prefab)
        {
            var f = ItemCatalog.Of(prefab);
            if (f == null || f.IsMedicine || f.Poisonous || f.Battery || f.Oxygen || f.WeldingFuel || f.TurretAmmo ||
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
            if (old != null && !e.Upgrade) { return false; }
            var items = new List<Item>();
            ItemScan.For(e, false, items);
            foreach (var i in items)
            {
                if (!e.Matches(i) || i.Condition <= 0 || i.GetRootInventoryOwner() == owner || (worn != null && !worn.FitsSlot(i))) { continue; }
                if (Improves(e, old, i.Prefab, i.Quality) && Loadout.MayFetch(i, owner, exchange: true) && !BulkHaul.Claims(i) &&
                    !Outfit.IsReserved(i, owner) && !Armory.IsLocked(i, owner) && !Fabrication.PlayerMade(i) && TakeGate.Judge(i) == PlayerFirstVerdict.Free) { return false; }
            }
            return true;
        }

        internal static Batch Equipment(Character owner, List<Character> crew, double now)
        {
            if (!Aboard(owner) || Occupied(owner) || Config.GetProfile(owner) is not Profile profile) { return null; }
            var fabs = OurFabs();
            var free = FreeMachines(fabs);
            if (free.Count == 0) { return null; }
            foreach (var entry in profile.Carry.Cast<GearEntry>().Concat(profile.Wear).OrderByDescending(e => e.Priority))
            {
                var q = new Batch { Owner = owner, Entry = entry };
                if (Mine.production.Later.GetValueOrDefault(q.Key) > now || !NeedGear(owner, entry, out q.Old)) { continue; }
                var options = Choices(entry).Where(p => !Mine.production.Active.Any(a => a.Product == p) && Fabrication.Making(fabs, p.Identifier) == 0);
                if (entry.PreferValue) { options = options.OrderByDescending(p => Value(p, 0)); }
                foreach (var product in options)
                {
                    foreach (var recipe in product.FabricationRecipes.Values)
                    {
                        q.Recipe = recipe;
                        if (Quote(q, free, crew, null)) { return q; }
                    }
                }
            }
            return null;
        }

        private static List<Fabricator> FreeMachines(List<Fabricator> fabs) =>
            fabs.Where(f => !Mine.production.Active.Any(a => a.Fab == f) && WorldState.IsCrewSub(f.Item.Submarine) && !jobs.ContainsKey(CraftKey(f)) && WhyBusy(f, GameClock.Now, out _) == null).ToList();

        private static bool Eligible(Batch q, Character bot)
        {
            if (!Aboard(bot) || (q.Medical && !MedicalCrafting.CanReview(bot)) || !CanMake(q.Fab, q.Recipe, bot)) { return false; }
            return q.Medical || Fabricator.GetFabricatedItemQuality(q.Recipe, bot).Quality >= q.Quality;
        }

        private static bool Quote(Batch q, List<Fabricator> free, IEnumerable<Character> crew, Dictionary<ItemPrefab, int> limits)
        {
            if (q.Recipe.OutCondition <= 0 || q.Recipe.RequiredMoney > 0 || q.Recipe.HideForNonTraitors || ItemBans.Banned(q.Product)) { return false; }
            foreach (var fab in free)
            {
                q.Fab = fab;
                q.Quality = 0;
                if (!fab.fabricationRecipes.ContainsKey(q.Recipe.RecipeHash)) { continue; }
                foreach (var bot in crew.OrderByDescending(b => b == q.Owner))
                {
                    if (!Eligible(q, bot)) { continue; }
                    int quality = q.Medical ? 0 : Fabricator.GetFabricatedItemQuality(q.Recipe, bot).Quality;
                    if (!q.Medical && !Improves(q.Entry, q.Old, q.Product, quality)) { continue; }
                    var items = PartsFor(q, bot, limits);
                    if (items == null) { continue; }
                    q.Quality = quality;
                    q.Parts = items.GroupBy(i => i.Prefab).ToDictionary(g => g.Key, g => g.Count());
                    return true;
                }
            }
            return false;
        }

        /// <summary>Protect medical, mission and life-critical supplies. A yes never grants the player-order exemptions.</summary>
        private static List<Item> PartsFor(Batch q, Character bot, Dictionary<ItemPrefab, int> limits)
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
            var pool = PoolFor(bot, q.Recipe, floors);
            var missionGoods = MedicalCrafting.MissionGoods();
            pool.RemoveAll(i => MedicalCrafting.MissionItem(i.Illegitimate, i.IgnoreByAI(bot), missionGoods.Contains(i.Prefab.Identifier)) ||
                q.Unreachable.Contains(i) || i == q.Old || Outfit.IsReserved(i, bot) || bot.HasEquippedItem(i) || Armory.IsLocked(i, bot));
            if (limits != null) { pool = pool.GroupBy(i => i.Prefab).SelectMany(g => g.Take(limits.GetValueOrDefault(g.Key, int.MaxValue))).ToList(); }
            if (q.Parts != null) { pool.RemoveAll(i => !q.Parts.ContainsKey(i.Prefab)); }
            var missing = Fabrication.Gather(q.Recipe, pool, Fabrication.ClaimedItems(), out var items);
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
            if (Fabrication.Making(fabs, q.Product.Identifier) > 0) { return false; }
            if (!q.Medical)
            {
                return Config.GetProfile(q.Owner) is Profile profile && profile.Carry.Cast<GearEntry>().Concat(profile.Wear).Contains(q.Entry) &&
                    NeedGear(q.Owner, q.Entry, out var old) && old == q.Old && Improves(q.Entry, old, q.Product, q.Quality);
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
            if (Fabrication.Making(fabs, q.Product.Identifier) > 0) { return false; }
            if (q.Medical)
            {
                var stock = MedicalCrafting.PortKit(fabs).FirstOrDefault(t => t.Item == q.Product.Identifier);
                if (stock.Have != q.Have || stock.Need != q.Need) { return false; }
            }
            else if (!NeedGear(q.Owner, q.Entry, out var old) || q.Old != old || !Improves(q.Entry, old, q.Product, q.Quality)) { return false; }
            var claimed = Fabrication.ClaimedItems();
            claimed.ExceptWith(items);
            var kit = MedicalCrafting.Reserved(MedicalKnowledge.Kit());
            foreach (var (p, n) in q.Parts)
            {
                int reserve = Math.Max(kit.GetValueOrDefault(p), lifeReserve.GetValueOrDefault(p.Identifier));
                if (!q.Medical && StockLedger.PlansAtSea) { reserve = Math.Max(reserve, (int)Math.Round(Fixes.SeaKeep.Value)); }
                if (reserve <= 0) { continue; }
                int left = Materials(p.Identifier).Count(i => !items.Contains(i) && !claimed.Contains(i) && Fabrication.Usable(i, bot) &&
                    TakeGate.Judge(i) == PlayerFirstVerdict.Free && !Fabrication.PlayerMade(i));
                if (left < reserve) { return false; }
            }
            return Fabrication.Gather(q.Recipe, items, claimed, out var actual).Count == 0 && actual.Count == items.Count;
        }

        private static bool Confirm(Batch q) => Unchanged(q, out var limits) &&
            Crafters().Any(bot => (!q.Medical || bot == q.Owner) && Eligible(q, bot) && PartsFor(q, bot, limits) != null);
    }
}
