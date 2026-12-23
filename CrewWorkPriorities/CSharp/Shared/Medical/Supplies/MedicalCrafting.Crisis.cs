// 2.22.6 K4 (SPEC-2.22.6 §3.7, design B10, D4; APPROX A47 CraftShare): the crisis craft. For each patient whose Life plan step
// waits for a remedy none aboard has (CarePlan.LifeBlocks, Miss.NoneAboard) and that one batch at a free fabricator at home
// makes (CraftPlanner's plan of exactly one Craft step of that remedy: recipe known, ingredients aboard within the floors),
// one Life-layer job for that item, that batch, with CareStakes.Craft's stake (S × CraftShare at the patient's q, clock =
// the patient's clock − WorkTreat). Once made, the same job takes it out of the machine (first aid can't take from a
// fabricator's output). Never blood, never a Rest step, never two items for one patient, one job crew-wide (the module's
// one job). τ = the walk to the fabricator + Fabricator.GetRequiredTime(recipe, bot) (cached per (recipe, bot) for 10 s;
// official v1.15.40.0 Fabricator.cs:861-876, REFERENCES R66, derived) + the walk to the patient. Blocks: a Life or Ship
// lease, a post (a Station lease or a tether), damage control (DamageDuty/FireTeam/DoorJob), a fabricator a player touched
// within 10 s (Actuate.May), a busy fabricator. Self-check 醫藥 (d): CrisisWrong (rules re-checked at the grant).
// 2.22.6 review: a started crisis batch is remembered (crisisBatches) so its take-out is offered from that record while the
// patient's plan is still Life, even after the made item ends the plan's Missing (supplies-1; until the batch time × 1.5 +
// 120 s, APPROX A60); "under way" is a fabricator
// making the remedy now, not the normal job's retry table (supplies-3: a 60 s, 300 s or endless pause never blocks a life).
// 2.22.10.2 K5 (SPEC-2.22.10.2 §2 K5.3, <CareFixes surgerycraft>): an item whose lack stopped a Life patient's operation at its
// last gate (Surgery.MissingFor, K2: too few usable on either side of the dock, never "on the other side", which bringacross fetches)
// and that has a fabricator recipe is one more block, as a Miss.NoneAboard remedy is (MedicalCrafting.SurgeryCraft.cs).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The crisis craft (2.22.6 §3.7, D4): the one missing remedy that blocks a Life step, made and taken out on the board.</summary>
    internal static partial class MedicalCrafting
    {
        /// <summary>Crisis craft jobs granted this round (the round line's 做藥（危機中）k).</summary>
        internal static int CrisisCrafts { get => Mine.CrisisCrafts; private set => Mine.CrisisCrafts = value; }

        /// <summary>Crisis craft leases granted against §3.7's rules this round (self-check 醫藥 (d): must stay 0).</summary>
        internal static int CrisisWrong { get => Mine.CrisisWrong; private set => Mine.CrisisWrong = value; }

        /// <summary>A crisis craft's rank: serious first aid's (Bands.SeriousCare at the default toppriority), held to no condition.</summary>
        private static float CrisisPriority => Config.TopPriority + 0.35f;
        /// <summary>Seconds a remedy's craftability, the machines and a (recipe, bot) batch time are kept.</summary>
        private const double LookKeep = 10.0;

        /// <summary>Whether one batch of a remedy can be made aboard now (kept <see cref="LookKeep"/> s).</summary>
        private sealed class Look
        {
            /// <summary>Kept until then.</summary>
            public double Until;
            /// <summary>The recipe of the one batch (null: not now).</summary>
            public FabricationRecipe Recipe;
            /// <summary>Why not (for the Detail line).</summary>
            public string Why;
        }

        private static Dictionary<Identifier, Look> looks => Mine.looks;
        private static Dictionary<(FabricationRecipe, Character), (double Until, float Seconds)> craftTimes => Mine.craftTimes;
        /// <summary>Scratch: this second's Life blocks, and the grant's own re-read for the self-check.</summary>
        private static readonly List<(Character Patient, Identifier Remedy)> recheck = new List<(Character, Identifier)>();
        private static List<(Character Patient, Identifier Remedy)> blocks => Mine.blocks;
        /// <summary>A crisis batch started for a patient: its remedy, the patient and how long its take-out stays offered.</summary>
        private static Dictionary<Identifier, (Character Patient, double Until)> crisisBatches => Mine.crisisBatches;
        /// <summary>Scratch: crisis batches to forget this second.</summary>
        private static readonly List<Identifier> batchesGone = new List<Identifier>();
        /// <summary>Scratch: patients that got their one job (or have their remedy under way) this second.</summary>
        private static readonly HashSet<Character> offered = new HashSet<Character>();
        /// <summary>The last reason logged per (patient, remedy) a crisis craft is not offered (said again only when it changes).</summary>
        private static Dictionary<(Character, Identifier), string> notOffered => Mine.notOffered;
        private static ref List<Fabricator> crisisFabs => ref Mine.crisisFabs;
        private static ref List<Deconstructor> crisisDecons => ref Mine.crisisDecons;
        private static ref double machinesNext => ref Mine.machinesNext;

        /// <summary>Once a second: one job per patient whose Life step waits for a remedy one batch makes (or that waits in a machine).</summary>
        private static void PublishCrisis(double now)
        {
            blocks.Clear();
            CarePlan.LifeBlocks(blocks);
            if (Fixes.CareSurgeryCraft.On) { SurgeryBlocks(blocks); }
            int blocked = blocks.Count;
            MadeForLife(now);
            if (blocks.Count == 0) { return; }
            if (Cadence.Due(ref machinesNext, now, LookKeep) || crisisFabs == null) { (crisisFabs, crisisDecons) = Fabrication.Machines(); }
            offered.Clear();
            for (int i = 0; i < blocks.Count; i++)
            {
                var (p, remedy) = blocks[i];
                bool made = i >= blocked;
                if (p == null || p.Removed || p.IsDead || remedy.IsEmpty || offered.Contains(p)) { continue; }
                if (!Worth(p, remedy, out var stake, out float clock, out string why))
                {
                    NotOffered(p, remedy, why);
                    continue;
                }
                var output = OutputOf(remedy, out var machine, now);
                FabricationRecipe recipe = null;
                if (output == null)
                {
                    // Under way (a fabricator makes it now): nothing more for this patient. A made batch's record offers only its take-out.
                    if (Fabrication.Making(crisisFabs, remedy) > 0)
                    {
                        offered.Add(p);
                        continue;
                    }
                    if (made) { continue; }
                    var look = LookAt(remedy, now);
                    if (look.Recipe == null)
                    {
                        NotOffered(p, remedy, look.Why);
                        continue;
                    }
                    recipe = look.Recipe;
                }
                offered.Add(p);
                if (job != null && job.CrisisFor != p)
                {
                    // One job crew-wide: a normal job not yet at its machine's end steps aside for the life (the board ends its lease).
                    if (job.CrisisFor == null && job.Lease != null && job.Lease.Live && !job.Objective.IsCompleted)
                    {
                        Leases.Release(job.Lease, LeaseEnd.Preempted, $"危機做藥優先（{p.Name} 等 {Name(remedy)}）");
                    }
                    continue;
                }
                Offer(p, remedy, stake, clock, recipe, output, machine);
            }
        }

        /// <summary>
        /// The crisis batches whose patient still has a Life plan, added to this second's blocks after the plan's own (their
        /// take-out, supplies-1: once made the remedy counts as aboard and the plan no longer lists it, yet first aid can't take
        /// it from the fabricator); records past their time or whose patient is no longer at stake are forgotten.
        /// </summary>
        private static void MadeForLife(double now)
        {
            if (crisisBatches.Count == 0) { return; }
            batchesGone.Clear();
            foreach (var pair in crisisBatches)
            {
                var p = pair.Value.Patient;
                if (now >= pair.Value.Until || p == null || p.Removed || p.IsDead || CarePlan.Of(p) is not CarePlan.Plan plan || !plan.Life)
                {
                    batchesGone.Add(pair.Key);
                    continue;
                }
                if (!blocks.Contains((p, pair.Key))) { blocks.Add((p, pair.Key)); }
            }
            foreach (var id in batchesGone) { crisisBatches.Remove(id); }
            batchesGone.Clear();
        }

        /// <summary>The patient's craft stake and clock; false with why when it is no crisis craft (blood, not a Life step, no clock).</summary>
        private static bool Worth(Character p, Identifier remedy, out Stake stake, out float clock, out string why)
        {
            stake = CareStakes.Craft(CarePlan.LifeOf(p), CarePlan.ClockOf(p), Weights.Default, out clock);
            why = MedicalKnowledge.IsBloodPackItem(remedy) ? "血袋不做（抽血只在平靜時）"
                : stake.Layer != Layer.Life ? "不是救命步驟"
                : float.IsInfinity(clock) || float.IsNaN(clock) ? "沒有時限（不算救命步驟）" : null;
            return why == null;
        }

        /// <summary>Says once per (patient, remedy) and reason why no crisis craft is offered (Detail).</summary>
        private static void NotOffered(Character p, Identifier remedy, string why)
        {
            if (notOffered.TryGetValue((p, remedy), out string said) && said == why) { return; }
            if (notOffered.Count > 256) { notOffered.Clear(); }
            notOffered[(p, remedy)] = why;
            Log.Detail(LogArea.Medical, $"[CWP 醫藥] 不在戰鬥中做：{Name(remedy)}（{p.Name}；{why}）", Color.LightBlue);
        }

        /// <summary>The remedy made aboard, waiting in a fabricator's output that isn't running (null: none), and its machine.</summary>
        private static Item OutputOf(Identifier remedy, out Item machine, double now)
        {
            machine = null;
            foreach (var f in crisisFabs)
            {
                var output = f.OutputContainer?.Inventory;
                if (f.fabricatedItem != null || output == null || output.Locked) { continue; }
                foreach (var item in output.AllItems)
                {
                    if (item.Removed || item.Condition <= 0f || item.Prefab.Identifier != remedy || !Fabrication.Ours(item)) { continue; }
                    if (leftAlone.TryGetValue(item, out double until) && now < until) { continue; }
                    machine = f.Item;
                    return item;
                }
            }
            return null;
        }

        /// <summary>
        /// Whether one batch of <paramref name="remedy"/> can be made now, planned for the most skilled bot at home: the plan is
        /// exactly one Craft step of the remedy itself (no salvage, no ingredient first), at a maker that is free and that no
        /// player touched within 10 s.
        /// </summary>
        private static Look LookAt(Identifier remedy, double now)
        {
            if (looks.TryGetValue(remedy, out var look) && now < look.Until) { return look; }
            looks[remedy] = look ??= new Look();
            look.Until = now + LookKeep;
            look.Recipe = null;
            var rep = Representative();
            if (rep == null)
            {
                look.Why = "沒有人能做";
                return look;
            }
            var fabs = Untouched(crisisFabs, now);
            if (fabs.Count == 0)
            {
                look.Why = crisisFabs.Count == 0 ? "船上沒有製造機" : "沒有可用的製造機：玩家 10 秒內動過";
                return look;
            }
            var t = CrisisTarget(remedy, rep.Name);
            var plan = new Pass(rep, fabs, crisisDecons, new List<Target> { t }, now).Plan(t);
            look.Why = OneBatch(plan, remedy);
            if (look.Why != null) { return look; }
            var recipe = (FabricationRecipe)plan.Steps[0].Recipe.Tag;
            foreach (var f in Fabrication.Makers(fabs, recipe, rep))
            {
                if (f.fabricatedItem == null) { look.Recipe = recipe; }
            }
            if (look.Recipe == null) { look.Why = "製造機都在忙"; }
            return look;
        }

        /// <summary>Null when the plan is exactly one Craft step of the remedy, else why not.</summary>
        private static string OneBatch(CraftPlanner.Plan plan, Identifier remedy) =>
            !plan.Ok ? CraftPlanner.DescribeLack(plan, Name)
            : plan.Steps.Count != 1 || plan.Steps[0].Kind != CraftPlanner.StepKind.Craft || plan.Steps[0].Item != remedy ? "要先拆或先做材料（危機中只做一批）" : null;

        /// <summary>The remedy as one medicine to make: one, none aboard, a patient's.</summary>
        private static Target CrisisTarget(Identifier remedy, string forWhom) =>
            new Target { Item = remedy, Name = Name(remedy), For = forWhom, Need = 1, Have = 0, Patient = true, Urgency = CraftPlanner.Urgency(1, 0, true) };

        /// <summary>The fabricators no player touched within 10 s (Actuate.May, I5).</summary>
        private static List<Fabricator> Untouched(List<Fabricator> fabs, double now)
        {
            var list = new List<Fabricator>(fabs.Count);
            foreach (var f in fabs)
            {
                if (Actuate.May(f.Item, now)) { list.Add(f); }
            }
            return list;
        }

        /// <summary>The most skilled managed bot at home that is able (who the look plans for).</summary>
        private static Character Representative()
        {
            Character best = null;
            float skill = float.NegativeInfinity;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !HomeScope.IsHome(c.Submarine)) { continue; }
                float s = c.GetSkillLevel(Tags.MedicalSkill);
                if (s > skill) { (best, skill) = (c, s); }
            }
            return best;
        }

        /// <summary>
        /// The batch's seconds at <paramref name="bot"/>'s skill (vanilla Fabricator.GetRequiredTime, private, through the
        /// publicized assembly; it allocates, V7): at <paramref name="fab"/>, or the nearest maker of the last look. Kept per
        /// (recipe, bot) for <see cref="LookKeep"/> s. NaN: no fabricator makes it for this bot.
        /// </summary>
        private static float CraftSeconds(FabricationRecipe recipe, Fabricator fab, Character bot, double now)
        {
            if (craftTimes.TryGetValue((recipe, bot), out var kept) && now < kept.Until) { return kept.Seconds; }
            if (fab == null)
            {
                var fabs = boardFabs ?? crisisFabs;
                if (fabs != null)
                {
                    foreach (var f in Fabrication.Makers(fabs, recipe, bot))
                    {
                        fab = f;
                        break;
                    }
                }
            }
            float seconds = fab == null ? float.NaN : fab.GetRequiredTime(recipe, bot);
            if (craftTimes.Count > 256) { craftTimes.Clear(); }
            craftTimes[(recipe, bot)] = (now + LookKeep, seconds);
            return seconds;
        }

        /// <summary>Round start: the crisis side forgotten (the counters too).</summary>
        private static void ResetCrisis()
        {
            looks.Clear();
            craftTimes.Clear();
            blocks.Clear();
            recheck.Clear();
            offered.Clear();
            notOffered.Clear();
            crisisBatches.Clear();
            ResetSurgeryCraft();
            batchesGone.Clear();
            crisisFabs = null;
            crisisDecons = null;
            machinesNext = 0;
            CrisisCrafts = CrisisWrong = 0;
        }
    }
}
