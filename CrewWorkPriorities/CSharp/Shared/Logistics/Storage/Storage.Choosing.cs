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
        /// <summary>Vanilla's label score of the container an item sits in (no room needed: it's in there; 0: it doesn't belong).</summary>
        private static float LabelHere(ItemContainer container, Item item)
        {
            if (container == null || !container.ShouldBeContained(item, out bool restricted)) { return 0f; }
            if (restricted) { return 10f; }
            if (item.IsContainerPreferred(container, out bool defined, out bool secondary)) { return !defined ? 1f : secondary ? 2f : 5f; }
            if (defined) { return container.Item.HasTag(Tags.FallbackLocker) ? 0.5f : 0f; }
            return 1f;
        }

        /// <summary>The boat's emergency cabinets, spread over it on purpose.</summary>
        private static readonly Identifier EmergencyCabinet = "supplycab".ToIdentifier();

        /// <summary>
        /// The item lies where the game says it belongs: a container of its first choice, or (2.26.1) an emergency cabinet its labels name at all.
        /// It is neither misplaced nor scattered there, wherever the main cabinet of its kind stands: idle bots emptied every emergency
        /// cabinet of a boat into the one by the dock within five minutes.
        /// </summary>
        private static bool InOwnPlace(ItemContainer container, Item item) =>
            LabelHere(container, item) is float label && (label >= 5f || (label >= 2f && container.Item.HasTag(EmergencyCabinet)));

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
            if (!HomeScope.MayStore(origin, i) || !MayStoreOnCargo(i, item)) { return false; }
            if (i == item || i.RootContainer == item || (ignored != null && ignored.Contains(i)) || !Look.Open(i, character, place)) { return false; }
            if (place != null) { return true; }
            var sub = item.Submarine ?? character.Submarine;
            return sub == null || sub.IsEntityFoundOnThisSub(i, includingConnectedSubs: true);
        }

        /// <summary>
        /// The part of <see cref="Searchable"/> that doesn't depend on the item: the container is there, open to the bot, no bin or
        /// pile of the players', out of the fire and of what irradiates, at <paramref name="place"/> (if given) and within reach.
        /// </summary>
        private static bool OpenTo(Item i, Character character, HomePlace? place)
        {
            if (i.Removed || i.Illegitimate) { return false; }
            // A duffel bag left on the floor is to be emptied (the floor sweep does), never filled.
            if (i.HasTag(DespawnContainer) || (i.RootContainer?.HasTag(DespawnContainer) ?? false)) { return false; }
            // 2.22.1: the players' deconstruct bin is theirs to fill: what a bot put there would be taken apart.
            if (DeconBins.IsBin(i) || (i.RootContainer is Item rootBin && DeconBins.IsBin(rootBin))) { return false; }
            // 2.22.7 (§3.6): the players' sale pile likewise (only its own moves fill it; never ordinary stock).
            if (IsSalePile(i) || (i.RootContainer is Item rootPile && IsSalePile(rootPile))) { return false; }
            if (Kept(i)) { return false; }
            if (!i.IsInteractable(character)) { return false; }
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
            if (character.IsItemTakenBySomeoneElse(i)) { return false; }
            var owner = i.GetRootInventoryOwner();
            if (owner is Character) { return false; }
            return owner is not Item ownerItem || ownerItem.IsInteractable(character);
        }

        /// <summary>When vanilla's own search was last left to (per item), and why: the hand-back is logged once a minute per item.</summary>
        private static Dictionary<Item, double> handedBack => Mine.handedBack;

        /// <summary>
        /// Prefix of the static <see cref="HumanAIController.FindSuitableContainer(Character, Item, List{Item}, ref int, out Item)"/>
        /// (vanilla cleanup and unequipping go through it): for managed bots at home <see cref="HomeFor"/> answers, at once
        /// instead of vanilla's 100 items per frame. The ownership boundary comes first, before any way back to vanilla (a
        /// lint keeps it so): a thing of the other home place is "searched, nothing here" whatever &lt;Storage&gt; says
        /// (<see cref="Ownership.Refuses"/>, its own guard runs ahead too). With no home for the item the answer is
        /// "nothing" too (vanilla would put it into a diving suit, a gun or a crate); only a bot that isn't ours or isn't
        /// at home is left to vanilla, with a line in the log.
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
                if (!Config.IsManagedBot(character) || character.AIController is not HumanAIController ai)
                {
                    HandBack(character, containableItem, "不是 CWP 管的 bot");
                    return true;
                }
                if (!HomeScope.IsHome(character.Submarine))
                {
                    HandBack(character, containableItem, "不在家（船上或接上的自家哨站）");
                    return true;
                }
                double now = GameClock.Now;
                // FIXPLAN-1218 S7-1 (<StockFixes noplace>): a kind the crew already found nowhere for at this place is
                // "nothing" at once, without another search or line (vanilla's cleanup and unequipping asked it 277 times in
                // one 12-18 round).
                if (KnownNoPlace(containableItem))
                {
                    answeredFromMemory++;
                    suitableContainer = null;
                    __result = true;
                    return false;
                }
                var best = Home(containableItem, character, null, ignoredItems)?.Item;
                if (best == null)
                {
                    NoHome(character, containableItem, now);
                    suitableContainer = null;
                    __result = true;
                    return false;
                }
                // Through Compat: FindPath's signature differs between the game LuaCs compiles against and the one running.
                if (Compat.FindPath(ai.PathSteering?.PathFinder, character.SimPosition, Submarine.GetRelativeSimPosition(character, best), character.Submarine,
                    "CWP storage", node => node.Waypoint.CurrentHull != null, character.CurrentHull) is SteeringPath path && path.Unreachable)
                {
                    // Left out for this bot (vanilla's list is the objective's; ours lasts for the next trips too) and asked again.
                    MarkUnreachable(character, best);
                    ignoredItems?.Add(best);
                    itemIndex = 0;
                    suitableContainer = null;
                    __result = false;
                    return false;
                }
                suitableContainer = best;
                __result = true;
                Promise(best, containableItem, character);
                if (containableItem.HasTag(PlacedTag)) { containableItem.RemoveTag(PlacedTag); }
                LogDecision(character, containableItem, best, now);
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("Storage.FindContainer", e);
                return true;
            }
        }

        /// <summary>A line when vanilla's own search is left to find a container (once a minute per item; ours only).</summary>
        private static void HandBack(Character character, Item item, string why)
        {
            if (character == null || item == null || !Sides.IsCrew(character) || character.IsPlayer) { return; }
            double now = GameClock.Now;
            if (handedBack.TryGetValue(item, out double last) && now - last < DecisionLogHold) { return; }
            if (handedBack.Count > 512) { handedBack.Clear(); }
            handedBack[item] = now;
            if (SaidThisStay(item)) { return; }
            Note($"[CWP 收納] 交回原版：{character.Name} 要收 {item.Name}，原版自己找櫃子（{why}）", Color.Orange, change: false);
        }

        /// <summary>A line when a managed bot has nowhere to put something (once a minute per item).</summary>
        private static void NoHome(Character character, Item item, double now)
        {
            if (handedBack.TryGetValue(item, out double last) && now - last < DecisionLogHold) { return; }
            if (handedBack.Count > 512) { handedBack.Clear(); }
            handedBack[item] = now;
            // 2.26.0: every place is spoken for: a moment's matter, no kind without a cabinet.
            if (RoomPromised(item) || SaidThisStay(item)) { return; }
            // 2.22.7 (B6): a kind with no cabinet is said the first time this round; after that only in the journal.
            Note($"[CWP 收納] {character.Name} 沒有地方收 {item.Name}（{HomeReason(item)}）：不交給原版亂塞", Color.Orange, change: NewHomeless(item));
        }

        /// <summary>Where a managed bot would put the item away (<see cref="HomeFor"/>); null if nowhere or &lt;Storage enabled="false"&gt;.</summary>
        internal static Item ContainerFor(Character character, Item item, List<Item> ignored = null) =>
            Settings.Enabled && character != null && item != null ? Home(item, character, null, ignored)?.Item : null;

        /// <summary>
        /// A container of home place <paramref name="place"/> for the item, wherever the bot stands now (the carry-back: back
        /// to the place it came from), ranked like <see cref="HomeFor"/>. Not tied to &lt;Storage enabled&gt;: the ownership
        /// boundary is always on.
        /// </summary>
        internal static Item ContainerIn(Character character, Item item, HomePlace place) =>
            character != null && item != null && place != HomePlace.Away ? Home(item, character, place, null)?.Item : null;

        /// <summary>The "要收 X → cabinet" line for a trip that doesn't go through vanilla's search (tidying): once a minute per item.</summary>
        internal static void NoteDecision(Character character, Item item, Item container) => LogDecision(character, item, container, GameClock.Now);

        private static void LogDecision(Character character, Item item, Item container, double now)
        {
            if (decisionLogged.TryGetValue(item, out double last) && now - last < DecisionLogHold) { return; }
            if (decisionLogged.Count > 512) { decisionLogged.Clear(); }
            decisionLogged[item] = now;
            if (SaidThisStay(item)) { return; }
            var box = BoxOf(container);
            string zone = box == null || box.Zone == Zone.None ? "未分區" : Name(box.Zone);
            string kind = $"（{KindLabel(item.Prefab)}）";
            Note($"[CWP 收納] {character.Name} 要收 {item.Name}{kind} → {container.Name} @ {HullName(container.CurrentHull)}（{zone}；{HomeReason(item)}）", Color.LightGreen, change: false);
        }
    }
}
