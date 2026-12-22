// 2.22.7 K1 (SPEC-2.22.7 §3.2 Craft row, D5, D-7.4): the stock targets' planner and fabricator choice, lent to the stock
// ledger's crafts at sea (StockLedger.Crafts). Docked at home this module plans and publishes its own crafts (HomeJobs); away
// from home the ledger plans its rows with the same planner (the life-critical reserve first, the medic's kit kept) and asks
// here for an idle fabricator of ours that some bot aboard can run the plan's first step at. Nothing here picks a bot: the
// ledger's board job is appraised and granted by the work board. Ref R89 (the refillers', the recharger's and the welding
// fuel tank's item facts).
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The stock targets' craft planning and fabricator choice for the ledger's crafts at sea.</summary>
    internal static partial class StockTargets
    {
        /// <summary>
        /// 2.25.0 (&lt;StockFixes seakeep&gt;, APPROX A-25.3): how many of every material a craft for this target leaves aboard at sea, for repairs, the
        /// medics and what the players make themselves: nothing can be bought out there. 0 docked at home, and for what keeps people
        /// or the ship alive (a life-critical target, welding fuel, fuel rods).
        /// </summary>
        private static int SeaKeep(StockTarget t) =>
            !StockLedger.PlansAtSea || t.LifeCritical || t.Kind is StockKind.WeldFuel or StockKind.FuelRods ? 0 : (int)System.Math.Round(Fixes.SeaKeep.Value);

        /// <summary>What the ledger's crafts at sea made as an ingredient for a later step and no run has used yet.</summary>
        private static readonly Dictionary<Identifier, int> seaMade = new Dictionary<Identifier, int>();

        /// <summary>
        /// The floor of one material at sea: <paramref name="keep"/>, of what was aboard anyway: what a plan makes for itself on the way,
        /// now (the planner adds it above the floor) or in an earlier step, is there to be used (a two-step craft made its
        /// ingredient again and again and never the product).
        /// </summary>
        private static int SeaFloor(int keep, Identifier id, int have) => System.Math.Min(keep, System.Math.Max(0, have - seaMade.GetValueOrDefault(id)));

        /// <summary>A craft of the ledger at sea started: the ingredients made for it are used, and an ingredient it makes is for the next step.</summary>
        internal static void NoteSeaRun(AIObjectiveFabricate craft, bool final)
        {
            foreach (var item in craft.Ingredients)
            {
                var id = item.Prefab.Identifier;
                if (seaMade.TryGetValue(id, out int left)) { if (left > 1) { seaMade[id] = left - 1; } else { seaMade.Remove(id); } }
            }
            if (final) { return; }
            var made = craft.Recipe.TargetItem.Identifier;
            seaMade[made] = seaMade.GetValueOrDefault(made) + System.Math.Max(1, craft.Recipe.Amount) * System.Math.Max(1, craft.BatchesStarted);
        }

        /// <summary>
        /// Plans the ledger's open sub rows at sea (their gaps are the reorder gaps): the life reserve starts over and is filled
        /// by the life-critical rows' batches, as docked. Nothing is published.
        /// </summary>
        internal static void PlanSea(List<Row> list, double now)
        {
            lifeReserve.Clear();
            PlanAll(list, now);
            if (craftPass == null || seaMade.Count == 0) { return; }
            // An ingredient made for a step that is gone since (taken, used by hand, its row closed) is no longer waited for.
            foreach (var (id, n) in new Dictionary<Identifier, int>(seaMade))
            {
                if (Fabrication.Making(craftPass.Fabs, id) > 0) { continue; }
                int left = System.Math.Min(n, craftPass.Have.GetValueOrDefault(id));
                if (left > 0) { seaMade[id] = left; } else { seaMade.Remove(id); }
            }
        }

        /// <summary>
        /// The run of a planned row's first step at sea: the recipe and an idle fabricator of ours (not in <paramref name="taken"/>,
        /// output not blocked) some bot aboard can run it at. False with the reason (the wait, in words) when there is none.
        /// </summary>
        internal static bool SeaStep(Row row, double now, HashSet<Fabricator> taken, out Fabricator fab, out FabricationRecipe recipe, out bool final, out string why)
        {
            fab = null;
            recipe = null;
            final = false;
            why = null;
            var pass = craftPass;
            if (pass == null || row?.Plan == null || !row.Plan.Ok || row.Plan.Steps.Count == 0)
            {
                why = "沒有可行的做法";
                return false;
            }
            var step = row.Plan.Steps[0];
            recipe = step.Recipe?.Tag as FabricationRecipe;
            if (recipe == null)
            {
                why = "沒有可行的做法";
                return false;
            }
            final = step.Item == row.Target.MakeId.ToIdentifier();
            // Started since the plan (every few seconds): not made twice.
            if (!final && seaMade.GetValueOrDefault(step.Item) > pass.Have.GetValueOrDefault(step.Item))
            {
                why = "材料還在做";
                return false;
            }
            bool anyFree = false;
            foreach (var f in pass.Fabs)
            {
                if (taken != null && taken.Contains(f)) { continue; }
                if (WhyBusy(f, now, out _) != null) { continue; }
                anyFree = true;
                if (Fabrication.OutputBlocked(f, recipe)) { continue; }
                foreach (var bot in pass.Crafters)
                {
                    if (!CanMake(f, recipe, bot)) { continue; }
                    fab = f;
                    return true;
                }
            }
            why = anyFree ? "空著的加工台做不了（輸出格滿、配方或技能）" : "加工台都在忙或玩家在用";
            return false;
        }

        /// <summary>
        /// 2.22.7 (K1, §3.2 Refill and Recycle rows): a spent unit of the target on our subs, not on anyone, not in a reactor, not
        /// the station's, not in the decon bin and not already on a refiller: an oxygen tank or a cell under half (the Usable
        /// line) that a shelf or dock tops up (Storage.IsRefillable), or a welding fuel tank at or under Empties' recycle line
        /// (vanilla's recycle recipe takes 0-10 %, tools.xml weldingfueltank).
        /// </summary>
        internal static bool Spent(StockTarget t, Item item)
        {
            if (item == null || item.Removed || item.Illegitimate || t.Variant.Length > 0 || t.Side != HomeSide.Sub || !PrefabMay(t, item.Prefab)) { return false; }
            float percent = item.ConditionPercentage;
            bool battery = false;
            bool spent = t.Kind switch
            {
                StockKind.O2Tanks or StockKind.Cells => percent < 50f && Storage.IsRefillable(item, out battery),
                StockKind.WeldFuel => percent <= Empties.RecycleLine * 100f,
                _ => false,
            };
            if (!spent || item.GetRootInventoryOwner() is Character || item.Container?.GetComponent<Reactor>() != null || DeconBins.IsBin(item.Container)) { return false; }
            // 2.22.7 review (ledger-4): only a unit Empties would take (not a player's placing, not precious, not waiting after
            // a failed trip, a kind it refills or recycles), so the remedy never names one nobody will move.
            if (Empties.Waiting(item) || Empties.Classify(item) == EmptyKind.Keep) { return false; }
            for (var holder = item.Container; holder != null; holder = holder.Container)
            {
                if (Storage.IsRefillerKind(holder, battery)) { return false; }
            }
            return HomeScope.PlaceOf(item.Submarine) == HomePlace.Sub && HomeScope.Origin(item, quiet: true) != HomePlace.Station;
        }

        /// <summary>
        /// 2.22.7 (K1): a working refiller of the row's kind on our subs with room for its spent sample (Storage.IsRefiller: a
        /// powered tank shelf, suit locker or oxygen generator for tanks, a charging dock or battery for cells;
        /// containers.xml oxygentankshelf, divingsuitlocker, poweritems.xml battery); null: none.
        /// </summary>
        internal static Item RefillerFor(Row row)
        {
            var sample = row?.EmptySample;
            if (sample == null || sample.Removed) { return null; }
            bool battery = row.Target.Kind == StockKind.Cells;
            foreach (var shelf in ItemScan.Of(ScanBucket.FixedContainer))
            {
                if (shelf == null || shelf.Removed || !WorldState.IsCrewSub(shelf.Submarine) || !Storage.IsRefiller(shelf, battery)) { continue; }
                var container = shelf.GetComponent<ItemContainer>();
                if (container?.Inventory != null && container.Inventory.CanBePut(sample)) { return shelf; }
            }
            return null;
        }

        /// <summary>
        /// 2.22.7 (K1): why the row's spent sample can be recycled now (vanilla's recycle recipe, Empties.RecycleOf, with its other
        /// ingredients aboard, an idle fabricator of ours and a bot aboard who can run it there); null: it can't now.
        /// </summary>
        internal static string RecyclePossible(Row row, double now)
        {
            var sample = row?.EmptySample;
            if (sample == null || sample.Removed) { return null; }
            var found = Empties.RecycleOf(sample.Prefab);
            if (found == null || !RecyclePath(sample.Prefab)) { return null; }
            var recipe = found.Value.Recipe;
            var crafters = Crafters();
            foreach (var f in OurFabs())
            {
                if (WhyBusy(f, now, out _) != null || Fabrication.OutputBlocked(f, recipe)) { continue; }
                foreach (var bot in crafters)
                {
                    if (CanMake(f, recipe, bot)) { return $"空罐 {row.Empty} 個，{f.Item.Name} 可回收"; }
                }
            }
            return null;
        }

        /// <summary>
        /// 2.22.7 review (ledger-13): the station rows' share of the sub's spares again, after the ledger set the sub rows' wants
        /// to its top-up (the count measured it against the D5 base), so the station never takes what the sub's top-up needs.
        /// </summary>
        internal static void GiveAgain(List<Row> counted)
        {
            if (counted == null) { return; }
            for (int i = 0; i < counted.Count; i++)
            {
                if (counted[i].Target.Side == HomeSide.Station) { Given(counted[i], counted); }
            }
        }

        /// <summary>
        /// 2.22.7 recheck 2 (r2a-6): welding fuel can't be refilled, and a tank between Empties' recycle line and half full is
        /// neither usable (<see cref="Usable"/>, ledger on) nor spent (<see cref="Spent"/>). Such tanks on our sub (stocked, loose
        /// or on a crewmate) count by the fuel they hold: every 50 % together is one usable tank (APPROX A-7.18: the usable line), so
        /// partly used tanks cover the row instead of sending it to a craft or the purchase list. 0 for any other row, ledger off.
        /// </summary>
        private static int PartlyFull(StockTarget t, List<Item> candidates)
        {
            if (!Fixes.StockLedger.On || t.Kind != StockKind.WeldFuel || t.Variant.Length > 0 || t.Side != HomeSide.Sub) { return 0; }
            float fuel = 0f;
            foreach (var item in candidates)
            {
                if (item == null || item.Removed || item.Illegitimate || !PrefabMay(t, item.Prefab)) { continue; }
                float percent = item.ConditionPercentage;
                if (percent >= 50f || percent <= Empties.RecycleLine * 100f) { continue; }
                if (SpotOf(t, item, anyCondition: true) is Spot.SubStocked or Spot.SubLoose) { fuel += percent; }
            }
            return (int)(fuel / 50f);
        }
    }
}
