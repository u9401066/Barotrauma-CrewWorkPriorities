// 2.22.7 K1 (SPEC-2.22.7 §3.2 Craft row, D5, D-7.4; Ref R90): the ledger's crafts away from StockTargets' docked loop. The plan is
// StockTargets' (CraftPlanner over the sub's materials, the life-critical reserve first, the medic's kit kept: StockTargets.PlanSea
// at the count); one run of a row's first plan step at an idle fabricator of ours (StockTargets.SeaStep) is one board job
// (ErrandSource.StockCraft 39, key: the fabricator), one step at a time per row; the grant builds the run with StockTargets'
// own BuildCraft (ingredients above the floors, the take gate) and AIObjectiveFabricate carries it out. &lt;HomeFixes craft&gt;
// governs it (D-7.4); calm modes only (the 2.22.6 crisis craft, MedicalCrafting's D4, is unchanged and separate).
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The ledger's craft jobs at sea.</summary>
    internal static partial class StockLedger
    {
        /// <summary>A craft run that never starts is let go after this long (s).</summary>
        private const float CraftStall = 90f;

        /// <summary>One fabricator's craft job, built once (the row, recipe and step are refreshed when offered).</summary>
        private sealed class CraftJob
        {
            /// <summary>The fabricator.</summary>
            public Fabricator Fab;
            /// <summary>The row it closes.</summary>
            public Row Row;
            /// <summary>The recipe of this run (the plan's first step).</summary>
            public FabricationRecipe Recipe;
            /// <summary>The run makes the row's product itself (not an ingredient first).</summary>
            public bool Final;
            /// <summary>The job's key (Job, the fabricator, StockCraft).</summary>
            public WorkKey Key;
            /// <summary>The offer's label.</summary>
            public string Label = "";
            /// <summary>The job published each second.</summary>
            public BoardJob Job;
            /// <summary>Granted: the bot (null while not granted).</summary>
            public Character Bot;
            /// <summary>Granted: the run's objective.</summary>
            public AIObjectiveFabricate Objective;
        }

        /// <summary>The craft jobs by fabricator item id.</summary>
        private static Dictionary<int, CraftJob> crafts => Mine.crafts;
        /// <summary>Only a live offer or worker counts. Idle cached job objects do not hold up an equipment request.</summary>
        internal static bool CraftPending(ItemPrefab product)
        {
            foreach (var craft in crafts.Values)
            {
                if (craft.Recipe?.TargetItem == product && CraftWanted(craft)) { return true; }
            }
            return false;
        }

        /// <summary>The fabricators whose craft was published this second.</summary>
        private static HashSet<int> heardCrafts => Mine.heardCrafts;
        /// <summary>Scratch: fabricators already given a craft (granted or offered this second).</summary>
        private static readonly HashSet<Fabricator> takenFabs = new HashSet<Fabricator>();

        /// <summary>
        /// One row's craft: none while a run of it is offered or under way (one step at a time), nor when what lies loose and is
        /// being made already closes the gap; else the plan's first step at a free fabricator (StockTargets.SeaStep). 1: offered.
        /// </summary>
        private static int PublishCraft(Row row, double now)
        {
            takenFabs.Clear();
            foreach (var cj in crafts.Values)
            {
                if (cj.Bot == null && !heardCrafts.Contains(cj.Fab.Item.ID)) { continue; }
                if (cj.Row == row)
                {
                    row.JobAt = now;
                    return 0;
                }
                takenFabs.Add(cj.Fab);
            }
            var r = row.Count;
            // 2.22.7 review (ledger-11): what a run started since the count makes counts as being made (the count sees it next).
            if (StockRules.ToCraft(row.Missing, r.Loose.Count, 0, r.Making + row.StartedSinceCount) <= 0)
            {
                row.Wait = "散落的和正在做的就夠了";
                return 0;
            }
            if (!StockTargets.SeaStep(r, now, takenFabs, out var fab, out var recipe, out bool final, out string why))
            {
                row.Wait = why;
                return 0;
            }
            row.Wait = null;
            if (!OfferCraft(row, fab, recipe, final)) { return 0; }
            row.JobAt = now;
            return 1;
        }

        /// <summary>The fabricator's craft job (Rest layer, Upkeep class) with this second's offer, stake and the materials it uses.</summary>
        private static bool OfferCraft(Row row, Fabricator fab, FabricationRecipe recipe, bool final)
        {
            int id = fab.Item.ID;
            if (!crafts.TryGetValue(id, out var cj) || cj.Fab != fab)
            {
                cj = NewCraft(fab);
                crafts[id] = cj;
            }
            if (cj.Row != row || cj.Recipe != recipe)
            {
                cj.Label = $"補{row.Label}：用{fab.Item.Name}做{recipe.TargetItem.Name}";
            }
            cj.Row = row;
            cj.Recipe = recipe;
            cj.Final = final;
            cj.Job.About = recipe; // 2.25.0: the key is the fabricator; the other recipes go on when this one can't be started
            var stake = new Stake(Layer.Rest, 0f, 0f, recipe.RequiredTime, prevented: final ? row.LivesPerUnit * System.Math.Max(1, recipe.Amount) : 0f,
                points: row.Value, uses: UsesOf(recipe));
            cj.Job.Offer = new WorkOffer(cj.Key, cj.Label, JobGroup, LeaseRules.ClassValue(WorkClass.Upkeep),
                siteHull: fab.Item.CurrentHull?.ID ?? 0, cls: WorkClass.Upkeep, ttl: 3f, stake: stake);
            // 2.23.1: heard first (as the moves): Publish asks CraftWanted, which asks heardCrafts; no craft was ever published at sea.
            heardCrafts.Add(id);
            if (BoardJobs.Publish(cj.Job)) { return true; }
            heardCrafts.Remove(id);
            return false;
        }

        /// <summary>The materials a run uses (StockUse, up to two: the recipe's first two ingredients, as Material stocks).</summary>
        private static StockUse UsesOf(FabricationRecipe recipe)
        {
            var items = recipe.RequiredItems;
            if (items.Length == 0 || items[0].ItemPrefabs == null) { return default; }
            StockId first = default, second = default;
            float a = 0f, b = 0f;
            foreach (var p in items[0].ItemPrefabs) { first = new StockId(StockKind.Material, 0, p.Identifier.Value); a = items[0].Amount; break; }
            if (items.Length > 1 && items[1].ItemPrefabs != null)
            {
                foreach (var p in items[1].ItemPrefabs) { second = new StockId(StockKind.Material, 0, p.Identifier.Value); b = items[1].Amount; break; }
            }
            return first.IsEmpty ? default : new StockUse(first, a, second, b);
        }

        /// <summary>Builds a fabricator's craft job and its callbacks once.</summary>
        private static CraftJob NewCraft(Fabricator fab)
        {
            var cj = new CraftJob { Fab = fab, Key = new WorkKey(WorkKind.Job, fab.Item.ID, (int)ErrandSource.StockCraft) };
            cj.Job = new BoardJob
            {
                Appraise = (bot, o) => AppraiseCraft(bot, cj),
                Can = bot => cj.Recipe != null && StockTargets.CanMake(cj.Fab, cj.Recipe, bot),
                Act = lease => ActCraft(lease, cj),
                Wanted = () => CraftWanted(cj),
                Ended = (lease, end, why) => CraftEnded(cj, end, why),
                Group = JobGroup,
            };
            return cj;
        }

        /// <summary>Still worth doing: granted, until the run starts or is abandoned; else published this second, the ledger on.</summary>
        private static bool CraftWanted(CraftJob cj)
        {
            if (cj.Fab.Item.Removed) { return false; }
            if (cj.Bot != null) { return cj.Objective != null && !cj.Objective.Abandon && !cj.Objective.Started; }
            return On && heardCrafts.Contains(cj.Fab.Item.ID);
        }

        /// <summary>
        /// One bot's appraisal: on our subs, able to run the recipe there (StockTargets.CanMake: the recipe known, vanilla's skill
        /// line, done in time), the walk to the fabricator plus the run's time, the way's risk within the Upkeep class's cap.
        /// </summary>
        private static Appraisal AppraiseCraft(Character bot, CraftJob cj)
        {
            var fab = cj.Fab;
            if (!HomeScope.IsAtHome(bot)) { return Appraisal.Blocked("不在船上"); }
            if (cj.Bot != bot && (cj.Recipe == null || !StockTargets.CanMake(fab, cj.Recipe, bot))) { return Appraisal.Blocked("不會做或技能不夠"); }
            var hull = fab.Item.CurrentHull;
            if (hull == null) { return Appraisal.Blocked("加工台不在船艙裡"); }
            float seconds = HullChart.Seconds(bot, hull, running: false, out bool exact);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return Appraisal.Blocked("走不到"); }
            float work = cj.Recipe == null ? 0f : fab.GetRequiredTime(cj.Recipe, bot);
            var parts = HazardMap.Appraise(bot, hull.ID, work, running: false, fireWork: false, out string block);
            if (block != null) { return Appraisal.Blocked(block); }
            float risk = Risk.Combine(parts);
            if (!Risk.WithinCap(WorkClass.Upkeep, risk, 0f, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(seconds + work, exact, risk, parts, 0f, 0f);
        }

        /// <summary>
        /// A grant: StockTargets.BuildCraft makes the run (the machine still free, the bot able, the ingredients above the floors
        /// and passed by the take gate; a missing one is said and the machine waits); the run's line and stock.craft (chatter);
        /// AIObjectiveFabricate carries it out, done once the fabricator starts. Null (the lease let go) when it can't be built.
        /// </summary>
        private static Actuation ActCraft(BoardLease lease, CraftJob cj)
        {
            var bot = lease.Bot;
            var row = cj.Row;
            if (bot?.AIController is not HumanAIController ai || row?.Count == null || cj.Recipe == null || cj.Fab.Item.Removed) { return null; }
            var t = row.Count.Target;
            var sj = new StockTargets.StockJob { Key = cj.Key, Task = HomeTask.Craft, TargetKey = t.Key, Target = t, Fab = cj.Fab, Recipe = cj.Recipe, Final = cj.Final };
            var objective = StockTargets.BuildCraft(sj, bot, ai.ObjectiveManager);
            if (objective == null) { return null; }
            // 2.22.7 merge (NOTES-K3 §2): registered as a trip so it ranks at the home job's priority, as StockTargets.StartCraft
            // does docked (AIObjectiveFabricate reports its own Priority field, 0: below Idle); refused: the lease is let go.
            if (!Executor.Trips.Add(ai.ObjectiveManager, objective, new TripInfo(GearKind.Craft, $"做{cj.Recipe.TargetItem.Name}", Fixes.HomeJobPriority.Value, Cond.Peace)) ||
                !ai.ObjectiveManager.Objectives.Contains(objective)) { return null; }
            sj.Bot = bot;
            sj.Objective = objective;
            cj.Bot = bot;
            cj.Objective = objective;
            StockTargets.SayCraft(sj, bot);
            return new Actuation
            {
                Make = (l, m) => objective,
                Done = l => objective.Started,
                Abort = l => CraftAbort(cj),
                StallAfter = CraftStall,
            };
        }

        /// <summary>The once-a-second reason to stop a craft under way (null: go on).</summary>
        private static string CraftAbort(CraftJob cj)
        {
            if (cj.Fab.Item.Removed) { return "加工台不見了"; }
            if (StockTargets.PlayerAt(cj.Fab.Item)) { return "玩家在用加工台"; }
            return ShipMode.Gate(ShipGate.Ledger) ? null : "船上有狀況";
        }

        /// <summary>A craft's lease ended: started (a final product counts as made), or not (the machine waits 5 minutes; why is said).</summary>
        private static void CraftEnded(CraftJob cj, LeaseEnd end, string why)
        {
            var bot = cj.Bot;
            var objective = cj.Objective;
            cj.Bot = null;
            cj.Objective = null;
            if (bot == null) { return; }
            if (objective != null && objective.Started)
            {
                NoteMaterials(objective);
                StockTargets.NoteSeaRun(objective, cj.Final);
                if (cj.Final && cj.Recipe != null)
                {
                    int units = System.Math.Max(1, cj.Recipe.Amount) * System.Math.Max(1, objective.BatchesStarted);
                    Restored(RemedyKind.Craft, units);
                    if (cj.Row != null) { cj.Row.StartedSinceCount += units; }
                }
                return;
            }
            StockTargets.SkipAfter(end, cj.Fab.Item, GameClock.Now);
            string reason = objective?.Failure ?? (string.IsNullOrEmpty(why) ? end.ToString() : why);
            Note($"{bot.Name} 在 {cj.Fab.Item.Name} 做 {cj.Recipe?.TargetItem.Name} 沒開工（{reason}）{(end == LeaseEnd.Relieved ? "" : "，這台 5 分鐘內不再排")}");
        }
    }
}
