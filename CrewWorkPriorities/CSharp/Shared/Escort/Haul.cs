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
            if (Running(hauls, bot) is AIObjectiveHaul running)
            {
                running.Add(item, order.OrderGiver);
                return running;
            }
            var haul = new AIObjectiveHaul(bot, manager, priorityModifier);
            haul.Add(item, order.OrderGiver);
            hauls[bot] = haul;
            return haul;
        }

        // Vanilla drops the order that a new one of the same kind replaces before it asks for the new one's objective, so
        // the running one can't be found among the orders anymore (a second order always started over, the first was lost).
        private static readonly Dictionary<Character, AIObjectiveHaul> hauls = new Dictionary<Character, AIObjectiveHaul>();
        internal static readonly Dictionary<Character, AIObjectiveHaul> Mines = new Dictionary<Character, AIObjectiveHaul>();
        /// <summary>One that was cancelled doesn't update anymore.</summary>
        private const double StillRunning = 3.0;

        /// <summary>The bot's haul (or mining) that is still going on, replaced just now.</summary>
        internal static AIObjectiveHaul Running(Dictionary<Character, AIObjectiveHaul> list, Character bot) =>
            list.TryGetValue(bot, out var haul) && !haul.IsCompleted && !haul.Abandon && Timing.TotalTime - haul.LastUpdate < StillRunning ? haul : null;

        public static void Reset()
        {
            hauls.Clear();
            Mines.Clear();
        }

        /// <summary>Another hauler or miner is on its way to it right now.</summary>
        internal static bool TargetedByOther(Item item, Character bot) =>
            Character.CharacterList.Any(c => c != bot && !c.IsDead && c.IsBot && Of(c)?.Target == item);

        internal static AIObjectiveHaul Of(Character bot) =>
            (bot?.AIController as HumanAIController)?.ObjectiveManager.CurrentOrders.Select(o => o?.Objective).OfType<AIObjectiveHaul>().FirstOrDefault();

        /// <summary>Lying loose (not in an inventory, not attached or wired) and something a bot can carry off.</summary>
        internal static bool Loose(Item item) =>
            item != null && !item.Removed && item.ParentInventory == null && item.GetComponents<Pickable>().Any(p => p is not Door && p.CanBePicked) &&
            !(item.GetComponent<Holdable>() is Holdable h && h.Attached) && !item.NonInteractable;

        /// <summary>Needs the hands (no backpack slot takes it).</summary>
        internal static bool HandsOnly(Item item) => !item.AllowedSlots.Contains(InvSlotType.Any);

        internal static void Log(Character bot, string text, Color? color = null) =>
            DebugConsole.NewMessage($"[CWP 搬運] {bot.Name}：{text}", color ?? Color.LightGreen);
    }

    internal sealed partial class AIObjectiveHaul : AIObjective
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

        /// <summary>What it's fetching or cutting right now.</summary>
        internal Item Target => fetch != null ? fetchTarget : cut != null ? cutTarget : null;

        public string Status => $"{(IsMining ? "採礦" : "搬運")}：還有 {queue.Count} 件，身上 {carried.Count} 件，已收好 {stowed} 件";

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
            bool ore = Escort.IsAttachedMineral(item);
            foreach (var other in Item.ItemList)
            {
                if (other == item || other.Prefab != item.Prefab || !(Haul.Loose(other) || (ore && Escort.IsAttachedMineral(other)))) { continue; }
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

        /// <summary>The last time the order manager asked for its priority (not anymore once the order is gone).</summary>
        internal double LastUpdate { get; private set; } = Timing.TotalTime;

        /// <summary>The same order again: what the replaced one already carries and put away goes on with this one.</summary>
        internal void TakeOver(AIObjectiveHaul old)
        {
            carried.AddRange(old.carried.Where(i => !carried.Contains(i)));
            leftBehind.UnionWith(old.leftBehind);
            stowed += old.stowed;
            mined += old.mined;
        }

        public override float GetPriority()
        {
            LastUpdate = Timing.TotalTime;
            // Waiting aboard for the danger out there to pass: its usual work meanwhile.
            if (finished || !Config.Enabled || !Config.IsAuthority || (Timing.TotalTime < waitUntil && Aboard && carried.Count == 0))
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

        /// <summary>The order it's working on, out there: find safety shouldn't pull it home (see <see cref="Escort.KeepsOut"/>).</summary>
        internal bool InField => !finished && !Abandon && objectiveManager.CurrentOrder == this && !Aboard;

        public override void Act(float deltaTime)
        {
            if (finished || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            Settle();
            CountCut();
            queue.RemoveAll(i => i.Removed || (i.GetRootInventoryOwner() is Character c && c != character) || (i.ParentInventory != null && i.GetRootInventoryOwner() != character));
            foreach (var i in queue.Where(i => i.GetRootInventoryOwner() == character).ToList())
            {
                queue.Remove(i);
                carried.Add(i);
            }

            if (IsMining && MiningStep(now, deltaTime)) { return; }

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

        private const int MaxRegained = 2;
        private readonly Dictionary<Item, int> regained = new Dictionary<Item, int>();

        /// <summary>No longer on the bot: put away if it's in something aboard (a whole stack goes in at once).</summary>
        private int Settle()
        {
            int put = 0;
            carried.RemoveAll(i =>
            {
                if (!i.Removed && i.GetRootInventoryOwner() == character) { return false; }
                if (!i.Removed && i.Container != null && i.GetRootInventoryOwner() is not Character && WorldState.IsCrewSub(i.Submarine)) { put++; }
                // Vanilla's cleanup drops what it holds when it's interrupted (right there, in the hatch room): back for it.
                else if (Haul.Loose(i) && !queue.Contains(i))
                {
                    regained.TryGetValue(i, out int times);
                    if (times < MaxRegained)
                    {
                        regained[i] = times + 1;
                        queue.Add(i);
                        Haul.Log(character, $"{i.Name} 掉在 {Where(i)} → 撿回來再收", Color.Orange);
                    }
                }
                return true;
            });
            stowed += put;
            return put;
        }

        /// <summary>Already in its inventory although nothing picked it up from the list (a plant picked by hand).</summary>
        private void Adopt()
        {
            foreach (var i in queue.Where(i => !i.Removed && i.GetRootInventoryOwner() == character).ToList())
            {
                queue.Remove(i);
                if (carried.Contains(i)) { continue; }
                carried.Add(i);
                Haul.Log(character, $"{(Gathering.ByHand(i) ? "徒手採到" : "拿到")} {i.Name}｜{Status}");
            }
        }

        private Item NextItem(double now)
        {
            Adopt();
            Item best = null;
            float bestDistance = float.MaxValue;
            foreach (var i in queue)
            {
                if (failed.TryGetValue(i, out double until) && now < until) { continue; }
                if (!Fetchable(i)) { continue; }
                float d = Vector2.DistanceSquared(i.WorldPosition, character.WorldPosition);
                if (d < bestDistance)
                {
                    best = i;
                    bestDistance = d;
                }
            }
            // Gone from where it lay (picked up by someone, put into a cabinet): off the list.
            queue.RemoveAll(i => !Fetchable(i) && i.GetRootInventoryOwner() != character);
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
            if (keep != cut) { RemoveSubObjective(ref cut); }
            if (keep != prepare) { RemoveSubObjective(ref prepare); }
        }

        // ---------------------------------------------------------------- fetching

        /// <summary>Out there and not getting anywhere for this long: first the other way of steering, then the next item.</summary>
        private const float StallTime = 12f;
        private const float StallRange = 400f;
        /// <summary>What can't be reached takes what lies around it along: it isn't reachable either.</summary>
        private const float SkipRange = 1000f;
        private Item stallItem;
        private Vector2 stallAnchor;
        private float stalledFor;
        private bool otherSteering;

        /// <summary>
        /// Only the time in the water counts, and bobbing in and out of a hatch doesn't start it over (the sub-objectives
        /// are replaced each time, so they can't keep count). True: gave up on it.
        /// </summary>
        private bool Stalled(Item item, float deltaTime)
        {
            if (stallItem != item)
            {
                stallItem = item;
                otherSteering = false;
                stallAnchor = character.WorldPosition;
                stalledFor = 0f;
            }
            if (Vector2.DistanceSquared(character.WorldPosition, stallAnchor) > StallRange * StallRange)
            {
                stallAnchor = character.WorldPosition;
                stalledFor = 0f;
            }
            if (character.CurrentHull == null) { stalledFor += deltaTime; }
            if (stalledFor < StallTime) { return false; }
            stalledFor = 0f;
            if (!otherSteering)
            {
                otherSteering = true;
                RemoveSubObjective(ref fetch);
                return false;
            }
            double until = Timing.TotalTime + ItemCooldown;
            int near = 0;
            foreach (var i in queue)
            {
                if (Vector2.DistanceSquared(i.WorldPosition, item.WorldPosition) > SkipRange * SkipRange) { continue; }
                failed[i] = until;
                near++;
            }
            failed[item] = until;
            stallItem = null;
            ClearJobs(null);
            Haul.Log(character, $"游不到 {item.Name}（離 {Vector2.Distance(character.WorldPosition, item.WorldPosition) / 100f:0} 公尺，直線和照路點都試過）→ 跳過{(near > 1 ? $"它和旁邊的 {near - 1} 件" : "")}", Color.Orange);
            return true;
        }

        private void Fetch(Item item, float deltaTime)
        {
            if (character.CurrentHull == null || Escort.IsExit(character.CurrentHull))
            {
                if (Vector2.DistanceSquared(character.WorldPosition, item.WorldPosition) < CutRange * CutRange) { stalledFor = 0f; }
                else if (Stalled(item, deltaTime)) { return; }
            }
            // Out to it: a suit first if it lies in the water or in another sub, then through a way out.
            bool itemOut = item.CurrentHull == null || !WorldState.IsCrewSub(item.Submarine);
            if (itemOut && SuitUp()) { return; }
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
            if (Escort.IsAttachedMineral(item))
            {
                Cut(item);
                return;
            }
            ClearJobs(fetch);
            if (fetch != null && fetchTarget != item) { RemoveSubObjective(ref fetch); }
            fetchTarget = item;
            var it = item;
            TryAddSubObjective(ref fetch,
                () => new AIObjectiveEscortReach(character, objectiveManager, it, () => character.CanInteractWith(it), () => Take(it), FetchTimeout) { PathOutside = otherSteering },
                onCompleted: () => RemoveSubObjective(ref fetch),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref fetch);
                    failed[it] = Timing.TotalTime + ItemCooldown;
                    Haul.Log(character, $"拿不到 {it.Name}（{Where(it)}，游不過去或被擋住）→ 先搬別的", Color.Orange);
                });
        }

        /// <summary>Aboard without a diving suit: gets one (true while it does).</summary>
        private bool SuitUp()
        {
            if (!Aboard || !character.NeedsAir) { return false; }
            // Immune to pressure still needs to breathe: a mask will do for them.
            bool immune = character.IsImmuneToPressure;
            if (immune ? HumanAIController.HasDivingGear(character)
                : HumanAIController.HasDivingSuit(character, 0f, requireOxygenTank: true, requireSuitablePressureProtection: false))
            {
                suitFailures = 0;
                return false;
            }
            ClearJobs(suitUp);
            if (Timing.TotalTime < nextSuit) { return true; }
            TryAddSubObjective(ref suitUp, () => new AIObjectiveFindDivingGear(character, needsDivingSuit: !immune, objectiveManager),
                onCompleted: () => RemoveSubObjective(ref suitUp),
                onAbandon: () =>
                {
                    // Vanilla gives up at the first locker it can't reach or take from; the next try picks again.
                    string report = SuitReport();
                    RemoveSubObjective(ref suitUp);
                    nextSuit = Timing.TotalTime + SuitRetry;
                    suitFailures++;
                    Haul.Log(character, $"沒拿到潛水衣（第 {suitFailures} 次{(suitFailures < MaxSuitFailures ? $"，{SuitRetry:0} 秒後再試" : "")}）：{report}", Color.Orange);
                    if (suitFailures >= MaxSuitFailures) { Finish("拿不到能用的潛水衣"); }
                });
            return true;
        }

        private const double SuitRetry = 6.0;
        private const int MaxSuitFailures = 3;
        private double nextSuit;
        private int suitFailures;

        /// <summary>What it was after, and why each suit aboard can or can't be taken (for the log).</summary>
        private string SuitReport()
        {
            var target = suitUp?.getDivingGear?.TargetItem;
            string after = target == null ? "沒挑到目標" :
                $"要拿 {target.Container?.Name ?? target.Name}@{Storage.HullName(target.CurrentHull)}（離 {Vector2.Distance(target.WorldPosition, character.WorldPosition) / 100f:0.0} 公尺，{(character.CanInteractWith(target.Container ?? target, checkLinked: false) ? "碰得到" : "碰不到")}）";
            var why = new Dictionary<string, int>();
            foreach (var i in Item.ItemList)
            {
                if (i.Removed || !i.HasTag(Tags.HeavyDivingGear) || !WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine)) { continue; }
                string reason = i.GetRootInventoryOwner() is Character c ? $"{c.Name} 身上" :
                    character.IsItemTakenBySomeoneElse(i) ? "別人要拿" :
                    i.Illegitimate ? "贓物" :
                    !i.IsInteractable(character) || i.Container?.IsInteractable(character) == false ||
                        i.Container?.GetComponent<ItemContainer>()?.HasRequiredItems(character, addMessage: false) == false ? "櫃子打不開" :
                    !AIObjectiveFindDivingGear.IsSuitablePressureProtection(i, Tags.HeavyDivingGear, character) ? "深度不夠" :
                    $"可拿@{Storage.HullName(i.CurrentHull)}";
                why[reason] = why.TryGetValue(reason, out int n) ? n + 1 : 1;
            }
            return $"{after}；在 {Storage.HullName(character.CurrentHull)}；船上的潛水衣：{(why.Count == 0 ? "沒有" : string.Join("、", why.Select(p => $"{p.Key} {p.Value}")))}";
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
                Return();
                return;
            }
            Stow();
        }

        private const double StowRetry = 1.0;
        private const int MaxStowFailures = 3;
        /// <summary>No cabinet: this long to get to a dry room, then down where it is (never standing there for good).</summary>
        private const double DryTime = 40.0;
        private Item dryItem;
        private double dryUntil;
        private double nextStow;
        private readonly Dictionary<Item, int> stowFailures = new Dictionary<Item, int>();
        /// <summary>Doesn't go into a cabinet: down in a dry room.</summary>
        private readonly HashSet<Item> noCabinet = new HashSet<Item>();

        private void Return()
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
                    DebugLogWhenFails = false,
                    // From just outside a small hatch room it's close enough to the centre: that isn't in yet.
                    requiredCondition = () => character.CurrentHull != null && WorldState.IsCrewSub(character.Submarine)
                },
                onCompleted: () => RemoveSubObjective(ref home),
                onAbandon: () => RemoveSubObjective(ref home));
        }

        private void Stow()
        {
            // Aboard: one item at a time into its cabinet (the big one first: the hands are needed for the rest).
            var item = stowTarget != null && carried.Contains(stowTarget) ? stowTarget : carried.OrderBy(i => Haul.HandsOnly(i) ? 0 : 1).First();
            if (stow != null && (stow.item != item || !subObjectives.Contains(stow))) { RemoveSubObjective(ref stow); }
            if (stow != null)
            {
                ClearJobs(stow);
                // Interrupted (half out of a hatch it always is), vanilla drops what it holds right there: kept on the bot.
                if (stow.moveItemObjective != null) { stow.moveItemObjective.DropIfFails = false; }
                return;
            }
            if (Timing.TotalTime < nextStow) { return; }
            stowTarget = item;
            var container = noCabinet.Contains(item) ? null : Storage.ContainerFor(character, item);
            if (container == null)
            {
                // No cabinet has room (the suit lockers full, say): aboard and out of the way beats out there.
                var room = DryRoom();
                if (dryItem != item)
                {
                    dryItem = item;
                    dryUntil = Timing.TotalTime + DryTime;
                }
                if (room == null || Timing.TotalTime > dryUntil || (character.CurrentHull is Hull here && !Escort.IsExit(here) && OutsideRescue.Settled(here)))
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
                    () => new AIObjectiveGoTo(Spot(room), character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                    {
                        SpeakIfFails = false,
                        // Its centre can be close by from the room next to it (a hatch room, say): really in it.
                        requiredCondition = () => character.CurrentHull == room
                    },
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
                int put = Settle();
                Haul.Log(character, $"{item.Name}{(put > 1 ? $"×{put}" : "")} 收進 {item.Container?.Name ?? "?"}｜{Status}");
                return;
            }
            // Cleaning up isn't allowed outside: half out of the hatch it's dropped at once, that says nothing about the
            // cabinet. Not down there either (the hatch opens and it's gone): tried again, then in a dry room further in.
            nextStow = Timing.TotalTime + StowRetry;
            if (!Aboard) { return; }
            stowFailures.TryGetValue(item, out int failures);
            stowFailures[item] = ++failures;
            if (failures < MaxStowFailures) { return; }
            if (noCabinet.Add(item)) { Haul.Log(character, $"{item.Name} 試了 {failures} 次都收不進櫃子 → 帶到乾燥的房間放下", Color.Orange); }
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

        /// <summary>A waypoint on the floor of the room, near its middle (not at a door or ladder); else the room.</summary>
        private static ISpatialEntity Spot(Hull room)
        {
            WayPoint best = null;
            float bestDistance = float.MaxValue;
            foreach (var w in WayPoint.WayPointList)
            {
                if (w.CurrentHull != room || w.Ladders != null || w.ConnectedGap != null || w.ConnectedDoor != null) { continue; }
                float d = Math.Abs(w.WorldPosition.X - room.WorldPosition.X);
                if (d >= bestDistance) { continue; }
                best = w;
                bestDistance = d;
            }
            return (ISpatialEntity)best ?? room;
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

        private void Finish(string why = null)
        {
            if (finished) { return; }
            finished = true;
            bool mining = IsMining || mined > 0 || trips > 0;
            ClearJobs(null);
            IsCompleted = true;
            string what = mining ? $"採礦{(why == null ? "完成" : "結束")}（{siteLabel ?? "指定的礦"}）：採下 {mined} 個" : "搬運完成：";
            string summary = $"{what}{(mining ? "，" : "")}收好 {stowed} 件{(dropped > 0 ? $"、{dropped} 件沒櫃子放得下放在地上" : "")}{(failed.Count > 0 ? $"、{failed.Count} 件拿不到或採不到" : "")}{(why == null ? "" : $"｜{why}")}";
            Haul.Log(character, summary, why == null ? null : Color.Orange);
            string name = giver != null ? giver.DisplayName + "，" : "";
            Speech.Say(character, Talk.Report, Topic.Escort, why != null ? $"{name}{why}，我先不採了。" : mining ? $"{name}礦採完了，採下 {mined} 個，收好 {stowed} 件。" : $"{name}東西搬完了，收好 {stowed} 件。", $"cwphauldone{character.ID}", 10f);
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
            cut = null;
            prepare = null;
            ready = false;
        }
    }
}
