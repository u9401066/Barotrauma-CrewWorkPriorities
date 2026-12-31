using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Takes one item to a deconstructor, runs it, waits for it and pockets what it was deconstructed for (2.20.5: the
    /// ingredient a medicine lacks). Vanilla's own objective walks off once the machine runs and never looks at the
    /// output; and it would run whatever else lies in the input. This one only starts a machine that is idle, powered,
    /// empty and has room for the product, stays by it, and gives up with a reason (<see cref="Failure"/>; null when it
    /// was only called away) when the item is gone, the machine is switched off, loses power or takes too long; the item
    /// is then taken back out, so the input isn't left blocked for the next run. The by-products stay in the output (or
    /// the cabinet the machine is linked to) for whoever needs them. Called away while the machine runs (first aid, an
    /// order), it walks back to the machine before anything else: from where it happened to stand it could take neither
    /// the product nor, on giving up, the item out, and stood idle until the time ran out (review of 2.20.5).
    /// </summary>
    internal sealed class AIObjectiveSalvage : AIObjective
    {
        private const int MaxApproaches = 3;
        /// <summary>The products are spawned a frame or two after the item is gone: looked for this long.</summary>
        private const double CollectWait = 4.0;
        /// <summary>Once the first one is seen, the rest of the batch gets this long to turn up.</summary>
        private const double CollectMore = 0.5;
        private const float UnpoweredLimit = 20f;

        public override Identifier Identifier { get; set; } = "cwp salvage".ToIdentifier();
        public override bool ConcurrentObjectives => true;

        public readonly Deconstructor Machine;
        public readonly Item Source;
        public readonly ItemPrefab Product;
        /// <summary>Optional consent check before fetching and again immediately before loading.</summary>
        internal System.Func<bool> Permit;
        public string Failure;
        /// <summary>Failed on the machine's state (in use, no power, full): worth trying again soon.</summary>
        public bool Busy;
        /// <summary>The machine was started with the item in it.</summary>
        public bool Started;
        /// <summary>The machine handed the item back: this kind can't be deconstructed here.</summary>
        public bool Refused;
        /// <summary>How many of the product turned up, and how many of those the bot took along.</summary>
        public int Made, Taken;
        private readonly string name;
        private readonly HashSet<Item> before = new HashSet<Item>(), seen = new HashSet<Item>();
        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;
        private int approaches;
        private double startedAt, goneAt, seenAt, limit;
        private float unpowered;
        private bool done;

        public AIObjectiveSalvage(Character character, AIObjectiveManager objectiveManager, Deconstructor machine, Item source, ItemPrefab product)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Machine = machine;
            Source = source;
            Product = product;
            name = source.Name;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => done;

        private void Fail(string reason, bool busy = false)
        {
            Failure = reason;
            Busy = busy;
            Abandon = true;
        }

        /// <summary>
        /// Why this machine can't take the item now (null: it can): running something, things of someone else in its
        /// input (starting it would deconstruct those too), no power, no room for the product.
        /// </summary>
        internal static string WhyNot(Deconstructor machine, Item source, ItemPrefab product)
        {
            if (machine.IsActive) { return "分解機正在拆別的東西"; }
            if (machine.InputContainer.Inventory.AllItems.Any(i => i != source)) { return "分解機的輸入格有別人的東西（不替別人拆）"; }
            if (!machine.HasPower) { return "分解機沒電"; }
            if (!machine.OutputContainer.Inventory.CanProbablyBePut(product, product.Health)) { return "分解機的輸出格滿了"; }
            return null;
        }

        public override void Act(float deltaTime)
        {
            var station = Machine.Item;
            if (station.Removed || station.Condition <= 0f) { Fail("分解機壞了"); return; }
            if (Started) { Watch(station, deltaTime); return; }
            var input = Machine.InputContainer.Inventory;
            if (Source.Removed) { Fail($"{name} 不見了"); return; }
            if (Source.GetRootInventoryOwner() is Character holder && holder != character) { Fail($"{name} 被{holder.Name}拿走了"); return; }
            // Asked before the walk as well as at the machine: no trip for a machine that can't take it.
            if (WhyNot(Machine, Source, Product) is string why) { Fail(why, busy: true); return; }
            if (Source.ParentInventory != input && Source.GetRootInventoryOwner() != character)
            {
                if (getItem == null && Permit != null && !Permit()) { Fail("原料已受保護或許可已失效"); return; }
                TryAddSubObjective(ref getItem,
                    () => new AIObjectiveGetItem(character, Source, objectiveManager, equip: false, priorityModifier: 1f)
                    {
                        MustBeSpecificItem = true,
                        AllowStealing = false,
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => Fail($"拿不到{name}"));
                return;
            }
            RemoveSubObjective(ref getItem);
            if (!AtMachine(station)) { return; }
            if (Permit != null && !Permit()) { Fail("原料已受保護或許可已失效"); return; }
            if (Source.ParentInventory != input && !input.TryPutItem(Source, character)) { Fail($"{name} 放不進分解機"); return; }
            before.UnionWith(Products());
            ItemLedger.Deconstruct(Machine, character, "分解取料"); // 2.22.2 (ADDENDUM §11.3): through the item-removal ledger.
            if (!Machine.IsActive) { Fail("分解機沒有啟動"); return; }
            Started = true;
            startedAt = GameClock.Now;
            // Vanilla's time for one item at this machine, with room for low voltage; a talent only makes it shorter.
            limit = Source.Prefab.DeconstructTime / System.Math.Max(0.1f, Machine.DeconstructionSpeed) * 3.0 + 30.0;
        }

        /// <summary>
        /// Walks to the machine; true once it is within reach. Each walk counts as an approach (three in a row without
        /// getting there end the run); being there starts the count again.
        /// </summary>
        private bool AtMachine(Item station)
        {
            if (character.CanInteractWith(station, checkLinked: false))
            {
                RemoveSubObjective(ref goTo);
                approaches = 0;
                return true;
            }
            TryAddSubObjective(ref goTo,
                () =>
                {
                    approaches++;
                    return new AIObjectiveGoTo(station, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                    {
                        SpeakIfFails = false
                    };
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () => Fail("走不到分解機"));
            if (approaches > MaxApproaches) { Fail("搆不到分解機"); }
            return false;
        }

        /// <summary>The machine runs: stay by it until the item is gone, then take what it was deconstructed for.</summary>
        private void Watch(Item station, float deltaTime)
        {
            double now = GameClock.Now;
            bool gone = Source.Removed || Entity.Spawner?.IsInRemoveQueue(Source) == true;
            if (!gone && Source.ParentInventory != Machine.InputContainer.Inventory)
            {
                // Handed back (vanilla puts what it can't deconstruct into the output) or taken out by someone.
                Refused = Source.ParentInventory == Machine.OutputContainer.Inventory;
                Fail(Refused ? $"{name} 拆不了（分解機退回來了）" : $"{name} 被拿出分解機");
                return;
            }
            // Back from whatever called it away: the waits below only count, and only end, at the machine.
            if (!AtMachine(station)) { return; }
            SteeringManager.Reset();
            if (gone)
            {
                if (goneAt <= 0.0) { goneAt = now; }
                Collect(station);
                if (Made > 0 && seenAt <= 0.0) { seenAt = now; }
                if (Made > 0 ? now - seenAt < CollectMore : now - goneAt < CollectWait) { return; }
                done = true;
                IsCompleted = true;
                return;
            }
            unpowered = Machine.HasPower ? 0f : unpowered + deltaTime;
            bool dark = unpowered > UnpoweredLimit;
            string why = !Machine.IsActive ? "分解機被關掉了" : dark ? $"分解機沒電超過 {UnpoweredLimit:0} 秒" : now - startedAt > limit ? $"等了 {limit:0} 秒還沒拆完" : null;
            if (why == null) { return; }
            TakeBack();
            Fail(why, busy: dark);
        }

        /// <summary>
        /// A run given up at the machine: it is switched off (only our item is in it: the input is locked while it runs)
        /// and the item comes back out. Left in, it would block every later run ("someone else's things in the input").
        /// </summary>
        private void TakeBack()
        {
            if (Machine.IsActive) { Machine.SetActive(false, character, createNetworkEvent: true); }
            if (Source.ParentInventory == Machine.InputContainer.Inventory && !character.Inventory.TryPutItem(Source, character, CharacterInventory.AnySlot)) { Source.Drop(character); }
        }

        /// <summary>The product's items in the machine's output and in the containers it empties itself into.</summary>
        private IEnumerable<Item> Products()
        {
            var inventories = new List<Inventory> { Machine.OutputContainer.Inventory };
            foreach (var linked in Machine.Item.linkedTo)
            {
                if (linked is Item other && !other.Removed && other.GetComponent<Fabricator>() == null && other.GetComponent<ItemContainer>()?.Inventory is Inventory inventory) { inventories.Add(inventory); }
            }
            return inventories.SelectMany(i => i.AllItems).Where(i => i.Prefab == Product && !i.Removed);
        }

        /// <summary>
        /// Counts what turned up and takes it out of the machine's output while the bot can reach it and has room; what
        /// doesn't fit, or went on into a linked cabinet, stays there for the next trip.
        /// </summary>
        private void Collect(Item station)
        {
            var output = Machine.OutputContainer.Inventory;
            foreach (var item in Products().ToList())
            {
                if (before.Contains(item) || !seen.Add(item)) { continue; }
                Made++;
                if (item.ParentInventory == output && character.CanInteractWith(station, checkLinked: false) && character.Inventory.TryPutItem(item, character, CharacterInventory.AnySlot)) { Taken++; }
            }
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            goTo = null;
        }
    }
}
