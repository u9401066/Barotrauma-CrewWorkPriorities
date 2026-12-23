using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The haul and mining orders at work (and, 2.22.7, the salvage haul of a board job: AIObjectiveHaul.Salvage.cs) (<see cref="Haul"/>, <see cref="Mining"/>): out, take one thing after the
    /// other, home when full, hurt or called back, put everything away, out again while there is something left.
    /// </summary>
    internal sealed partial class AIObjectiveHaul : AIObjective
    {
        private const double ItemCooldown = 120.0;
        private const float FetchTimeout = 90f;
        /// <summary>Something loose right beside the bot: ore that fell into a crack of the rock is left sooner (90 s on the K-01, 12-24).</summary>
        private const float NearTimeout = 25f;

        public override Identifier Identifier { get; set; } = Haul.OrderId;
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => character.CurrentHull == null || queue.Any(i => i.CurrentHull == null || !HomeScope.IsHome(i.Submarine));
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
                // Already where it belongs: stored aboard, or anything of our own station's (never hauled to the sub, 2.20.6).
                if (other.Submarine != null && ((WorldState.IsCrewSub(other.Submarine) && other.ParentInventory != null) || HomeScope.PlaceOf(other.Submarine) == HomePlace.Station)) { continue; }
                Queue(other);
            }
            int added = queue.Count - before;
            Haul.Log(character, $"接到搬運：{item.Name}{(added > 1 ? $" 和旁邊同樣的 {added - 1} 件" : "")}（{Where(item)}）→ 搬回船上收好（共 {queue.Count} 件待搬）");
            Speech.Say(character, Talk.Report, Topic.Escort, added > 1 ? $"好，我把這 {added} 個{item.Name}搬回船上。" : $"好，我把{item.Name}搬回船上。", $"cwphaul{character.ID}", 10f);
        }

        private static string Where(Item item) =>
            item.CurrentHull != null ? $"{Storage.HullName(item.CurrentHull)}{(WorldState.IsCrewSub(item.Submarine) ? "" : $"@{item.Submarine?.Info?.Name}")}" : "船外";

        /// <summary>The last time the order manager asked for its priority (not anymore once the order is gone).</summary>
        internal double LastUpdate { get; private set; } = GameClock.Now;

        /// <summary>The same order again: what the replaced one already carries and put away goes on with this one.</summary>
        internal void TakeOver(AIObjectiveHaul old)
        {
            carried.AddRange(old.carried.Where(i => !carried.Contains(i)));
            leftBehind.UnionWith(old.leftBehind);
            stowed += old.stowed;
            cutLoose.UnionWith(old.cutLoose);
            handled.UnionWith(old.handled);
        }

        public override float GetPriority()
        {
            LastUpdate = GameClock.Now;
            // Nothing to mine around here, or waiting aboard for the danger out there to pass: its usual work meanwhile.
            if (finished || StillResting() || !Config.Enabled || !Config.IsAuthority || (wait.Waiting(GameClock.Now) && Aboard && carried.Count == 0))
            {
                Priority = 0f;
                return Priority;
            }
            // 2.22.7 (K3): a salvage haul is a board job's trip, not an order: its fixed priority (Executor.Trips ranks it the same).
            if (IsSalvage)
            {
                Priority = salvagePriority;
                return Priority;
            }
            Priority = objectiveManager.IsOrder(this)
                ? Math.Max(objectiveManager.GetOrderPriority(this), AIObjectiveManager.LowestOrderPriority)
                : AIObjectiveManager.LowestOrderPriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        private bool Aboard => character.CurrentHull != null && HomeScope.IsHome(character.Submarine);

        /// <summary>
        /// The order it's working on, out there: find safety shouldn't pull it home (see <see cref="Escort.KeepsOut"/>). 2.22.7
        /// review (salvage-1): a salvage haul low on air is not in the field, so find safety may take it home (Ref R94).
        /// </summary>
        internal bool InField => !finished && !Abandon && (objectiveManager.CurrentOrder == this || (IsSalvage && objectiveManager.CurrentObjective == this && !SalvageAirLow(out _))) && !Aboard;

        public override void Act(float deltaTime)
        {
            if (finished || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            Settle();
            CountCut();
            // 2.22.7 (K3): a salvage haul's items may lie in a container or on a wreck's corpse; only gone or taken ones leave the list.
            if (IsSalvage)
            {
                queue.RemoveAll(SalvageGone);
                // 2.22.8 (K4): a low tank aboard is swapped first (AIObjectiveHaul.Salvage.cs); the haul waits for it.
                if (SalvageAirCheck()) { return; }
            }
            else { queue.RemoveAll(i => i.Removed || (i.GetRootInventoryOwner() is Character c && c != character) || (i.ParentInventory != null && i.GetRootInventoryOwner() != character)); }
            foreach (var i in queue.Where(i => i.GetRootInventoryOwner() == character).ToList())
            {
                queue.Remove(i);
                TakeUp(i);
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
                // 2.22.7 recheck 2 (r2a-2): stopped aboard for air before anything was brought: the site job's Abort ends it.
                if (SalvageAirOut != null) { return; }
                Finish();
                return;
            }
            Fetch(next, deltaTime);
        }

        /// <summary>It is on the bot now.</summary>
        private void TakeUp(Item item)
        {
            carried.Add(item);
            handled.Add(item);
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
                TakeUp(i);
                Haul.Log(character, $"{(Gathering.ByHand(i) ? "徒手採到" : "拿到")} {i.Name}｜{Status}");
            }
        }

        /// <summary>The next thing on the list; one it found no way to a moment ago (<see cref="TryLater"/>) only when there is nothing else.</summary>
        private Item NextItem(double now)
        {
            Adopt();
            // Gone from where it lay (picked up by someone, put into a cabinet): off the list.
            queue.RemoveAll(i => !Wanted(i) && i.GetRootInventoryOwner() != character);
            return Nearest(now, resting: false) ?? Nearest(now, resting: true);
        }

        /// <summary>The nearest thing on the list; without a cutter that works, a mineral only once nothing is left to take by hand.</summary>
        private Item Nearest(double now, bool resting)
        {
            Item best = null, ore = null;
            float bestDistance = float.MaxValue, oreDistance = float.MaxValue;
            foreach (var i in queue)
            {
                if (failed.TryGetValue(i, out double until) && now < until) { continue; }
                if (!Wanted(i) || (farRest.TryGetValue(i, out double rest) && now < rest) != resting) { continue; }
                float d = Vector2.DistanceSquared(i.WorldPosition, character.WorldPosition);
                if (NeedsCutter(i))
                {
                    if (d < oreDistance)
                    {
                        ore = i;
                        oreDistance = d;
                    }
                }
                else if (d < bestDistance)
                {
                    best = i;
                    bestDistance = d;
                }
            }
            if (ore == null) { return best; }
            return best == null || (oreDistance < bestDistance && Cutters.CanCut(character)) ? ore : best;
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
    }
}
