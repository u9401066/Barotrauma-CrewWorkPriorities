using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What a rod job at the reactor does.</summary>
    internal enum RodJob
    {
        /// <summary>One out, one in, in the same frame (or the first rod into an empty reactor).</summary>
        Swap,
        /// <summary>2.20.7: the next rod goes in beside the weakest, which burns to 0 there.</summary>
        Beside,
        /// <summary>A leftover goes in as an extra while the others carry the load (a chore).</summary>
        BurnUp,
        /// <summary>Overheating: the rods the load doesn't need come out.</summary>
        Relieve,
        /// <summary>2.20.7: burnt-out rods come out (a chore).</summary>
        Clear
    }

    /// <summary>
    /// Takes the spare rod to the reactor and, standing at it, swaps it for the worn one in a single frame, or puts it in
    /// beside the others (2.20.7), or only takes rods out (the surplus, or burnt-out ones). Everything is checked again right
    /// before; if the new rod doesn't go in, the old one goes back. Burnt-out rods are cleared out on the same visit. What
    /// comes out stays with the bot in <see cref="TakenOut"/>: the reactor fuel puts it away afterwards (2.20.7; vanilla's
    /// put-away with &lt;ReactorFuel putaway="false"&gt;).
    /// </summary>
    internal sealed class AIObjectiveSwapRod : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp swap rod".ToIdentifier();
        public override bool AllowInAnySub => true;

        public readonly RodJob Job;
        /// <summary>The rod that goes in (null: only taking out).</summary>
        public readonly Item Spare;
        /// <summary>The rod that comes out in exchange (a swap).</summary>
        public readonly Item Worn;
        /// <summary>The weakest rod that stays to burn down (beside).</summary>
        public readonly Item Beside;
        /// <summary>The spare goes in next to the rods already there, nothing comes out but burnt-out ones.</summary>
        public bool Add => Job == RodJob.Beside || Job == RodJob.BurnUp;
        /// <summary>Swapped (or taken out); <see cref="Result"/> says how.</summary>
        public bool Done { get; private set; }
        public string Result { get; private set; }
        public string Failure { get; private set; }
        /// <summary>At the reactor, waiting for the worn rod to burn down to the recycle line (why); null while not waiting.</summary>
        public string Holding { get; private set; }
        /// <summary>The rods this bot took out (in its pockets, or dropped when they were full), to be put away.</summary>
        public readonly List<Item> TakenOut = new List<Item>();

        private readonly Item reactorItem;
        private readonly Reactor reactor;
        private readonly ItemContainer container;
        /// <summary>Asked at the reactor right before the swap: why to wait (null: swap now).</summary>
        private readonly Func<string> hold;
        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;

        public AIObjectiveSwapRod(Character character, AIObjectiveManager manager, Item reactorItem, Reactor reactor, ItemContainer container, RodJob job,
            Item spare, Item worn, Item beside, Func<string> hold = null)
            : base(character, manager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.reactorItem = reactorItem;
            this.reactor = reactor;
            this.container = container;
            Job = job;
            Spare = spare;
            Worn = worn;
            Beside = beside;
            this.hold = hold;
        }

        /// <summary>The job in words ("換燃料棒→", for the trip's label and the status).</summary>
        public string What => Job switch
        {
            RodJob.Beside => "加燃料棒讓舊的燒完→",
            RodJob.BurnUp => "燒完剩下的燃料棒→",
            RodJob.Relieve => "拿出多的燃料棒←",
            RodJob.Clear => "清掉燒完的燃料棒←",
            _ => "換燃料棒→"
        };

        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            return Priority;
        }

        public override bool CheckObjectiveState() => IsCompleted;

        private void Fail(string reason)
        {
            Failure = reason;
            Abandon = true;
        }

        public override void Act(float deltaTime)
        {
            if (Done || Failure != null) { return; }
            if (reactorItem.Removed || reactorItem.Condition <= 0f) { Fail("反應爐壞了"); return; }
            if (Spare != null)
            {
                if (Spare.Removed) { Fail("備用燃料棒不見了"); return; }
                if (container.Inventory.Contains(Spare)) { Fail("燃料棒已經有人放進去了"); return; }
                if (!Spare.IsOwnedBy(character))
                {
                    if (Spare.GetRootInventoryOwner() is Character) { Fail("備用燃料棒被別人拿走了"); return; }
                    TryAddSubObjective(ref getItem,
                        () => new AIObjectiveGetItem(character, Spare, objectiveManager, equip: false)
                        {
                            MustBeSpecificItem = true,
                            AllowStealing = false,
                            SpeakIfFails = false
                        },
                        onCompleted: () => RemoveSubObjective(ref getItem),
                        onAbandon: () => Fail("拿不到備用燃料棒"));
                    return;
                }
            }
            if (WhyNot() is string wrong) { Fail(wrong); return; }
            if (!character.CanInteractWith(reactorItem, checkLinked: false))
            {
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(reactorItem, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 50f) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Fail("走不到反應爐"));
                return;
            }
            RemoveSubObjective(ref goTo);
            // 2.20.7: with the new rod in hand, wait for the worn one to burn down to the recycle line (standing there).
            if (Job == RodJob.Swap && Spare != null && Worn != null && hold?.Invoke() is string why)
            {
                Holding = why;
                SteeringManager.Reset();
                return;
            }
            Swap();
        }

        /// <summary>Someone else changed the rods meanwhile, or the reactor no longer takes this job: why (null: carry on).</summary>
        private string WhyNot()
        {
            if (Worn != null && !container.Inventory.Contains(Worn)) { return "燃料棒已經有人換過了"; }
            if (Job == RodJob.Swap && Worn == null && ReactorFuel.LiveRods(container).Any()) { return "已經有人放燃料棒了"; }
            if (Add && Spare != null && !ReactorFuel.Room(container)) { return "反應爐沒有空的槽"; }
            // Two rods at once only while automatic control rebalances the heat (the room caught fire in 2.11.0 without it).
            if (Add && !ReactorFuel.AddSafe(reactor)) { return "反應爐改成手動或訊號控制了，不多放一根"; }
            if (Job == RodJob.Clear && !ReactorFuel.Rods(container).Any(i => i.Condition <= 0f)) { return "已經沒有燒完的燃料棒"; }
            return null;
        }

        private void Swap()
        {
            var inventory = container.Inventory;
            float before = ReactorFuel.Total(container);
            float temperature = reactor.Temperature;
            var spent = ReactorFuel.Rods(container).Where(i => i.Condition <= 0f && i != Worn).ToList();
            foreach (var rod in spent) { TakeOut(rod); }
            string cleared = spent.Count > 0 ? $"，清掉 {spent.Count} 根用完的" : "";
            if (Job == RodJob.Clear)
            {
                Finish(before, temperature, $"清掉燒完的 {string.Join("、", spent.Select(r => r.Name))}");
                return;
            }
            if (Spare == null)
            {
                // Overheating: everything that isn't needed for the load, in one go.
                var surplus = ReactorFuel.Surplus(container, ReactorFuel.NeededNow(reactor));
                if (surplus.Count == 0)
                {
                    if (spent.Count > 0) { Finish(before, temperature, $"沒有多的燃料棒了{cleared}"); } else { Fail("已經沒有多的燃料棒"); }
                    return;
                }
                foreach (var rod in surplus) { TakeOut(rod); }
                Finish(before, temperature, $"拿出多的燃料棒 {string.Join("、", surplus.Select(r => $"{r.Name}（{r.ConditionPercentage:0}%）"))}{cleared}");
                return;
            }
            if (Put(character, container, Spare, Worn, TakenOut) is string failed)
            {
                Fail(failed);
                return;
            }
            string what = Job switch
            {
                RodJob.Beside => $"加入 {Spare.Name}（{Spare.ConditionPercentage:0}%）" +
                    (Beside != null && !Beside.Removed && inventory.Contains(Beside) ? $"，讓舊的 {Beside.Name}（{Beside.ConditionPercentage:0}%）燒完" : ""),
                RodJob.BurnUp => $"加上剩下的 {Spare.Name}（{Spare.ConditionPercentage:0}%）",
                _ => $"換上 {Spare.Name}（{Spare.ConditionPercentage:0}%）" + (Worn != null ? $"，拿出 {Worn.Name}（{Worn.ConditionPercentage:0}%）" : "")
            };
            Finish(before, temperature, what + cleared);
        }

        private void Finish(float before, float temperature, string what)
        {
            // 2.20.6: vanilla's put-away (2.20.7 leaves them with the bot; the reactor fuel puts them away).
            if (!ReactorFuel.Settings.PutAway && character.AIController is HumanAIController ai)
            {
                foreach (var rod in TakenOut.Where(r => !r.Removed).ToList()) { ai.StoreItem(rod); }
            }
            Result = $"{what}：燃料量 {before:0} → {ReactorFuel.Total(container):0}，換的時候溫度 {temperature:0}";
            Done = true;
            IsCompleted = true;
        }

        /// <summary>Into a pocket, else onto the floor (put away afterwards either way).</summary>
        private bool TakeOut(Item rod) => TakeOut(character, container, rod, TakenOut);

        /// <summary>Takes a rod out of the reactor into <paramref name="character"/>'s pocket, else onto the floor; true when it is out.</summary>
        private static bool TakeOut(Character character, ItemContainer container, Item rod, List<Item> takenOut)
        {
            if (!character.Inventory.TryPutItem(rod, character, CharacterInventory.AnySlot)) { rod.Drop(character); }
            bool isOut = !container.Inventory.Contains(rod);
            if (isOut && !takenOut.Contains(rod)) { takenOut.Add(rod); }
            return isOut;
        }

        /// <summary>
        /// The swap's one frame: <paramref name="worn"/> out (if any), <paramref name="spare"/> in; if the spare doesn't go in,
        /// the worn rod goes back (never leave the reactor without the rod it had). Null when done, else why not.
        /// </summary>
        private static string Put(Character character, ItemContainer container, Item spare, Item worn, List<Item> takenOut)
        {
            var inventory = container.Inventory;
            if (worn != null && !TakeOut(character, container, worn, takenOut)) { return $"{worn.Name} 拿不出來"; }
            if (!inventory.TryPutItem(spare, character))
            {
                if (worn != null && inventory.TryPutItem(worn, character)) { takenOut.Remove(worn); }
                return $"{spare.Name} 放不進去";
            }
            return null;
        }

        /// <summary>
        /// The one-frame swap at the reactor for the warden (2.21.0, <see cref="AIObjectiveFuelWatch"/>), the same as a rod job's:
        /// burnt-out rods (other than <paramref name="worn"/>) out first, then <paramref name="worn"/> out and
        /// <paramref name="spare"/> in. Null when done, else why not; <paramref name="cleared"/>: burnt-out rods taken out.
        /// </summary>
        internal static string Exchange(Character character, ItemContainer container, Item spare, Item worn, List<Item> takenOut, out int cleared)
        {
            var spent = ReactorFuel.Rods(container).Where(i => i.Condition <= 0f && i != worn).ToList();
            foreach (var rod in spent) { TakeOut(character, container, rod, takenOut); }
            cleared = spent.Count;
            if (spare == null || spare.Removed) { return "沒有下一根燃料棒"; }
            return Put(character, container, spare, worn, takenOut);
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            goTo = null;
        }
    }
}
