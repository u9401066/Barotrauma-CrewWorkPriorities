// 2.22.1 P3: the bin's Decon jobs (SPEC §6.3): each item in a bin, one Restock job (task Decon, Upkeep class, chore value 1),
// to the nearest idle deconstructor at home (the station's too, for this job only) with AIObjectiveSalvage; what comes out
// is the crew's (recorded to the bin's side) and goes to its storage home.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The deconstruct bin's jobs.</summary>
    internal static partial class DeconBins
    {
        /// <summary>Decon jobs offered at once.</summary>
        private const int MaxJobs = 2;

        /// <summary>
        /// Docked with the loop on (StockTargets' step): each item waiting in a bin with no job yet, the take gate free for the
        /// bin's own job (forDeconBin: a player's hands and open containers still win) and an idle deconstructor of ours that
        /// gives something for it, becomes one Decon job.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!Fixes.DeconBin.On || BulkHaul.OnDeconBin) { return; } // 2.23.0 K4: a full bin goes by crate
            Look(now);
            int open = StockTargets.Jobs.Count(j => j.Task == HomeTask.Decon);
            foreach (var item in waiting.ToList())
            {
                if (open >= MaxJobs) { return; }
                var key = new WorkKey(WorkKind.Restock, item.ID, (int)HomeTask.Decon);
                if (StockTargets.Jobs.Any(j => j.Key.Equals(key)) || StockTargets.Skipped(item, now)) { continue; }
                if (TakeGate.Judge(item, null, forDeconBin: true) != PlayerFirstVerdict.Free) { continue; }
                var machine = Machine(item, item.WorldPosition, now);
                if (machine == null)
                {
                    if (Machines().All(d => Product(item, d) == null)) { Cannot(item, "家裡的解構儀拆不出東西"); }
                    continue;
                }
                var bin = item.Container;
                var job = new StockTargets.StockJob { Key = key, Task = HomeTask.Decon, Item = item, Machine = machine, Side = HomeScope.PlaceOf(bin?.Submarine) };
                var place = HomeScope.PlaceOf(bin?.Submarine) == HomePlace.Station || HomeScope.PlaceOf(machine.Item.Submarine) == HomePlace.Station ? HomePlace.Station : HomePlace.Sub;
                if (StockTargets.Offer(job, $"拆解箱：拆{item.Name}", HomeValue.OfChore(HomeTask.Decon, 1f), item.CurrentHull, place, null, bot => Start(job, bot), null,
                    () => job.Bot != null ? job.Objective is AIObjectiveSalvage run && !run.IsCompleted && !run.Abandon : Holds(item) && !cannot.Contains(item)))
                {
                    open++;
                }
            }
        }

        /// <summary>Our working deconstructors at home (ItemScan), never a resident's machine.</summary>
        private static List<Deconstructor> Machines() => ItemScan.Of(ScanBucket.Deconstructor).Select(i => i.GetComponent<Deconstructor>())
            .Where(d => d != null && !d.Item.Removed && d.Item.Condition > 0f && d.InputContainer != null && d.OutputContainer != null &&
                HomeScope.IsHome(d.Item.Submarine) && !HomeScope.IsHarborMachine(d.Item)).ToList();

        /// <summary>
        /// The nearest idle deconstructor that gives something for the item (AIObjectiveSalvage.WhyNot: not running, nobody
        /// else's things in its input, powered, room for the product), with no player at it or touching it within playerhold.
        /// </summary>
        private static Deconstructor Machine(Item item, Vector2 near, double now) =>
            Machines().Where(d => Product(item, d) is ItemPrefab p && AIObjectiveSalvage.WhyNot(d, item, p) == null && !StockTargets.PlayerAt(d.Item) &&
                    PlayerTouch.Since(d.Item, now) >= Fixes.PlayerHold.Value)
                .OrderBy(d => Vector2.DistanceSquared(d.Item.WorldPosition, near)).FirstOrDefault();

        /// <summary>
        /// What the machine gives for the item at its condition (the product AIObjectiveSalvage waits for), null: nothing
        /// (Deconstructor.cs:157-171: the outputs valid for that deconstructor, no other item needed; Empties.MachineYields).
        /// </summary>
        private static ItemPrefab Product(Item item, Deconstructor machine)
        {
            if (!Empties.MachineYields(item, machine.Item)) { return null; }
            float share = item.MaxCondition > 0f ? item.Condition / item.MaxCondition : 0f;
            foreach (var d in item.Prefab.DeconstructItems)
            {
                if (d.RequiredOtherItem.Length > 0 || !d.IsValidDeconstructor(machine.Item) || share < d.MinCondition || share > d.MaxCondition) { continue; }
                if (ItemPrefab.Prefabs.TryGet(d.ItemIdentifier, out var prefab)) { return prefab; }
            }
            return null;
        }

        /// <summary>The item stays in the bin: said once ("拆不了"), no more jobs for it.</summary>
        private static void Cannot(Item item, string why)
        {
            if (!cannot.Add(item)) { return; }
            waiting.Remove(item);
            Journal.Note("庫存", $"拆解箱裡的 {item.Name} {why}，留在箱子裡");
        }

        /// <summary>
        /// Granted: the nearest idle machine from where the bot stands now, the bin's own take gate (forDeconBin), then one
        /// run with AIObjectiveSalvage at the home job's priority; what the bot and the machine hold before is remembered.
        /// </summary>
        private static AIObjective Start(StockTargets.StockJob job, Character bot)
        {
            var item = job.Item;
            double now = GameClock.Now;
            if (item.Removed || !Holds(item) || bot.AIController is not HumanAIController ai) { return null; }
            if (TakeGate.Judge(item, null, forDeconBin: true) != PlayerFirstVerdict.Free) { return null; }
            var machine = Machine(item, bot.WorldPosition, now) ?? job.Machine;
            var product = machine == null ? null : Product(item, machine);
            if (product == null || AIObjectiveSalvage.WhyNot(machine, item, product) != null || !machine.Item.IsInteractable(bot)) { return null; }
            job.Machine = machine;
            job.Before = new HashSet<Item>(bot.Inventory.AllItems.Concat(machine.OutputContainer.Inventory.AllItems));
            var manager = ai.ObjectiveManager;
            var objective = new AIObjectiveSalvage(bot, manager, machine, item, product);
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Craft, $"拆{item.Name}", Fixes.HomeJobPriority.Value, Cond.Peace));
            if (!manager.Objectives.Contains(objective)) { return null; }
            Journal.Note("庫存", $"{bot.Name} 把拆解箱裡的 {item.Name} 拿去 {machine.Item.Name} 拆（@ {Storage.HullName(machine.Item.CurrentHull)}）");
            return objective;
        }

        /// <summary>
        /// A Decon job ended. Done: what came out (in the bot's pockets or the machine's output) is the crew's, recorded to the
        /// bin's side, and what the bot holds goes to its storage home. Refused by the machine: it can't be taken apart here (said
        /// once). Otherwise the item goes back into its bin and waits a while.
        /// </summary>
        internal static void Ended(StockTargets.StockJob job, LeaseEnd end, string why, double now)
        {
            var item = job.Item;
            var bot = job.Bot;
            if (bot == null || job.Machine == null) { return; }
            var salvage = job.Objective as AIObjectiveSalvage;
            if (salvage != null && salvage.Started && item.Removed)
            {
                var made = bot.Inventory.AllItems.Concat(job.Machine.OutputContainer.Inventory.AllItems).Where(i => !i.Removed && !job.Before.Contains(i)).ToList();
                // What comes out belongs where the bin is (a sub bin's run in the station's deconstructor is still the crew's).
                var home = job.Side == HomePlace.Station ? HomePlace.Station : HomePlace.Sub;
                foreach (var i in made) { HomeScope.Record(i, home); }
                if (bot.AIController is HumanAIController ai) { foreach (var i in made.Where(i => i.GetRootInventoryOwner() == bot)) { ai.StoreItem(i); } }
                Journal.Note("庫存", $"{bot.Name} 拆好 {(item.Removed ? item.Prefab.Name.Value : item.Name)}：{(made.Count > 0 ? string.Join("、", made.GroupBy(i => i.Name).Select(g => $"{g.Key} ×{g.Count()}")) : "沒拆出東西")}");
                return;
            }
            if (salvage?.Refused == true) { Cannot(item, "解構儀退回來（拆不了）"); }
            else { StockTargets.SkipAfter(end, item, now); }
            if (!item.Removed && item.GetRootInventoryOwner() == bot && bot.AIController is HumanAIController back && BinOf(item, now) is ItemContainer bin)
            {
                var move = new AIObjectiveMoveItem(bot, item, back.ObjectiveManager, null, bin) { DropIfFails = true, Equip = false };
                Executor.Trips.Add(back.ObjectiveManager, move, new TripInfo(GearKind.Stow, $"放回拆解箱→{item.Name}", Fixes.HomeJobPriority.Value, Cond.Peace));
            }
            Journal.Note("庫存", $"{bot.Name} 拆 {item.Name} 沒拆成（{salvage?.Failure ?? (string.IsNullOrEmpty(why) ? end.ToString() : why)}）");
        }

        /// <summary>The nearest bin with room for the item (to put back what a run gave up on).</summary>
        private static ItemContainer BinOf(Item item, double now)
        {
            Look(now);
            return bins.Select(b => b.GetComponent<ItemContainer>()).Where(c => c?.Inventory != null && c.Inventory.CanBePut(item))
                .OrderBy(c => Vector2.DistanceSquared(c.Item.WorldPosition, item.WorldPosition)).FirstOrDefault();
        }
    }
}
