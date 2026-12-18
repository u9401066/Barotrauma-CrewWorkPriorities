using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 醫療用品製作 (keeping medicine in stock). Every medicine wanted aboard has a count: the port checklist's kit
    /// (<see cref="MedicalKnowledge.Kit"/>: saline 4; with Neurotrauma the blood bank's empty packs and cartridges by
    /// the crew), and one of whatever a patient needs now and nothing aboard gives (<see cref="MedBrief.MissingNow"/>).
    /// What the bots can get at counts, not a player's pockets. In peace a free medic makes what is short, the most
    /// urgent first (<see cref="CraftPlanner.Urgency"/>), one job crew-wide at a time through <see cref="Fabrication"/>.
    /// Since 2.20.5 a missing ingredient no longer ends it (play 12-07: "船上沒有 Thiamine … 硫酸×1（船上 0）" and
    /// nothing happened): <see cref="CraftPlanner"/> finds something expendable to deconstruct into it, or makes it
    /// first, and the steps are done one at a time, planning again after each (MedicalCrafting.Plans.cs, .Salvage.cs).
    /// A step that fails makes that medicine wait (a busy machine or a medic called away a minute, anything else five);
    /// why is in the log. Only medics craft medicine, and one whose skill would stretch a batch beyond
    /// <see cref="MaxBatchSeconds"/> doesn't start it. Never used up: a blood pack (none can be made aboard), another
    /// kit item below its own count, the last of an ingredient a more urgent medicine needs. A reusable device is
    /// counted whatever its condition (<see cref="MedicalKnowledge.IsDevice"/>: Neurotrauma's AutoPulse on a patient is
    /// mostly at 0); what is reusable at all (<see cref="MedicalKnowledge.IsReusable"/>, also a battery-run device) is made
    /// at most its need per round (<see cref="MayStart"/>): it is never used up, so more means the count misses one. A batch the fabricator cancels (a player's cancel, an ingredient taken out) doesn't count and
    /// is tried again soon. What is made doesn't stay in the machine (MedicalCrafting.Collect.cs), the medic's other
    /// duties decide what it may take on (<see cref="Takes"/>), and trouble aboard puts the job down (MedicalCrafting.Jobs.cs).
    /// </summary>
    internal static partial class MedicalCrafting
    {
        internal static Module Register() => new Module("醫療用品製作") { Tick = (m, c) => Update(), Reset = Reset };

        private const double UpdateInterval = 10.0;
        private const double Timeout = 180.0;
        /// <summary>A salvage run includes the deconstructor's own time.</summary>
        private const double SalvageTimeout = 300.0;
        private const double RetryAfter = 300.0;
        /// <summary>Called away, or the fabricator was busy: tried again after this.</summary>
        private const double ShortRetry = 60.0;
        private const float Priority = 25f;
        /// <summary>After starting a batch, that item isn't looked at again for this long.</summary>
        private const double Settle = 120.0;
        /// <summary>
        /// A batch that would take longer than this isn't started. Vanilla's fabricator never fails for lack of skill, it
        /// slows down: five times and more below the recipe's level (an AED at electrical 15 of 50: ten times).
        /// </summary>
        internal const float MaxBatchSeconds = 300f;

        private enum JobKind { Batch, Ingredient, Salvage, Collect }

        private sealed class Job
        {
            public Character Bot;
            public AIObjective Objective;
            public JobKind Kind;
            /// <summary>The medicine this is for.</summary>
            public Identifier Target;
            /// <summary>What the step makes (the medicine or an ingredient), or what it deconstructs.</summary>
            public Identifier Item;
            public double Started;
            /// <summary>How many were aboard when the medic set off (<see cref="Made"/>).</summary>
            public int Before;
            /// <summary>A patient needs the medicine now (what it leaves in the machine is fetched even from a ward round).</summary>
            public bool Patient;
            /// <summary>Collect: the item taken out, and the machine it sits in.</summary>
            public Item Output, Machine;
            /// <summary>Collect: how many more of the kind came along once the medic stood at the machine.</summary>
            public int Extra;
            public AIObjectiveFabricate Batch => Objective as AIObjectiveFabricate;
            public AIObjectiveSalvage Salvage => Objective as AIObjectiveSalvage;
            public string Failure => Batch?.Failure ?? Salvage?.Failure;
            /// <summary>Failed on a machine in use: tried again soon.</summary>
            public bool Busy => Salvage?.Busy == true;
            /// <summary>2.22.6 (§3.7): the board lease the job carries out (null: the module's own pick, the legacy path).</summary>
            public BoardLease Lease;
            /// <summary>2.22.6 (§3.7, D4): the patient a crisis craft is for (null: the normal job).</summary>
            public Character CrisisFor;
        }

        /// <summary>A batch the fabricator is on: counted once the item turns up, not if the batch is cancelled.</summary>
        private sealed class Batch
        {
            public Fabricator Fab;
            public FabricationRecipe Recipe;
            public int Before;
            /// <summary>An ingredient's batch: the medicine it is for, and when to stop waiting for it.</summary>
            public Identifier Target;
            public double Until;
        }

        /// <summary>A medicine wanted aboard that is short.</summary>
        internal sealed class Target
        {
            public Identifier Item;
            public string Name, For;
            public int Need, Have;
            /// <summary>A patient needs it now and nothing aboard gives it.</summary>
            public bool Patient;
            public float Urgency;
        }

        /// <summary>How long the medic that pocketed a salvaged ingredient is waited for before another may plan.</summary>
        private const double CarrierHold = 180.0;

        private static Job job;
        /// <summary>
        /// The medic that pocketed what it salvaged goes on with that medicine itself: another one can't use what is in
        /// its pockets, would find the ingredient still missing and salvage again.
        /// </summary>
        private static Character carrier;
        private static double carrierUntil;
        /// <summary>An ingredient being made for a medicine: nothing else starts until it is out.</summary>
        private static Batch ingredient;
        private static readonly Dictionary<Identifier, double> skip = new Dictionary<Identifier, double>();
        /// <summary>Batches of each kit item made this round (<see cref="MayStart"/>): turned up, not just started.</summary>
        private static readonly Dictionary<Identifier, int> started = new Dictionary<Identifier, int>();
        private static readonly Dictionary<Identifier, Batch> pending = new Dictionary<Identifier, Batch>();
        /// <summary>Why each medicine couldn't be planned, as last logged (said again only when it changes).</summary>
        private static readonly Dictionary<Identifier, string> lacks = new Dictionary<Identifier, string>();
        private static double nextUpdate;
        private static int made, failed, salvaged, collected;
        private static string lastShort;

        public static void Reset()
        {
            job = null;
            ingredient = null;
            carrier = null;
            skip.Clear();
            started.Clear();
            pending.Clear();
            lacks.Clear();
            ResetSalvage();
            ResetCollect();
            planPass = null;
            ResetPlans();
            ResetBoard();
            nextUpdate = 0;
            made = failed = salvaged = collected = 0;
            lastShort = null;
        }

        /// <summary>
        /// Nothing aboard that comes before medicine: no fight, no boarders, no damage control, no fire. A job under way
        /// is put down when this ends (<see cref="Follow"/>); a fire below the damage-control threshold used to let a
        /// new step start. 2.22.8 arrestfirst (8M-13): nor anyone of the crew in arrest (the crisis craft, which saves a life, is not this).
        /// </summary>
        private static bool Quiet() => Calm() && !(Fixes.CareArrestFirst.On && Resuscitation.AnyCrewArrest());

        /// <summary><see cref="Quiet"/> without the arrest (the 2.22.7 test: the crisis craft's words).</summary>
        private static bool Calm() => (WorldState.Holds(Cond.Peace) || AfterBattle()) && !DamageControl.Active && !FireFighting.Active && !WorldState.Boarded;

        /// <summary>
        /// 2.22.2 §21.6 (&lt;CareFixes postbattlecare&gt;): the enemy vessel is held off or beaten (Contained, Recovered, or
        /// Closed: deep review 3, a won fight does not end the calm) and nothing else is going on (IncidentBook.Calm: no other vessel in a fight, no Life or Ship dead letter), though the
        /// enemy is still near enough for the combat flag: medicine is made again, what a patient needs now first.
        /// </summary>
        private static bool AfterBattle() =>
            Fixes.PostBattleCare.On && IncidentBook.Any(IncidentKind.EnemyVessel, IncidentState.Contained, IncidentState.Recovered, IncidentState.Closed) &&
            // 2.22.4 K2 (§3.3, <MachineFixes shipmode>): the ship mode's Quiet while it is live (no enemy vessel fighting, no
            // sub fire, undeferred breach or dead letter, not flooding), else IncidentBook.Calm as in 2.22.3.
            (ShipMode.Live ? ShipMode.Quiet : IncidentBook.Calm());

        public static void Update()
        {
            if (!MedicalKnowledge.Settings.Craft || !Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = Timing.TotalTime;
            TrackCarried(now);
            PlanStep(now);
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            bool quiet = Quiet();
            // 2.22.6 (§3.7): on the board the job's Wanted puts the normal job down (the board withdraws it), a crisis craft
            // is never put down for the crisis; the module's own put-down only off the board.
            bool board = OnBoard;
            Follow(now, quiet || board);
            SettleBatches(now);
            SettleIngredient(now);
            if (job != null || !quiet)
            {
                normalWanted = false;
                return;
            }
            if (carrier != null && (now >= carrierUntil || carrier.Removed || carrier.IsDead)) { carrier = null; }
            if (board)
            {
                Survey(now);
                return;
            }
            // The old pick: only with <CareFixes craftincrisis> or <CareFixes rescueboard> off (or the board's jobs off).
            // Nobody free: nothing is looked at (the looks below each go through every item aboard).
            var medic = PickMedic(out var duty);
            if (medic?.AIController is not HumanAIController ai) { return; }
            var (fabs, decons) = Fabrication.Machines();
            StartFor(medic, ai, duty, fabs, decons, now);
        }

        /// <summary>
        /// The medic's next step for medicine (the old pick's tail; on the board the granted bot's): something waiting in a
        /// machine, else the medicines that are short, the most urgent first. True: a job started.
        /// </summary>
        private static bool StartFor(Character medic, HumanAIController ai, Duty duty, List<Fabricator> fabs, List<Deconstructor> decons, double now)
        {
            if (TryCollect(medic, ai, duty, fabs, decons, now)) { return true; }
            if (ingredient != null) { return false; }
            var targets = Targets(fabs);
            Pass pass = null;
            foreach (var t in targets)
            {
                if ((skip.TryGetValue(t.Item, out double until) && now < until) || !Takes(duty, t.Patient, indirect: false)) { continue; }
                int n = started.GetValueOrDefault(t.Item);
                if (!MayStart(n, t.Need, MedicalKnowledge.IsReusable(t.Item)))
                {
                    skip[t.Item] = double.PositiveInfinity;
                    Log.Problem(LogArea.Medical, $"[CWP 醫療] 這一趟已經做了 {n} 個 {t.Name}，船上只算到 {t.Have}/{t.Need}（裝置不會用掉，算不到的可能被帶下船或掉在船外）→ 這一趟不再做", Color.Orange);
                    continue;
                }
                if (TryStart(t, pass ??= new Pass(medic, fabs, decons, targets, now), ai, duty, now)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The medicines that are short, the most urgent first: the kit by its counts, and one of anything else a patient
        /// needs now that a fabricator could make. What a fabricator is making counts as there already.
        /// </summary>
        private static List<Target> Targets(List<Fabricator> fabs)
        {
            var missing = MedBrief.MissingNow;
            var list = new List<Target>();
            foreach (var k in MedicalKnowledge.Kit())
            {
                list.Add(new Target { Item = k.Item, Name = k.Name, For = k.For, Need = k.Need, Patient = missing.Contains(k.Item) });
            }
            foreach (var id in missing)
            {
                if (list.Any(t => t.Item == id) || !ItemPrefab.Prefabs.TryGet(id, out var prefab) || prefab.FabricationRecipes.Count == 0) { continue; }
                list.Add(new Target { Item = id, Name = prefab.Name.Value, For = "現在的傷患", Need = 1, Patient = true });
            }
            var stock = MedicalKnowledge.StockOf(list.Select(t => t.Item).ToHashSet());
            foreach (var t in list)
            {
                t.Have = stock.GetValueOrDefault(t.Item) + Fabrication.Making(fabs, t.Item);
                t.Urgency = CraftPlanner.Urgency(t.Need, t.Have, t.Patient);
            }
            // After a battle (§21.6) what a patient needs now comes first, then the kit by urgency.
            bool patientsFirst = AfterBattle();
            return list.Where(t => t.Have < t.Need).OrderByDescending(t => patientsFirst && t.Patient).ThenByDescending(t => t.Urgency).ThenBy(t => t.Name).ToList();
        }

        /// <summary>
        /// Whether another batch may start this round (pure, self-tested): a reusable device at most its need per round
        /// (batches that turned up, <see cref="Made"/>), anything else (used up: saline, casts) as often as it runs short.
        /// </summary>
        internal static bool MayStart(int madeThisRound, int need, bool device) => !device || madeThisRound < need;

        /// <summary>
        /// A started batch (pure, self-tested): still being made (null), made (one more aboard than when the medic set
        /// off), or not (the fabricator cancelled it: a player pressed cancel, an ingredient was taken out).
        /// </summary>
        internal static bool? Made(bool stillMaking, int before, int after) => stillMaking ? null : after > before;

        /// <summary>A batch at this crafter's skill is worth starting (pure). Checked by cwp:selftest.</summary>
        internal static bool WorthStarting(float seconds) => seconds <= MaxBatchSeconds;

        /// <summary>
        /// A device's started batch that is done: a made one counts toward <see cref="MayStart"/>, a cancelled one is
        /// tried again soon (a consumable isn't followed: being used meanwhile, its count says nothing). 2.22.4 review
        /// (runtime-1): before and after are counted live (MedicalKnowledge.CountAboardDirect, as SettleIngredient's CountOurs),
        /// not from the item snapshot, which may not have the device the fabricator just made yet.
        /// </summary>
        private static void SettleBatches(double now)
        {
            foreach (var (item, b) in pending.ToList())
            {
                bool making = !b.Fab.Item.Removed && b.Fab.fabricatedItem == b.Recipe;
                if (Made(making, b.Before, MedicalKnowledge.CountAboardDirect(item)) is not bool done) { continue; }
                pending.Remove(item);
                if (done)
                {
                    started[item] = started.GetValueOrDefault(item) + 1;
                    continue;
                }
                made--;
                failed++;
                skip[item] = now + ShortRetry;
                Log.Problem(LogArea.Medical, $"[CWP 醫療] {ItemPrefab.Prefabs[item].Name.Value} 沒做出來（製造被取消或材料被拿走），{ShortRetry:0} 秒後再試", Color.Orange);
            }
        }

        /// <summary>
        /// The ingredient a medic started for a medicine: once the fabricator is done with it (or has been at it far too
        /// long) the next pass plans again, now with it aboard; a cancelled one makes the medicine wait a minute.
        /// </summary>
        private static void SettleIngredient(double now)
        {
            if (ingredient == null) { return; }
            var b = ingredient;
            var item = b.Recipe.TargetItem;
            bool making = !b.Fab.Item.Removed && b.Fab.fabricatedItem == b.Recipe && now < b.Until;
            if (Made(making, b.Before, CountOurs(item.Identifier)) is not bool done) { return; }
            ingredient = null;
            string target = Name(b.Target);
            if (done)
            {
                Log.Detail(LogArea.Medical, $"[CWP 醫療] {item.Name.Value} 做好了（在{b.Fab.Item.Name}）→ 接著做 {target}", Color.LightGreen);
                return;
            }
            failed++;
            skip[b.Target] = now + ShortRetry;
            Log.Line($"[CWP 醫療] {item.Name.Value} 沒做出來（{(now >= b.Until ? "等太久" : "製造被取消或材料被拿走")}），{target} {ShortRetry:0} 秒後再試", Color.Orange);
        }

        /// <summary>
        /// How many of an ingredient must stay aboard whatever is made: every blood pack (int.MaxValue: none can be made
        /// aboard), and of a kit item its own need (Ringer's and bandages take saline, never below 4). Anything else
        /// isn't listed.
        /// </summary>
        internal static Dictionary<ItemPrefab, int> Reserved(List<MedicalKnowledge.KitItem> kit)
        {
            var reserved = new Dictionary<ItemPrefab, int>();
            foreach (var pack in MedicalKnowledge.BloodPacks)
            {
                if (ItemPrefab.Prefabs.TryGet(pack, out var prefab)) { reserved[prefab] = int.MaxValue; }
            }
            foreach (var k in kit)
            {
                if (ItemPrefab.Prefabs.TryGet(k.Item, out var prefab) && !reserved.ContainsKey(prefab)) { reserved[prefab] = k.Need; }
            }
            return reserved;
        }

        /// <summary>
        /// A medic at home (aboard, or in our station while it is home: it fetches each ingredient by name and walks to the
        /// sub's machines) with time for medicine, not hurt: a free one before one standing by or on its ward round
        /// (<see cref="DutyOf"/>, which limits what it takes on), then one aboard, then the most skilled. While one carries
        /// an ingredient it salvaged (<see cref="carrier"/>), only that one.
        /// </summary>
        private static Character PickMedic(out Duty duty)
        {
            var medic = Character.CharacterList.Where(c => c.IsBot && c.IsMedic && Config.IsManagedBot(c) && WorldState.IsAvailable(c) && HomeScope.IsHome(c.Submarine) && (carrier == null || c == carrier) &&
                    !Casualty.IsWounded(c) && !MedicalKnowledge.NeedsCare(c) && DutyOf(c) != null)
                .OrderBy(c => (int)DutyOf(c).Value).ThenBy(c => c.CurrentHull == null ? 1 : 0).ThenByDescending(c => WorldState.IsCrewSub(c.Submarine))
                .ThenByDescending(c => c.GetSkillLevel(Tags.MedicalSkill)).FirstOrDefault();
            duty = medic != null && DutyOf(medic) is Duty d ? d : Duty.Free;
            return medic;
        }

        /// <summary>Ours aboard whatever its condition or who holds it (an ingredient turning up, a kind's keep count).</summary>
        private static int CountOurs(Identifier item) => Item.ItemList.Count(i => !i.Removed && i.Prefab.Identifier == item && MedicalKnowledge.Ours(i));

        private static string Name(Identifier item) => ItemPrefab.Prefabs.TryGet(item, out var prefab) ? prefab.Name.Value : item.Value;

        public static string Summary() =>
            !MedicalKnowledge.Settings.Craft ? "醫療用品製作：關閉" :
            $"醫療用品製作：做好 {made}、沒做成 {failed}、拆了 {salvaged} 件、從機器取出 {collected} 個{(job != null ? $"｜{job.Bot.Name} 正在{Verb(job.Kind)} {Name(job.Item)}" : "")}" +
            $"{(ingredient != null ? $"｜等 {ingredient.Recipe.TargetItem.Name.Value} 做好" : "")}{(lastShort != null ? $"｜{lastShort}" : "")}";
    }
}
