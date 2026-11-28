using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 搬回船上 (order "cwphaul", on an item: the command menu on any item you can pick up). Big things (ammo boxes, diving
    /// suits, crates) don't fit in a backpack, so a helper out there could take one in its hands and then nothing more
    /// until the trip ended. Ordered to haul an item, a bot fetches it, and with it every loose item of the same kind
    /// lying close by; small ones go into its pockets and bags and it keeps collecting, a big one in its hands means a
    /// trip home: it brings it aboard (out of a wreck through a way out, home along its route), puts each into the
    /// cabinet its zone has room in (or down in a dry room when none has), and goes back for the next, as many round
    /// trips as it takes. Ordering it again on another item adds that one (and its like) to the list. Done, it drops the
    /// order and carries on with the one it had before (an escort keeps escorting).
    /// </summary>
    internal static class Haul
    {
        internal static readonly Identifier OrderId = "cwphaul".ToIdentifier();
        /// <summary>Loose items of the same kind this close to the one ordered come along.</summary>
        internal const float SameKindRange = 600f;
        internal const int MaxQueue = 12;

        /// <summary>From <see cref="Escort.CreateObjectivePrefix"/>: a second order on another item joins the running haul.</summary>
        internal static AIObjective Create(Character bot, AIObjectiveManager manager, Order order, float priorityModifier)
        {
            var item = order.TargetEntity as Item;
            var running = manager.CurrentOrders.Select(o => o?.Objective).OfType<AIObjectiveHaul>().FirstOrDefault(h => !h.IsCompleted && !h.Abandon);
            if (running != null)
            {
                running.Add(item, order.OrderGiver);
                return running;
            }
            var haul = new AIObjectiveHaul(bot, manager, priorityModifier);
            haul.Add(item, order.OrderGiver);
            return haul;
        }

        /// <summary>Lying loose (not in an inventory, not attached or wired) and something a bot can carry off.</summary>
        internal static bool Loose(Item item) =>
            item != null && !item.Removed && item.ParentInventory == null && item.GetComponents<Pickable>().Any(p => p is not Door && p.CanBePicked) &&
            !(item.GetComponent<Holdable>() is Holdable h && h.Attached) && !item.NonInteractable;

        /// <summary>Needs the hands (no backpack slot takes it).</summary>
        internal static bool HandsOnly(Item item) => !item.AllowedSlots.Contains(InvSlotType.Any);

        internal static void Log(Character bot, string text, Color? color = null) =>
            DebugConsole.NewMessage($"[CWP 搬運] {bot.Name}：{text}", color ?? Color.LightGreen);
    }

    internal sealed class AIObjectiveHaul : AIObjective
    {
        private const double ItemCooldown = 120.0;
        private const float FetchTimeout = 90f;

        public override Identifier Identifier { get; set; } = Haul.OrderId;
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => character.CurrentHull == null || queue.Any(i => i.CurrentHull == null || !WorldState.IsCrewSub(i.Submarine));
        public override bool KeepDivingGearOnAlsoWhenInactive => KeepDivingGearOn;

        private readonly List<Item> queue = new List<Item>();
        private readonly List<Item> carried = new List<Item>();
        private readonly Dictionary<Item, double> failed = new Dictionary<Item, double>();
        private Character giver;
        private int stowed;
        private int dropped;
        private bool finished;

        private AIObjectiveEscortReach fetch;
        private AIObjectiveLeaveSub leave;
        private AIObjectiveGoTo home;
        private AIObjectiveCleanupItem stow;
        private AIObjectiveFindDivingGear suitUp;
        private Item fetchTarget;
        private Item stowTarget;

        public AIObjectiveHaul(Character character, AIObjectiveManager objectiveManager, float priorityModifier)
            : base(character, objectiveManager, priorityModifier)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        public string Status => $"搬運：還有 {queue.Count} 件，身上 {carried.Count} 件，已收好 {stowed} 件";

        /// <summary>The item ordered and every loose one of the same kind close to it.</summary>
        public void Add(Item item, Character orderGiver)
        {
            if (orderGiver != null) { giver = orderGiver; }
            if (item == null || item.Removed) { return; }
            int before = queue.Count;
            void Queue(Item i)
            {
                if (queue.Count >= Haul.MaxQueue || queue.Contains(i) || carried.Contains(i)) { return; }
                queue.Add(i);
            }
            Queue(item);
            foreach (var other in Item.ItemList)
            {
                if (other == item || other.Prefab != item.Prefab || !Haul.Loose(other)) { continue; }
                if (Vector2.DistanceSquared(other.WorldPosition, item.WorldPosition) > Haul.SameKindRange * Haul.SameKindRange) { continue; }
                // Already where it belongs.
                if (other.Submarine != null && WorldState.IsCrewSub(other.Submarine) && other.ParentInventory != null) { continue; }
                Queue(other);
            }
            int added = queue.Count - before;
            Haul.Log(character, $"接到搬運：{item.Name}{(added > 1 ? $" 和旁邊同樣的 {added - 1} 件" : "")}（{Where(item)}）→ 搬回船上收好（共 {queue.Count} 件待搬）");
            Speech.Say(character, Talk.Report, Topic.Escort, added > 1 ? $"好，我把這 {added} 個{item.Name}搬回船上。" : $"好，我把{item.Name}搬回船上。", $"cwphaul{character.ID}", 10f);
        }

        private static string Where(Item item) =>
            item.CurrentHull != null ? $"{Storage.HullName(item.CurrentHull)}{(WorldState.IsCrewSub(item.Submarine) ? "" : $"@{item.Submarine?.Info?.Name}")}" : "船外";

        public override float GetPriority()
        {
            if (finished || !Config.Enabled || !Config.IsAuthority)
            {
                Priority = 0f;
                return Priority;
            }
            Priority = objectiveManager.IsOrder(this)
                ? Math.Max(objectiveManager.GetOrderPriority(this), AIObjectiveManager.LowestOrderPriority)
                : AIObjectiveManager.LowestOrderPriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        private bool Aboard => character.CurrentHull != null && WorldState.IsCrewSub(character.Submarine);

        public override void Act(float deltaTime)
        {
            if (finished || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            carried.RemoveAll(i => i.Removed || i.GetRootInventoryOwner() != character);
            queue.RemoveAll(i => i.Removed || (i.GetRootInventoryOwner() is Character c && c != character) || (i.ParentInventory != null && i.GetRootInventoryOwner() != character));
            foreach (var i in queue.Where(i => i.GetRootInventoryOwner() == character).ToList())
            {
                queue.Remove(i);
                carried.Add(i);
            }

            // Hands full of something big, nothing left to fetch, or no room for the next: the trip home.
            var next = NextItem(now);
            bool handsFull = carried.Any(Haul.HandsOnly);
            if (carried.Count > 0 && (handsFull || next == null || !CanCarry(next)))
            {
                Deliver(deltaTime);
                return;
            }
            if (next == null)
            {
                Finish();
                return;
            }
            Fetch(next, deltaTime);
        }

        private Item NextItem(double now)
        {
            Item best = null;
            float bestDistance = float.MaxValue;
            foreach (var i in queue)
            {
                if (failed.TryGetValue(i, out double until) && now < until) { continue; }
                if (!Haul.Loose(i)) { continue; }
                float d = Vector2.DistanceSquared(i.WorldPosition, character.WorldPosition);
                if (d < bestDistance)
                {
                    best = i;
                    bestDistance = d;
                }
            }
            // Gone from where it lay (picked up by someone, put into a cabinet): off the list.
            queue.RemoveAll(i => !Haul.Loose(i) && i.GetRootInventoryOwner() != character);
            return best;
        }

        /// <summary>A free pair of hands (once the tools in them are put away) for a big one; a slot or a bag for a small one.</summary>
        private bool CanCarry(Item item)
        {
            if (character.Inventory is not CharacterInventory inv) { return false; }
            if (!Haul.HandsOnly(item)) { return Pockets.HasRoomFor(character, item) || inv.CanBePut(item); }
            if (carried.Any(Haul.HandsOnly)) { return false; }
            return character.HeldItems.All(h => h == null || (h.AllowedSlots.Contains(InvSlotType.Any) && (inv.IsAnySlotAvailable(h) || Pockets.HasRoomFor(character, h))));
        }

        private void ClearJobs(AIObjective keep)
        {
            if (keep != fetch) { RemoveSubObjective(ref fetch); }
            if (keep != leave) { RemoveSubObjective(ref leave); }
            if (keep != home) { RemoveSubObjective(ref home); }
            if (keep != stow) { RemoveSubObjective(ref stow); }
            if (keep != suitUp) { RemoveSubObjective(ref suitUp); }
        }

        // ---------------------------------------------------------------- fetching

        private void Fetch(Item item, float deltaTime)
        {
            // Out to it: a suit first if it lies in the water or in another sub, then through a way out.
            bool itemOut = item.CurrentHull == null || !WorldState.IsCrewSub(item.Submarine);
            if (Aboard && itemOut && !character.IsImmuneToPressure && !HumanAIController.HasDivingSuit(character, 0f, requireOxygenTank: true, requireSuitablePressureProtection: false))
            {
                ClearJobs(suitUp);
                TryAddSubObjective(ref suitUp, () => new AIObjectiveFindDivingGear(character, needsDivingSuit: true, objectiveManager),
                    onCompleted: () => RemoveSubObjective(ref suitUp),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref suitUp);
                        Haul.Log(character, "找不到能用的潛水衣，沒辦法出去搬", Color.Orange);
                        Finish();
                    });
                return;
            }
            if (character.CurrentHull != null && item.Submarine != character.Submarine &&
                !(item.Submarine != null && character.Submarine != null && character.Submarine.IsConnectedTo(item.Submarine)) &&
                Vector2.DistanceSquared(character.WorldPosition, item.WorldPosition) > 450f * 450f)
            {
                ClearJobs(leave);
                var target = item;
                TryAddSubObjective(ref leave,
                    () => new AIObjectiveLeaveSub(character, objectiveManager, () => target.WorldPosition, null, $"去搬 {target.Name}（{Where(target)}）"),
                    onCompleted: () => RemoveSubObjective(ref leave),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref leave);
                        failed[target] = Timing.TotalTime + ItemCooldown;
                    });
                return;
            }
            ClearJobs(fetch);
            if (fetch != null && fetchTarget != item) { RemoveSubObjective(ref fetch); }
            fetchTarget = item;
            var it = item;
            TryAddSubObjective(ref fetch,
                () => new AIObjectiveEscortReach(character, objectiveManager, it, () => character.CanInteractWith(it), () => Take(it), FetchTimeout),
                onCompleted: () => RemoveSubObjective(ref fetch),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref fetch);
                    failed[it] = Timing.TotalTime + ItemCooldown;
                    Haul.Log(character, $"拿不到 {it.Name}（{Where(it)}，游不過去或被擋住）→ 先搬別的", Color.Orange);
                });
        }

        private bool Take(Item item)
        {
            if (character.AIController is not HumanAIController ai || character.Inventory is not CharacterInventory inv) { return false; }
            bool taken;
            if (Haul.HandsOnly(item))
            {
                // Tools out of the hands first (into a slot or a bag), never dropped out here.
                foreach (var held in character.HeldItems.ToList())
                {
                    if (held == null || held == item) { continue; }
                    if (!character.TryPutItemInAnySlot(held) && !Pockets.TryPack(character, held)) { return false; }
                }
                taken = ai.TakeItem(item, inv, equip: true, wear: false, dropOtherIfCannotMove: false, allowSwapping: false, storeUnequipped: true);
            }
            else
            {
                taken = ai.TakeItem(item, inv, equip: false, wear: false, dropOtherIfCannotMove: false, allowSwapping: false, storeUnequipped: true) || Pockets.TryPack(character, item);
            }
            if (!taken || item.GetRootInventoryOwner() != character) { return false; }
            queue.Remove(item);
            carried.Add(item);
            Haul.Log(character, $"拿起 {item.Name}{(Haul.HandsOnly(item) ? "（要用手拿，先送回船上）" : "")}｜{Status}");
            return true;
        }

        // ---------------------------------------------------------------- the way home

        private void Deliver(float deltaTime)
        {
            if (!Aboard)
            {
                // Out of a wreck first; out in the water, home (rock in the way: the route module steers).
                if (character.CurrentHull != null && !WorldState.IsCrewSub(character.Submarine) &&
                    !(character.Submarine != null && Submarine.MainSub != null && character.Submarine.IsConnectedTo(Submarine.MainSub)))
                {
                    ClearJobs(leave);
                    TryAddSubObjective(ref leave,
                        () => new AIObjectiveLeaveSub(character, objectiveManager, () => Submarine.MainSub?.WorldPosition ?? character.WorldPosition, null, $"帶著 {carried.Count} 件回船"),
                        onCompleted: () => RemoveSubObjective(ref leave),
                        onAbandon: () => RemoveSubObjective(ref leave));
                    return;
                }
                var hull = HomeHull();
                if (hull == null) { return; }
                ClearJobs(home);
                TryAddSubObjective(ref home,
                    () => new AIObjectiveGoTo(hull, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 200f)
                    {
                        AllowGoingOutside = true,
                        SpeakIfFails = false,
                        DebugLogWhenFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref home),
                    onAbandon: () => RemoveSubObjective(ref home));
                return;
            }
            // Aboard: one item at a time into its cabinet (the big one first: the hands are needed for the rest).
            var item = stowTarget != null && carried.Contains(stowTarget) ? stowTarget : carried.OrderBy(i => Haul.HandsOnly(i) ? 0 : 1).First();
            if (stow != null && (stow.item != item || !subObjectives.Contains(stow))) { RemoveSubObjective(ref stow); }
            if (stow != null)
            {
                ClearJobs(stow);
                return;
            }
            stowTarget = item;
            var container = Storage.ContainerFor(character, item);
            if (container == null)
            {
                // No cabinet has room (the suit lockers full, say): aboard and out of the way beats out there.
                var room = DryRoom();
                if (room == null || (character.CurrentHull is Hull here && !Escort.IsExit(here) && OutsideRescue.Settled(here)))
                {
                    item.Drop(character);
                    carried.Remove(item);
                    stowTarget = null;
                    dropped++;
                    Haul.Log(character, $"沒有櫃子放得下 {item.Name} → 放在 {Storage.HullName(character.CurrentHull)} 的地上｜{Status}", Color.Orange);
                    return;
                }
                ClearJobs(home);
                TryAddSubObjective(ref home,
                    () => new AIObjectiveGoTo(room, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 100f) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref home),
                    onAbandon: () => RemoveSubObjective(ref home));
                return;
            }
            ClearJobs(null);
            var target = container.GetComponent<ItemContainer>();
            var stowing = item;
            TryAddSubObjective(ref stow, () => new AIObjectiveCleanupItem(stowing, character, objectiveManager) { PreferredContainer = target },
                onCompleted: () => Stowed(stowing),
                onAbandon: () => Stowed(stowing));
        }

        private void Stowed(Item item)
        {
            RemoveSubObjective(ref stow);
            stowTarget = null;
            if (item.Removed || item.GetRootInventoryOwner() != character)
            {
                carried.Remove(item);
                stowed++;
                Haul.Log(character, $"{item.Name} 收進 {item.Container?.Name ?? "?"}｜{Status}");
                return;
            }
            // Couldn't put it in: down in a dry room rather than carried around for good.
            if (character.CurrentHull is Hull here && OutsideRescue.Settled(here))
            {
                item.Drop(character);
                dropped++;
            }
            carried.Remove(item);
            Haul.Log(character, $"{item.Name} 收不進櫃子 → 放在 {Storage.HullName(character.CurrentHull)}", Color.Orange);
        }

        /// <summary>A way into our main sub nearest to the bot (it swims through the gap; vanilla manages the last few metres).</summary>
        private Hull HomeHull()
        {
            Hull best = null;
            float bestDistance = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !WorldState.IsCrewSub(hull.Submarine)) { continue; }
                float d = Vector2.DistanceSquared(hull.WorldPosition, character.WorldPosition) + (Escort.IsExit(hull) ? 0f : 4000f * 4000f);
                if (d < bestDistance)
                {
                    best = hull;
                    bestDistance = d;
                }
            }
            return best;
        }

        private Hull DryRoom()
        {
            Hull best = null;
            float bestDistance = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !WorldState.IsCrewSub(hull.Submarine) || Escort.IsExit(hull) || !OutsideRescue.Settled(hull)) { continue; }
                float d = Vector2.DistanceSquared(hull.WorldPosition, character.WorldPosition);
                if (d < bestDistance)
                {
                    best = hull;
                    bestDistance = d;
                }
            }
            return best;
        }

        private void Finish()
        {
            if (finished) { return; }
            finished = true;
            ClearJobs(null);
            IsCompleted = true;
            string summary = $"搬運完成：收好 {stowed} 件{(dropped > 0 ? $"、{dropped} 件沒櫃子放得下放在地上" : "")}{(failed.Count > 0 ? $"、{failed.Count} 件拿不到" : "")}";
            Haul.Log(character, summary);
            Speech.Say(character, Talk.Report, Topic.Escort, $"{(giver != null ? giver.DisplayName + "，" : "")}東西搬完了，收好 {stowed} 件。", $"cwphauldone{character.ID}", 10f);
            // The order is done: back to the one it had before (an escort carries on escorting).
            var order = objectiveManager.CurrentOrders.FirstOrDefault(o => o?.Objective == this);
            if (order != null) { objectiveManager.DismissSelf(order); }
        }

        public override void Reset()
        {
            base.Reset();
            fetch = null;
            leave = null;
            home = null;
            stow = null;
            suitUp = null;
        }
    }
}
