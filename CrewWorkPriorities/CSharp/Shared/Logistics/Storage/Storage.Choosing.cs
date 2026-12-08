using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Choosing the container something is put into.</summary>
    internal static partial class Storage
    {
        /// <summary>Vanilla's label score for putting <paramref name="item"/> into <paramref name="container"/> (0 = can't).</summary>
        private static float Label(ItemContainer container, Item item, Character character)
        {
            if (container == null || !container.Item.HasAccess(character) || !container.Inventory.CanBePut(item)) { return 0f; }
            var root = container.Item.RootContainer ?? container.Item;
            if (root.GetComponent<Fabricator>() != null || root.GetComponent<Deconstructor>() != null) { return 0f; }
            if (!container.ShouldBeContained(item, out bool restricted)) { return 0f; }
            if (restricted) { return 10f; }
            if (item.IsContainerPreferred(container, out bool defined, out bool secondary)) { return !defined ? 1f : secondary ? 2f : 5f; }
            if (defined) { return container.Item.HasTag(Tags.FallbackLocker) ? 0.5f : 0f; }
            return 1f;
        }

        /// <summary>The label of the container an item already sits in (no room needed: it's in there).</summary>
        private static float LabelHere(ItemContainer container, Item item)
        {
            if (container == null || !container.ShouldBeContained(item, out bool restricted)) { return 0f; }
            if (restricted) { return 10f; }
            if (item.IsContainerPreferred(container, out bool defined, out bool secondary)) { return !defined ? 1f : secondary ? 2f : 5f; }
            if (defined) { return container.Item.HasTag(Tags.FallbackLocker) ? 0.5f : 0f; }
            return 1f;
        }

        private static float ZoneFactor(Box box, Zone want)
        {
            var have = box?.Zone ?? Zone.None;
            if (want == Zone.None) { return have == Zone.None ? 1f : 0.8f; }
            if (have == want) { return 4f * box.Near; }
            if (Fallback(want, have)) { return 2f; }
            return have == Zone.None ? 1f : 0.5f;
        }

        /// <summary>The same item already in there (stacks, and that's where people look), else the same zone's things.</summary>
        private static float KindFactor(ItemContainer container, Item item, Zone want)
        {
            bool sameZone = false, other = false;
            foreach (var it in container.Inventory.AllItems)
            {
                if (it == item) { continue; }
                if (it.Prefab == item.Prefab) { return 2f; }
                if (want != Zone.None && ZoneOf(it.Prefab) == want) { sameZone = true; }
                else { other = true; }
            }
            if (sameZone) { return 1.5f; }
            return other && want != Zone.None ? 0.7f : 1f;
        }

        private static Box BoxOf(Item container)
        {
            var root = container.RootContainer ?? container;
            return boxes.TryGetValue(root, out var box) ? box : null;
        }

        /// <summary>
        /// What vanilla's search would accept as a container to walk to, and the ownership boundary allows for a thing of
        /// <paramref name="origin"/> (<see cref="HomeScope.MayStore(HomePlace, Item)"/>: never the other home place's, never
        /// Home &amp; Harbor's machines or pens). <paramref name="place"/>: a container of that home place (the carry-back)
        /// instead of one where the item is now.
        /// </summary>
        private static bool Searchable(Item i, Character character, Item item, IEnumerable<Item> ignored, HomePlace origin, HomePlace? place = null)
        {
            if (!HomeScope.MayStore(origin, i)) { return false; }
            if (i == item || i.RootContainer == item || i.Removed || i.Illegitimate) { return false; }
            // A duffel bag left on the floor is to be emptied (the floor sweep does), never filled.
            if (i.HasTag(DespawnContainer) || (i.RootContainer?.HasTag(DespawnContainer) ?? false)) { return false; }
            if (!i.IsInteractable(character) || (ignored != null && ignored.Contains(i))) { return false; }
            if (i.Submarine == null || !character.IsAllowedToInteractWithItemsOnSub(i.Submarine) || i.CurrentHull == null || i.Condition <= 0f) { return false; }
            // Not into a burning room or the flames' reach (the floor sweep's rule): live run 128, a spent fuel rod was taken to
            // the storage in the burning reactor room and the bot was caught in the flames there.
            if (i.CurrentHull.FireSources.Count > 0 || FireSafety.InDanger(i.WorldPosition, FireSafety.Settings.Standoff, i.CurrentHull)) { return false; }
            // Nor into the reach of something that irradiates (Hazards, 2.20.1: 119 trips to the cabinets next to a fuel rod).
            if (Hazards.KeepsOut(character, i.WorldPosition, i.CurrentHull)) { return false; }
            if (place is HomePlace wanted)
            {
                var here = character.Submarine;
                if (HomeScope.PlaceOf(i.Submarine) != wanted || here == null || (i.Submarine != here && !here.IsConnectedTo(i.Submarine))) { return false; }
            }
            else
            {
                var sub = item.Submarine ?? character.Submarine;
                if (sub != null && !sub.IsEntityFoundOnThisSub(i, includingConnectedSubs: true)) { return false; }
            }
            if (character.IsItemTakenBySomeoneElse(i)) { return false; }
            var owner = i.GetRootInventoryOwner();
            if (owner is Character) { return false; }
            return owner is not Item ownerItem || ownerItem.IsInteractable(character);
        }

        private static float Score(Item container, ItemContainer component, Item item, Character character, Zone want, bool withDistance)
        {
            float label = Label(component, item, character);
            if (label <= 0f) { return 0f; }
            var box = BoxOf(container);
            float score = label * ZoneFactor(box, want) * KindFactor(component, item, want) * (box?.Mobile == true ? 0.5f : 1f) * RefillFactor(container, item);
            if (withDistance)
            {
                var root = container.GetRootInventoryOwner() ?? container;
                score *= AIObjective.GetDistanceFactor(character.WorldPosition, root.WorldPosition, 0f, 5f, 10000f);
            }
            return score;
        }

        /// <summary>
        /// Prefix of the static <see cref="HumanAIController.FindSuitableContainer(Character, Item, List{Item}, ref int, out Item)"/>
        /// (vanilla cleanup, tidying and unequipping all go through it): for managed bots aboard our sub the zone decides
        /// among the containers vanilla would accept. Picks at once instead of vanilla's 100 items per frame. The ownership
        /// boundary comes first, before any way back to vanilla (a lint keeps it so): a thing of the other home place is
        /// "searched, nothing here" whatever &lt;Storage&gt; says (<see cref="Ownership.Refuses"/>, its own guard runs ahead too).
        /// </summary>
        public static bool FindContainerPrefix(Character character, Item containableItem, List<Item> ignoredItems, ref int itemIndex, ref Item suitableContainer, ref bool __result)
        {
            try
            {
                if (Ownership.Refuses(character, containableItem))
                {
                    suitableContainer = null;
                    __result = true;
                    return false;
                }
                if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority || character == null || containableItem == null) { return true; }
                if (!Config.IsManagedBot(character) || character.AIController is not HumanAIController ai || !WorldState.IsCrewSub(character.Submarine)) { return true; }
                double now = Timing.TotalTime;
                var want = ZoneOf(containableItem.Prefab);
                var best = Pick(character, containableItem, ignoredItems, out bool loose);
                if (best == null) { return true; }
                // Through Compat: FindPath's signature differs between the game LuaCs compiles against and the one running.
                if (Compat.FindPath(ai.PathSteering?.PathFinder, character.SimPosition, Submarine.GetRelativeSimPosition(character, best), character.Submarine,
                    "CWP storage", node => node.Waypoint.CurrentHull != null, character.CurrentHull) is SteeringPath path && path.Unreachable)
                {
                    ignoredItems?.Add(best);
                    itemIndex = 0;
                    suitableContainer = null;
                    __result = false;
                    return false;
                }
                suitableContainer = best;
                __result = true;
                if (containableItem.HasTag(PlacedTag)) { containableItem.RemoveTag(PlacedTag); }
                LogDecision(character, containableItem, best, want, now, loose);
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("Storage.FindContainer", e);
                return true;
            }
        }

        /// <summary>Where a managed bot would put the item away (its zone's labelled spot first, else a general cabinet); null if nowhere.</summary>
        internal static Item ContainerFor(Character character, Item item, List<Item> ignored = null) =>
            Settings.Enabled && character != null && item != null ? Pick(character, item, ignored, out _) : null;

        /// <summary>
        /// A container of home place <paramref name="place"/> for the item, wherever the bot stands now (the carry-back: back
        /// to the place it came from). Not tied to &lt;Storage enabled&gt;: the ownership boundary is always on.
        /// </summary>
        internal static Item ContainerIn(Character character, Item item, HomePlace place) =>
            character != null && item != null && place != HomePlace.Away ? Pick(character, item, null, out _, place) : null;

        private static Item Pick(Character character, Item containableItem, List<Item> ignoredItems, out bool loose, HomePlace? place = null)
        {
            EnsureMap(Timing.TotalTime);
            var want = ZoneOf(containableItem.Prefab);
            var origin = HomeScope.Origin(containableItem);
            Item best = null;
            float bestScore = 0f;
            foreach (var i in Item.ContainerItems)
            {
                if (i.GetComponent<ItemContainer>() is not ItemContainer component || !Searchable(i, character, containableItem, ignoredItems, origin, place)) { continue; }
                float score = Score(i, component, containableItem, character, want, withDistance: true);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = i;
                }
            }
            // Nothing its labels accept (its own cabinets locked, full or missing on this sub): vanilla would drop it on
            // the floor or give up. Any general cabinet of ours that physically takes it, the item's zone first.
            loose = false;
            if (best == null)
            {
                foreach (var box in boxes.Values)
                {
                    if (!Searchable(box.Item, character, containableItem, ignoredItems, origin, place)) { continue; }
                    float score = LooseScore(box, containableItem, character, want);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = box.Item;
                        loose = true;
                    }
                }
            }
            return best;
        }

        /// <summary>
        /// A general cabinet (not a device, not a gun rack or suit locker meant for something else) that takes the item
        /// although its labels don't list it: a tenth of a labelled spot, by zone, kind and distance.
        /// </summary>
        private static float LooseScore(Box box, Item item, Character character, Zone want)
        {
            var component = box.Container;
            if (component == null || box.Item.Removed || !box.Item.HasAccess(character) || !component.Inventory.CanBePut(item)) { return 0f; }
            if (!component.ShouldBeContained(item, out _)) { return 0f; }
            var (deviceZone, _) = DeviceZone(box.Item);
            if (deviceZone != Zone.None && deviceZone != want) { return 0f; }
            float score = 0.1f * ZoneFactor(box, want) * KindFactor(component, item, want) * (box.Mobile ? 0.5f : 1f) * RefillFactor(box.Item, item);
            return score * AIObjective.GetDistanceFactor(character.WorldPosition, box.Item.WorldPosition, 0f, 5f, 10000f);
        }

        private static void LogDecision(Character character, Item item, Item container, Zone want, double now, bool loose = false)
        {
            if (decisionLogged.TryGetValue(item, out double last) && now - last < DecisionLogHold) { return; }
            if (decisionLogged.Count > 512) { decisionLogged.Clear(); }
            decisionLogged[item] = now;
            var box = BoxOf(container);
            string zone = box == null || box.Zone == Zone.None ? "未分區" : Name(box.Zone);
            string kind = want == Zone.None ? "" : $"（屬於{Name(want)}）";
            string refill = NeedsRefill(item, out bool battery) && IsRefiller(container, battery) ? (battery ? "，去充電" : "，去充氣") : "";
            string why = loose ? "，它專用的櫃子都滿了或打不開，先放一般櫃子" : "";
            DebugConsole.NewMessage($"[CWP 收納] {character.Name} 要收 {item.Name}{kind} → {container.Name} @ {HullName(container.CurrentHull)}（{zone}{refill}{why}）", Color.LightGreen);
        }
    }
}
