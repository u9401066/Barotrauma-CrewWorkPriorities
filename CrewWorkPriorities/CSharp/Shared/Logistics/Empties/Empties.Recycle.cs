using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Recycling at the fabricator with the item's own recycle recipe (the way AmmoStock recycles empty boxes: a fabricator
    /// that can start it now, ingredients the bot may use, <see cref="AIObjectiveFabricate"/>), up to &lt;Empties batch&gt;
    /// of the same kind at once. Materials are reserved like the other planners: nothing another batch or salvage run is
    /// carrying, nothing in a fabricator at work, and never below what the sub keeps of it (the departure checklist's
    /// count, the medical kit's need; blood never). What comes out is taken to its own cabinet.
    /// </summary>
    internal static partial class Empties
    {
        /// <summary>A recycle batch to start: where, the recipe, every ingredient (all sets), the spent ones among them, how many sets.</summary>
        internal sealed class Batch
        {
            public Fabricator Fab;
            public FabricationRecipe Recipe;
            public List<Item> Items;
            public List<Item> Spent;
            public int Sets;
        }

        /// <summary>A batch running in a fabricator, watched until it finishes.</summary>
        private sealed class Running
        {
            public Fabricator Fab;
            public FabricationRecipe Recipe;
            public Character Bot;
            public HashSet<Item> Before;
            public int Sets;
            public string What;
            public double Since;
        }

        private const double RunningLimit = 400.0;
        /// <summary>What we made waits this long in the output before it is taken away (the player may come for it).</summary>
        private const double MadeSettle = 5.0;
        /// <summary>... and is offered again this long after nobody came for it; the survey goes on meanwhile (each piece in turn would hold it back for good).</summary>
        private const double MadeAgain = 60.0;
        /// <summary>A kind that couldn't be recycled a moment ago (no fabricator, no materials) is not worked out again for this long.</summary>
        private const double NoBatchHold = 30.0;
        private static List<Running> running => Mine.running;
        private static Dictionary<Item, double> made => Mine.made;
        /// <summary>The one a trip was offered for last, and until when none is offered since nobody came for that one.</summary>
        private static ref Item madeOffered => ref Mine.madeOffered;
        private static ref double madeHold => ref Mine.madeHold;
        /// <summary>
        /// Why a kind can't be recycled, until when: forty spent rods with no uranium aboard are one question, not forty;
        /// a batch whose trip failed holds its kind for <see cref="SkipTime"/>.
        /// </summary>
        private static Dictionary<ItemPrefab, (double Until, string Why)> noBatch => Mine.noBatch;

        /// <summary>
        /// A recycle batch for this spent item now (null with the reason): &lt;Empties recycle="auto"&gt;, its recipe, a free
        /// fabricator that makes it for this bot, and every ingredient for at least one set with the item itself in it.
        /// </summary>
        internal static Batch PlanRecycle(Item spent, Character bot, out string why)
        {
            why = null;
            if (Settings.Recycle != "auto") { why = "recycle=\"off\""; return null; }
            var found = RecycleOf(spent.Prefab);
            if (found == null) { why = "沒有回收配方"; return null; }
            var (recipe, req) = found.Value;
            if (!HomeScope.MaySalvage(HomeScope.SalvageOrigin(spent))) { why = "是哨站的東西（不拿來回收）"; return null; }
            double now = GameClock.Now;
            if (noBatch.TryGetValue(spent.Prefab, out var last) && now < last.Until) { why = last.Why; return null; }
            var fabs = Fabrication.Fabricators();
            var fab = Fabrication.FabricatorFor(fabs, recipe, bot);
            if (fab == null)
            {
                why = $"合成機：{Fabrication.WhyNot(fabs, recipe, bot) ?? "現在不能做"}";
                noBatch[spent.Prefab] = (now + NoBatchHold, why);
                return null;
            }
            var wanted = new HashSet<ItemPrefab>(recipe.RequiredItems.SelectMany(r => r.ItemPrefabs));
            var limits = MaterialLimits(recipe, req, wanted);
            var taken = Taken();
            var pool = Fabrication.Pool(bot, wanted, limits, i => i == spent || TakeGate.Judge(i) == PlayerFirstVerdict.Free).Where(i => !taken.Contains(i) && Spendable(i, req)).ToList();
            if (!pool.Remove(spent)) { why = Fabrication.Usable(spent, bot) ? "被別的工作預訂了" : "拿不到（鎖著或不是我們的）"; return null; }
            // The spent one first, then the others of its kind in the bin, then the nearest.
            pool.Insert(0, spent);
            var ordered = pool.Take(1).Concat(pool.Skip(1).OrderByDescending(i => i.Prefab == spent.Prefab && InBin(i))).ToList();
            var reserved = new HashSet<Item>();
            var batch = new Batch { Fab = fab, Recipe = recipe, Items = new List<Item>(), Spent = new List<Item>() };
            // The bot carries every set to the machine: no more sets than its free slots hold (one with the spent one on it).
            int perSet = Math.Max(1, recipe.RequiredItems.Sum(r => r.Amount));
            int most = Math.Max(1, Math.Min(Settings.Batch, (FreeSlots(bot) + 1) / perSet));
            for (int n = 0; n < most; n++)
            {
                var lacking = Fabrication.Gather(recipe, ordered, reserved, out var set);
                if (lacking.Count > 0)
                {
                    if (n == 0)
                    {
                        why = $"缺 {string.Join("、", lacking.Select(r => Describe(r, req)))}";
                        // Lacking a material is the kind's trouble; lacking the spent one itself is this item's (taken meanwhile).
                        if (!lacking.Contains(req)) { noBatch[spent.Prefab] = (now + NoBatchHold, why); }
                    }
                    break;
                }
                if (n == 0 && !set.Contains(spent)) { why = "這一件不合配方"; return null; }
                batch.Items.AddRange(set);
                batch.Spent.AddRange(set.Where(i => req.MatchesItem(i) && req.IsConditionSuitable(i.ConditionPercentage)));
                batch.Sets++;
            }
            return batch.Sets > 0 ? batch : null;
        }

        /// <summary>
        /// May go into a recycle batch: not claimed by another batch or salvage run, not in a fabricator at work; for the
        /// recycle requirement only empties (<see cref="Classify"/>: a rod the reactors still burn up never) lying loose.
        /// </summary>
        private static bool Spendable(Item i, FabricationRecipe.RequiredItem req)
        {
            if (i.Container?.GetComponent<Fabricator>() is Fabricator f && f.fabricatedItem != null) { return false; }
            if (!req.MatchesItem(i)) { return true; }
            return Classify(i) == EmptyKind.Recycle && Loose(i);
        }

        /// <summary>
        /// How many of each material a recycle batch may use: what the sub holds above what it keeps (the departure
        /// checklist's count, the medical kit's need; blood packs never). The recycled kind itself isn't limited (only the
        /// used-up ones fit its requirement).
        /// </summary>
        private static Dictionary<ItemPrefab, int> MaterialLimits(FabricationRecipe recipe, FabricationRecipe.RequiredItem spent, HashSet<ItemPrefab> wanted)
        {
            var limits = new Dictionary<ItemPrefab, int>();
            var medical = MedicalCrafting.Reserved(MedicalKnowledge.Kit());
            var spentKinds = new HashSet<ItemPrefab>(spent.ItemPrefabs);
            foreach (var prefab in wanted)
            {
                if (spentKinds.Contains(prefab)) { continue; }
                var ours = Item.ItemList.Where(i => i.Prefab == prefab && !i.Removed && i.Condition > 0f && WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine)).ToList();
                int keep = ours.Count > 0 ? Readiness.SubKeeps(ours[0]) : 0;
                if (medical.TryGetValue(prefab, out int need)) { keep = need == int.MaxValue ? int.MaxValue : Math.Max(keep, need); }
                limits[prefab] = keep == int.MaxValue ? 0 : Math.Max(0, ours.Count - keep);
            }
            return limits;
        }

        private static string Describe(FabricationRecipe.RequiredItem r, FabricationRecipe.RequiredItem spent)
        {
            if (r == spent) { return "用完的那件"; }
            string name = r.FirstMatchingPrefab?.Name.Value ?? r.ItemPrefabs.FirstOrDefault()?.Name.Value ?? "?";
            return r.Amount > 1 ? $"{name}×{r.Amount}（船上多的）" : $"{name}（船上多的）";
        }

        /// <summary>A started batch is watched (from the trip's settle): what it puts out is taken to its cabinet afterwards.</summary>
        private static void Watch(Fabricator fab, FabricationRecipe recipe, Character bot, int sets, string what, HashSet<Item> before, double now) =>
            running.Add(new Running { Fab = fab, Recipe = recipe, Bot = bot, Before = before, Sets = sets, What = what, Since = now });

        /// <summary>Once a second: batches that finished (or stopped); what they made waits a moment, then is collected.</summary>
        private static void WatchBatches(double now)
        {
            for (int i = running.Count - 1; i >= 0; i--)
            {
                var r = running[i];
                if (!r.Fab.Item.Removed && r.Fab.fabricatedItem == r.Recipe && now - r.Since < RunningLimit) { continue; }
                running.RemoveAt(i);
                var target = r.Recipe.TargetItem;
                var fresh = r.Fab.Item.Removed || r.Fab.OutputContainer == null ? new List<Item>()
                    : r.Fab.OutputContainer.Inventory.AllItems.Where(o => o.Prefab == target && !r.Before.Contains(o)).ToList();
                foreach (var o in fresh) { made[o] = now; }
                Log.Line(fresh.Count > 0
                    ? $"[CWP 回收] {r.Fab.Item.Name} 回收好了 {target.Name.Value} ×{fresh.Count}（{r.What}）→ 等一下收進櫃子"
                    : $"[CWP 回收] {r.Fab.Item.Name} 回收 {r.What} 中斷了（沒電、被取消或材料被拿走）", fresh.Count > 0 ? Color.LightGreen : Color.Orange);
            }
        }

        /// <summary>What our batches made, still in a fabricator's output a few seconds on: to its own cabinet (storage's choice).</summary>
        private static bool CollectMade(double now)
        {
            if (madeOffered is Item last)
            {
                madeOffered = null;
                // Still there, and no trip for it failed or runs: nobody had the time.
                if (!last.Removed && made.ContainsKey(last) && (Fabrication.InFabricator(last) || Fabrication.Salvaged(last)) && !Skipped(last, now)) { madeHold = now + MadeAgain; }
            }
            if (now < madeHold) { return false; } // R20 hold: set only when nobody came
            foreach (var (item, at) in made.ToList())
            {
                if (item.Removed || !(Fabrication.InFabricator(item) || Fabrication.Salvaged(item))) { made.Remove(item); continue; }
                if (now - at < MadeSettle || Skipped(item, now) || Busy(item)) { continue; }
                var bot = PickBot(item, null);
                if (bot == null) { return false; }
                var plan = HomePlan(item, bot);
                if (plan == null)
                {
                    made.Remove(item);
                    Note(item, $"[CWP 回收] 回收好的 {item.Name} 留在 {item.Container?.Name}（{Storage.HomeReason(item)}）", Color.Orange);
                    continue;
                }
                madeOffered = item;
                if (StartTrip(bot, item, plan, Source.Cabinet, routine: true)) { return true; }
            }
            return false;
        }

        /// <summary>To its own cabinet, or ashore (null: nowhere for this bot).</summary>
        private static Plan HomePlan(Item item, Character bot) =>
            Storage.HomeFor(item, bot) is ItemContainer home ? new Plan { Exit = Exit.Home, To = home, Why = "回收好的" } : Ashore(item, bot);

        /// <summary>
        /// 2.26.2: the sub has no room for a material the deconstructor gave (hundreds of the station's empties make hundreds of bars,
        /// and a full output stops the machine): into the station's cabinets, as many as his pockets and the cabinet take, each the
        /// station's once it is in his hands (as every load over the dock). Null: nowhere.
        /// </summary>
        private static Plan Ashore(Item item, Character bot)
        {
            if (!StationScrapOn || !HomeScope.Joined || !item.Prefab.Category.HasFlag(MapEntityCategory.Material) || item.Submarine == HomeScope.Station ||
                HomeScope.WhyNotAt(bot, HomeScope.Station, HomeWork.Upkeep, false, quiet: true) != null) { return null; }
            var box = Harbor.PlaceFor(bot, item, HomePlace.Station)?.GetComponent<ItemContainer>();
            int most = box == null ? 0 : Math.Min(FreeSlots(bot) * Math.Max(1, item.Prefab.GetMaxStackSize(bot.Inventory)), box.Inventory.HowManyCanBePut(item.Prefab));
            if (most == 0) { return null; }
            var load = new List<Item> { item };
            load.AddRange((item.ParentInventory?.AllItems ?? Enumerable.Empty<Item>()).Where(i => i != item && i.Prefab == item.Prefab && TakeGate.Judge(i) == PlayerFirstVerdict.Free).Take(most - 1));
            return new Plan { Exit = Exit.Home, To = box, Why = "回收好的", Load = load };
        }

        /// <summary>An item someone is already taking somewhere (a move, a cleanup, a fetch), a batch's or salvage run's, or one of our trips'.</summary>
        private static bool Busy(Item item) => item != null && Taken().Contains(item);

        /// <summary>
        /// Every item someone is on the way with or for now: the targets of moves, cleanups and fetches, the ingredients of
        /// batches and the salvage runs' (<see cref="Fabrication.ClaimedItems"/>), and our own trips' (worked out once per question).
        /// </summary>
        private static HashSet<Item> Taken()
        {
            var taken = Fabrication.ClaimedItems();
            foreach (var j in tripJobs)
            {
                if (j.Job.State is not Trip t) { continue; }
                taken.Add(t.Item);
                if (t.Batch != null) { taken.UnionWith(t.Batch.Items); }
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || c.AIController is not HumanAIController ai) { continue; }
                foreach (var o in ai.ObjectiveManager.Objectives)
                {
                    foreach (var sub in o.GetSubObjectivesRecursive(includingSelf: true))
                    {
                        var target = sub switch
                        {
                            AIObjectiveMoveItem move => move.TargetItem,
                            AIObjectiveCleanupItem cleanup => cleanup.item,
                            AIObjectiveGetItem get => get.TargetItem,
                            _ => null
                        };
                        if (target != null) { taken.Add(target); }
                    }
                }
            }
            return taken;
        }

        /// <summary>Empty backpack slots of the bot.</summary>
        private static int FreeSlots(Character bot)
        {
            if (bot.Inventory is not CharacterInventory inv) { return 0; }
            int free = 0;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { free++; }
            }
            return free;
        }
    }
}
