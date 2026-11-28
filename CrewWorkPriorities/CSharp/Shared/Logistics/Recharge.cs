using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 隨手充電換氣 (swap spent cells and tanks). Gear runs down and nobody notices until it's needed: a diving suit
    /// put back in its locker with the tank empty, a scooter with a dead battery, a flashlight or stun baton nearly out,
    /// a plasma cutter on its last oxygen. Vanilla only swaps the tank a bot is breathing from. In peace an idle managed
    /// bot takes one such item at a time for the whole crew (its own carried gear first): it gets a full tank or charged
    /// cell that fits (from a tank shelf / charging dock first, which leaves room there for the spent one), swaps it in
    /// where the gear lies and takes the spent one to a shelf or dock to be topped up (no shelf with room: it keeps it
    /// and tidying puts it there later). Spent tanks and cells lying loose in cabinets go to the shelves through zoned
    /// storage's reshelving; this is the gear holding them.
    /// </summary>
    internal static class Recharge
    {
        /// <summary>&lt;Recharge&gt;: swap spent tanks/cells in gear that's stored or carried.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Priority = 22f;
            /// <summary>Gear whose tank or cell is below this (%) gets a fresh one.</summary>
            public static float Below = 60f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 22f);
                Below = r.Float("below", 60f, 1f, 95f);
            }
        }

        /// <summary>What goes in counts as fresh from this (%).</summary>
        internal const float FreshCondition = 90f;
        private const double ScanInterval = 20.0;
        private const double JobTimeout = 180.0;
        private const double SkipTime = 1200.0;

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveSwapCharge Objective;
            public Item Gear;
            public double Started;
        }

        private static Job job;
        private static double nextScan;
        private static readonly Dictionary<Item, double> skip = new Dictionary<Item, double>();
        private static int swapped, failed;

        public static void Reset()
        {
            job = null;
            nextScan = 0;
            skip.Clear();
            swapped = failed = 0;
        }

        /// <summary>
        /// The spent tank or cell inside portable gear (not a bag, a cabinet or a shelf): the gear uses what it holds.
        /// A suit with a refilling locker around it is left to the locker.
        /// </summary>
        internal static Item SpentIn(Item gear, out bool battery)
        {
            battery = false;
            if (gear == null || gear.Removed || gear.GetComponent<Pickable>() == null || gear.HasTag("mobilecontainer".ToIdentifier())) { return null; }
            var container = gear.GetComponent<ItemContainer>();
            if (container?.Inventory == null || Storage.IsStorage(gear)) { return null; }
            foreach (var item in container.Inventory.AllItems)
            {
                if (!Storage.IsRefillable(item, out battery) || item.ConditionPercentage >= Settings.Below) { continue; }
                if (Storage.IsRefiller(gear, battery) || Storage.IsRefiller(gear.RootContainer, battery)) { return null; }
                // 1.15's diving suit locker tops up the suit's tank itself (a Vent fed by the oxygen generator, powered),
                // also on older subs whose saved locker lacks the refiller tag.
                if (!battery && gear.RootContainer?.GetComponent<Vent>() != null) { return null; }
                return item;
            }
            return null;
        }

        /// <summary>A fresh one of the same kind that this gear takes: on our sub, not in someone else's hands or in other gear.</summary>
        internal static bool IsFreshFor(Item candidate, ItemContainer gear, bool battery, Character character)
        {
            if (candidate == null || candidate.Removed || candidate.ConditionPercentage < FreshCondition) { return false; }
            if (!Storage.IsRefillable(candidate, out bool kind) || kind != battery || !gear.CanBeContained(candidate)) { return false; }
            if (!TaskSpawner.IsRestockSource(candidate, character)) { return false; }
            // Not one that is in use in other gear (a suit's tank, a lamp's cell): loose, on a shelf/dock, in a cabinet or a bag.
            var holder = candidate.Container;
            return holder == null || Storage.IsStorageLike(holder) || Storage.IsRefiller(holder, battery) || holder.HasTag("mobilecontainer".ToIdentifier());
        }

        /// <summary>
        /// From the restock pass, after tidying: one swap at <see cref="Settings.Priority"/> (above tidying, below every
        /// task in <paramref name="above"/>), only in peace, one job crew-wide.
        /// </summary>
        internal static bool TryStart(AIObjectiveManager manager, Character character, float above, double now)
        {
            if (!Settings.Enabled || !Config.Enabled || Settings.Priority <= above || job != null) { return false; }
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded) { return false; }
            if (!WorldState.IsAvailable(character) || !WorldState.HasHands(character, both: false) || character.CurrentHull == null || !TaskSpawner.OnOwnSub(character)) { return false; }
            if (character.Inventory is not CharacterInventory inv || DivingGear.OrderKeepsGear(manager)) { return false; }
            var current = manager.CurrentObjective;
            if (current != null && current is not AIObjectiveIdle && current.Priority >= Settings.Priority) { return false; }
            // Its own gear doesn't wait for the crew-wide scan; anyone else's stored gear does.
            var (gear, spent, battery) = FindOwn(character, now);
            if (gear == null)
            {
                if (now < nextScan) { return false; }
                nextScan = now + ScanInterval;
                (gear, spent, battery) = FindStored(character, now);
            }
            if (gear == null) { return false; }
            var container = gear.GetComponent<ItemContainer>();
            // Fetching a fresh one takes a free backpack slot (the swap itself trades places, no second one).
            bool carriesFresh = inv.FindItem(i => i != spent && IsFreshFor(i, container, battery, character), recursive: true) != null;
            if (!carriesFresh && !Enumerable.Range(0, inv.Capacity).Any(i => inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null)) { return false; }
            if (!carriesFresh && !Item.ItemList.Any(i => IsFreshFor(i, container, battery, character))) { skip[gear] = now + SkipTime / 4; return false; }
            var objective = new AIObjectiveSwapCharge(character, manager, gear, spent, battery, Settings.Priority);
            job = new Job { Bot = character, Objective = objective, Gear = gear, Started = now };
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Fill, $"{(battery ? "換電池" : "換氧氣瓶")}({gear.Name})", Settings.Priority, Cond.Peace));
            string where = gear.GetRootInventoryOwner() == character ? "身上的" : $"{(gear.RootContainer ?? gear).Name} 裡的";
            DebugConsole.NewMessage($"[CWP 充電] {character.Name}：{where}{gear.Name} 的 {spent.Name} 剩 {spent.ConditionPercentage:0}% → 換一個{(battery ? "充飽的電池" : "滿的氧氣瓶")}，舊的拿去{(battery ? "充電" : "充氣")}", Color.LightBlue);
            Speech.Say(character, Talk.Chatter, Topic.Tidy, $"{gear.Name}的{(battery ? "電池" : "氧氣")}快沒了，我換一個。", "cwprecharge", 300f);
            return true;
        }

        /// <summary>Gear the bot carries (not worn diving gear: the diving modules swap that while it's in use).</summary>
        private static (Item, Item, bool) FindOwn(Character character, double now)
        {
            foreach (var gear in character.Inventory.FindAllItems(i => i.OwnInventory != null, recursive: true))
            {
                if (skip.TryGetValue(gear, out double until) && now < until) { continue; }
                if (DivingGear.IsDivingGear(gear) && character.HasEquippedItem(gear)) { continue; }
                var spent = SpentIn(gear, out bool battery);
                if (spent != null) { return (gear, spent, battery); }
            }
            return (null, null, false);
        }

        /// <summary>The nearest gear stored in a cabinet or locker of our sub that the bot may open.</summary>
        private static (Item, Item, bool) FindStored(Character character, double now)
        {
            Item bestGear = null, bestSpent = null;
            bool bestBattery = false;
            float bestDistance = float.MaxValue;
            foreach (var gear in Item.ItemList)
            {
                if (gear.Removed || gear.OwnInventory == null || gear.Container == null || gear.Illegitimate) { continue; }
                var root = gear.RootContainer;
                if (root == null || !Storage.IsStorage(root) || !WorldState.IsCrewSub(root.Submarine)) { continue; }
                if (skip.TryGetValue(gear, out double until) && now < until) { continue; }
                if (!root.HasAccess(character) || !root.IsInteractable(character) || !gear.IsInteractable(character)) { continue; }
                var spent = SpentIn(gear, out bool battery);
                if (spent == null) { continue; }
                float distance = Vector2.DistanceSquared(character.WorldPosition, root.WorldPosition);
                if (distance >= bestDistance) { continue; }
                bestDistance = distance;
                bestGear = gear;
                bestSpent = spent;
                bestBattery = battery;
            }
            return (bestGear, bestSpent, bestBattery);
        }

        /// <summary>Once per second: the swap under way finished, failed or timed out.</summary>
        internal static void Update()
        {
            if (job == null) { return; }
            double now = Timing.TotalTime;
            var current = job;
            var manager = (current.Bot?.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && manager.Objectives.Contains(current.Objective) && !current.Objective.Abandon && current.Bot.IsBot && WorldState.IsAvailable(current.Bot);
            if (running && now - current.Started < JobTimeout) { return; }
            // Always out of the bot's list: one knocked out (or taken over) would otherwise resume it later, untracked.
            manager?.Objectives.Remove(current.Objective);
            job = null;
            if (current.Objective.Swapped)
            {
                swapped++;
                return;
            }
            // Called away (a fight, a crisis) isn't a failure: tried again soon.
            if (current.Objective.Failure == null)
            {
                skip[current.Gear] = now + 60.0;
                return;
            }
            failed++;
            skip[current.Gear] = now + SkipTime;
            DebugConsole.NewMessage($"[CWP 充電] {current.Bot?.Name}：{current.Gear.Name} 沒換成（{current.Objective.Failure}）→ 20 分鐘內不再試", Color.Orange);
        }

        public static string Summary() => !Settings.Enabled ? "隨手充電換氣：關閉" :
            $"隨手充電換氣：換了 {swapped} 次、沒換成 {failed} 次{(job != null ? $"｜進行中：{job.Bot?.Name} → {job.Gear.Name}" : "")}";
    }

    /// <summary>Get a fresh tank/cell, go to the gear, swap, take the spent one to a shelf or dock.</summary>
    internal sealed class AIObjectiveSwapCharge : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp swap charge".ToIdentifier();
        public override bool AllowInAnySub => false;

        /// <summary>Fetch attempts (being called away mid-fetch starts a new one).</summary>
        private const int MaxFetches = 4;

        private readonly Item gear;
        private readonly Item spent;
        private readonly bool battery;
        private readonly float priority;
        private AIObjectiveGetItem fetch;
        private AIObjectiveGoTo goTo;
        private Item shelf;
        private bool finished;
        private int fetches, goToFailures, shelfTries;

        public bool Swapped { get; private set; }
        public string Failure { get; private set; }

        public AIObjectiveSwapCharge(Character character, AIObjectiveManager objectiveManager, Item gear, Item spent, bool battery, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.gear = gear;
            this.spent = spent;
            this.battery = battery;
            this.priority = priority;
        }

        public override float GetPriority()
        {
            Priority = finished ? 0f : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        private void Fail(string why)
        {
            Failure = why;
            finished = true;
            Abandon = true;
        }

        private void Done() => finished = true;

        private ItemContainer GearContainer => gear.GetComponent<ItemContainer>();

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            if (Swapped)
            {
                ActReturn();
                return;
            }
            if (gear.Removed || GearContainer == null) { Fail("東西不見了"); return; }
            // Someone else swapped it, took the gear, or the spent one is gone already.
            if (spent.Removed || spent.Container != gear) { Done(); return; }
            var owner = gear.GetRootInventoryOwner();
            if (owner is Character holder && holder != character) { Fail("被別人拿走了"); return; }

            var container = GearContainer;
            var fresh = character.Inventory.FindItem(i => i != spent && Recharge.IsFreshFor(i, container, battery, character), recursive: true);
            if (fresh == null)
            {
                if (fetch != null) { return; }
                // Called away mid-fetch (Reset clears the sub-objective) just starts another; only giving up fails.
                if (++fetches > MaxFetches) { Fail(battery ? "拿不到充飽的電池" : "拿不到滿的氧氣瓶"); return; }
                TryAddSubObjective(ref fetch,
                    () => new AIObjectiveGetItem(character, battery ? "mobilebattery".ToIdentifier() : Tags.OxygenSource, objectiveManager, equip: false, checkInventory: false)
                    {
                        ItemCount = 1,
                        AllowStealing = false,
                        SpeakIfFails = false,
                        AllowToFindDivingGear = false,
                        ItemFilter = i => Recharge.IsFreshFor(i, container, battery, character),
                        // From a shelf/dock first: that frees the spot the spent one goes to.
                        GetItemPriority = i => Storage.IsRefiller(i.Container, battery) ? 2f : 1f
                    },
                    onCompleted: () => RemoveSubObjective(ref fetch),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref fetch);
                        Fail(battery ? "拿不到充飽的電池" : "拿不到滿的氧氣瓶");
                    });
                return;
            }

            // Carried gear: swap on the spot. Stored gear: walk to its cabinet first.
            var target = owner == character ? null : gear.RootContainer ?? gear;
            if (target != null && !character.CanInteractWith(target))
            {
                GoTo(target, () => Fail("走不到那裡"));
                return;
            }
            RemoveSubObjective(ref goTo);
            Swap(fresh);
        }

        private void GoTo(Item target, Action failed)
        {
            if (goTo != null && goTo.Target != target) { RemoveSubObjective(ref goTo); }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f) { SpeakIfFails = false },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    if (++goToFailures >= 2) { failed(); }
                });
        }

        /// <summary>
        /// Like a player dragging the fresh one onto the spent one: they trade places (the spent one lands where the
        /// fresh one was, so no second free slot is needed). Otherwise the spent one out into a slot or a bag first.
        /// </summary>
        private void Swap(Item fresh)
        {
            var container = GearContainer;
            int slot = container.Inventory.FindIndex(spent);
            float before = spent.ConditionPercentage;
            if (slot >= 0) { container.Inventory.TryPutItem(fresh, slot, allowSwapping: true, allowCombine: false, character); }
            if (fresh.Container != gear)
            {
                if (spent.Container == gear && !(character.TryPutItemInAnySlot(spent) || Pockets.TryPack(character, spent)))
                {
                    Fail("身上沒有空位放舊的");
                    return;
                }
                if (!container.Inventory.TryPutItem(fresh, character))
                {
                    if (spent.GetRootInventoryOwner() == character) { container.Inventory.TryPutItem(spent, character); }
                    Fail("新的放不進去");
                    return;
                }
            }
            Swapped = true;
            goToFailures = 0;
            DebugConsole.NewMessage($"[CWP 充電] {character.Name}：{gear.Name} 換上 {fresh.Name}（{fresh.ConditionPercentage:0}%），換下的剩 {before:0}%", Color.LightGreen);
        }

        /// <summary>
        /// The spent one onto the nearest shelf/dock with room, put there directly when in reach (vanilla's move drops
        /// it on the floor if the shelf filled up meanwhile). No shelf with room: the bot keeps it, tidying takes it there later.
        /// </summary>
        private void ActReturn()
        {
            if (spent.Removed || spent.GetRootInventoryOwner() != character) { Done(); return; }
            if (shelf == null || shelf.Removed)
            {
                shelf = Storage.NearestRefiller(spent, battery, character, character.WorldPosition);
                if (shelf == null) { Done(); return; }
            }
            var container = shelf.GetComponent<ItemContainer>();
            if (container?.Inventory == null || !container.Inventory.CanBePut(spent))
            {
                shelf = null;
                if (++shelfTries > 2) { Done(); }
                return;
            }
            if (!character.CanInteractWith(shelf))
            {
                GoTo(shelf, Done);
                return;
            }
            RemoveSubObjective(ref goTo);
            if (container.Inventory.TryPutItem(spent, character))
            {
                DebugConsole.NewMessage($"[CWP 充電] {character.Name}：換下的 {spent.Name} 放上 {shelf.Name} {(battery ? "充電" : "充氣")}", Color.LightGreen);
            }
            Done();
        }

        public override void Reset()
        {
            base.Reset();
            fetch = null;
            goTo = null;
        }
    }
}
