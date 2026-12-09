using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What a spent thing is for: topped up again, recycled at the fabricator, deconstructed, or kept as it is.</summary>
    internal enum EmptyKind { Keep, Refill, Recycle, Scrap }

    /// <summary>
    /// <see cref="Classify"/>: whether an item is an empty, and which way it goes out. Read from the game's content, never
    /// from names: a tank or cell the shelves and docks top up (vanilla's tags), a recycle recipe that takes the item's own
    /// prefab used up (any mod's: requires it with usecondition="false" and a maxcondition of 10 % or less, the item at or
    /// below it), deconstruct output for a thing at 0 %.
    /// </summary>
    internal static partial class Empties
    {
        /// <summary>The highest share (of the item's condition) a recipe may take a "used-up" item at to count as a recycle recipe.</summary>
        internal const float RecycleLine = 0.1f;
        private static readonly Identifier AmmoBoxTag = "ammobox".ToIdentifier();
        private static readonly Identifier PlacedTag = "cwpplayerplaced".ToIdentifier();
        private static readonly Identifier RefillableOxygenTag = "refillableoxygensource".ToIdentifier();
        private static readonly Identifier MobileBatteryTag = "mobilebattery".ToIdentifier();
        private static readonly Identifier MobileContainerTag = "mobilecontainer".ToIdentifier();
        private static readonly Identifier RefuelableTag = "refuelableitem".ToIdentifier();

        /// <summary>Per spent prefab, the recycle recipe that takes it and the requirement it fills (null: none).</summary>
        private static readonly Dictionary<ItemPrefab, (FabricationRecipe Recipe, FabricationRecipe.RequiredItem Spent)?> recycleOf =
            new Dictionary<ItemPrefab, (FabricationRecipe, FabricationRecipe.RequiredItem)?>();
        private static Dictionary<ItemPrefab, List<(FabricationRecipe, FabricationRecipe.RequiredItem)>> recycleIndex;

        /// <summary>A requirement that takes a used-up item as it is (usecondition="false", maxcondition ≤ 10 %).</summary>
        internal static bool IsRecycleRequirement(FabricationRecipe.RequiredItem r) => r != null && !r.UseCondition && r.MaxCondition <= RecycleLine + 0.0001f;

        /// <summary>A recipe that recycles something used up (vanilla's "recycleitem" recipes and any mod's of the same shape).</summary>
        internal static bool IsRecycleRecipe(FabricationRecipe recipe) => recipe != null && recipe.RequiredItems.Any(IsRecycleRequirement);

        /// <summary>
        /// The recycle recipe for this prefab (null: none): one a fabricator makes for nothing (no price, not a traitor's)
        /// whose recycle requirement takes this very prefab, the one that makes the prefab itself first.
        /// </summary>
        internal static (FabricationRecipe Recipe, FabricationRecipe.RequiredItem Spent)? RecycleOf(ItemPrefab prefab)
        {
            if (prefab == null) { return null; }
            if (recycleOf.TryGetValue(prefab, out var known)) { return known; }
            if (recycleIndex == null)
            {
                recycleIndex = new Dictionary<ItemPrefab, List<(FabricationRecipe, FabricationRecipe.RequiredItem)>>();
                foreach (var owner in ItemPrefab.Prefabs)
                {
                    // One mod's odd recipe must not cost every other item its verdict.
                    try
                    {
                        foreach (var recipe in owner.FabricationRecipes?.Values ?? Enumerable.Empty<FabricationRecipe>())
                        {
                            if (recipe.RequiredMoney > 0 || recipe.HideForNonTraitors) { continue; }
                            foreach (var req in recipe.RequiredItems.Where(IsRecycleRequirement))
                            {
                                foreach (var p in req.ItemPrefabs)
                                {
                                    if (!recycleIndex.TryGetValue(p, out var list)) { recycleIndex[p] = list = new List<(FabricationRecipe, FabricationRecipe.RequiredItem)>(); }
                                    list.Add((recipe, req));
                                }
                            }
                        }
                    }
                    catch (Exception e) { ModLog.Error($"Empties.RecycleOf({owner.Identifier})", e); }
                }
            }
            (FabricationRecipe, FabricationRecipe.RequiredItem)? found = null;
            if (recycleIndex.TryGetValue(prefab, out var all) && all.Count > 0)
            {
                found = all.OrderByDescending(x => x.Item1.TargetItemPrefabIdentifier == prefab.Identifier).ThenBy(x => x.Item1.RequiredItems.Length).First();
            }
            recycleOf[prefab] = found;
            return found;
        }

        /// <summary>Tagged as a tank the shelves refill or a cell the docks charge (the prefab's tags, as <see cref="Storage.IsRefillable"/>).</summary>
        private static bool RefillablePrefab(ItemPrefab prefab, out bool battery)
        {
            battery = false;
            if (prefab.Tags.Contains(RefillableOxygenTag)) { return true; }
            battery = prefab.Tags.Contains(MobileBatteryTag);
            return battery;
        }

        /// <summary>
        /// The verdict on a prefab at a condition (%), with the reason in words: the content's part of <see cref="Classify"/>
        /// (the smoke check runs it over every loaded prefab). Ammo boxes are the ammo keeper's, empty blood packs the blood
        /// bank's; a tank or cell below <see cref="Storage.RefillBelow"/> is topped up; a prefab with a recycle recipe goes to
        /// the fabricator once at or below the recipe's line; a thing at 0 % with deconstruct output and no recycle recipe is
        /// scrap by &lt;Empties scrap&gt; ("safe": only by the safe rules, <see cref="SafeScrap"/>; "spent": all of them, 2.20.7).
        /// </summary>
        internal static EmptyKind Verdict(ItemPrefab prefab, float percent, out string why) => Verdict(prefab, percent, out why, Settings.Scrap);

        /// <summary><see cref="Verdict(ItemPrefab, float, out string)"/> under a given &lt;Empties scrap&gt; mode (the smoke check lists "safe").</summary>
        internal static EmptyKind Verdict(ItemPrefab prefab, float percent, out string why, string scrap)
        {
            if (prefab == null) { why = "沒有物品"; return EmptyKind.Keep; }
            if (prefab.Tags.Contains(AmmoBoxTag)) { why = "彈藥箱歸彈藥庫存管"; return EmptyKind.Keep; }
            if (prefab.Identifier == BloodBank.EmptyPack) { why = "空血袋（血庫要用）"; return EmptyKind.Keep; }
            if (RefillablePrefab(prefab, out bool battery))
            {
                if (percent < Storage.RefillBelow) { why = battery ? "要充電" : "要充氣"; return EmptyKind.Refill; }
                why = "是滿的";
                return EmptyKind.Keep;
            }
            var recycle = RecycleOf(prefab);
            if (recycle != null)
            {
                var spent = recycle.Value.Spent;
                if (spent.IsConditionSuitable(percent)) { why = $"用完了（回收配方收 ≤ {spent.MaxCondition * 100f:0}%）"; return EmptyKind.Recycle; }
                why = $"還沒用完（回收配方收 ≤ {spent.MaxCondition * 100f:0}%）";
                return EmptyKind.Keep;
            }
            if (percent <= 0f && prefab.DeconstructItems.Length > 0)
            {
                if (scrap == "spent") { why = "用完了、沒有回收配方，拆掉"; return EmptyKind.Scrap; }
                if (scrap == "safe") { return SafeScrap(prefab, out why) ? EmptyKind.Scrap : EmptyKind.Keep; }
                why = "用完了（scrap=\"off\"，不拆）";
                return EmptyKind.Keep;
            }
            why = "不是空罐";
            return EmptyKind.Keep;
        }

        /// <summary>
        /// Whether the item is an empty and which way it goes: <see cref="Verdict"/> on its prefab and condition, and then the
        /// item itself: what a player put away stays, treasures (&lt;Precious&gt;) stay, a fuel rod the reactors still want to
        /// burn up (<see cref="ReactorFuel.WantsToBurn"/>) is never recycled, and only a plain thing (carried, nothing in it,
        /// not worn, no weapon) is scrapped.
        /// </summary>
        internal static EmptyKind Classify(Item item) => Classify(item, out _);

        /// <summary><see cref="Classify(Item)"/> with the reason in words.</summary>
        internal static EmptyKind Classify(Item item, out string why)
        {
            if (item == null || item.Removed) { why = "不見了"; return EmptyKind.Keep; }
            if (item.HasTag(PlacedTag)) { why = "玩家放的"; return EmptyKind.Keep; }
            if (Precious.IsPrecious(item) || Precious.HasHome(item)) { why = "珍貴工具"; return EmptyKind.Keep; }
            var kind = Verdict(item.Prefab, item.ConditionPercentage, out why);
            if (kind == EmptyKind.Recycle && item.HasTag(ReactorFuel.FuelTag) && ReactorFuel.WantsToBurn(item))
            {
                why = "反應爐還要燒（剩的燃料先燒完）";
                return EmptyKind.Keep;
            }
            if (kind == EmptyKind.Scrap && !Scrappable(item))
            {
                why = "用完了，但不是能隨手拆的東西";
                return EmptyKind.Keep;
            }
            // 2.21.0 g4 (S4, S5): the item itself under the safe rules: no quality, not attached, never a player's.
            if (kind == EmptyKind.Scrap && Settings.Scrap == "safe" && SafeItemWhy(item) is string notSafe)
            {
                why = notSafe;
                return EmptyKind.Keep;
            }
            return kind;
        }

        /// <summary>A thing that may go into the deconstructor as scrap: carried by hand, nothing inside, not worn gear, no weapon, no device.</summary>
        private static bool Scrappable(Item item) =>
            item.GetComponent<Pickable>() != null && item.GetComponent<Wearable>() == null && item.GetComponent<Repairable>() == null &&
            !Weapons.IsWeapon(item) && (item.OwnInventory == null || item.OwnInventory.IsEmpty()) &&
            !item.Prefab.Category.HasFlag(MapEntityCategory.Medical) && !item.HasTag(Tags.DontTakeItems);

        /// <summary>The recipe recycles <paramref name="prefab"/> and takes it at <paramref name="percent"/> (the smoke check's "a real recipe").</summary>
        internal static bool RecipeTakes(FabricationRecipe recipe, ItemPrefab prefab, float percent) =>
            recipe != null && recipe.RequiredItems.Any(r => IsRecycleRequirement(r) && r.ItemPrefabs.Contains(prefab) && r.IsConditionSuitable(percent));

        /// <summary>
        /// Lying where a spent thing may be taken from for refilling, recycling or the bin: on a floor, in a pocket or a bag,
        /// in storage, or on a shelf/dock; never in a machine it feeds (a reactor, a fabricator at work), nor in someone's gear.
        /// </summary>
        internal static bool Loose(Item item)
        {
            var holder = item?.Container;
            if (item == null || item.Removed) { return false; }
            if (holder == null) { return true; }
            if (holder.GetComponent<Reactor>() != null || holder.GetComponent<Deconstructor>() != null) { return false; }
            // A machine it feeds (generator, oxygen dispenser) or a container tagged not to be taken from.
            if (holder.HasTag(RefuelableTag) || holder.HasTag(Tags.DontTakeItems)) { return holder.GetComponent<Fabricator>() is Fabricator f && f.fabricatedItem == null && item.ParentInventory == f.OutputContainer?.Inventory; }
            if (holder.GetComponent<Fabricator>() is Fabricator fab) { return fab.fabricatedItem == null && item.ParentInventory == fab.OutputContainer?.Inventory; }
            if (Storage.IsStorageLike(holder) || Storage.IsRefillerKind(holder, false) || Storage.IsRefillerKind(holder, true)) { return true; }
            // A bag carried directly (tool belt, ammo belt, backpack, clothes with pockets): what is in it is that one's to put
            // away. Not diving gear: a tank in a mask or suit is in use.
            return holder.ParentInventory is CharacterInventory && !DivingGear.IsDivingGear(holder) &&
                (holder.HasTag(MobileContainerTag) || holder.GetComponent<Wearable>() != null);
        }
    }
}
