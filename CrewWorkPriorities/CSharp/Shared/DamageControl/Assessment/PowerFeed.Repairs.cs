// 2.22.8 (K3, SPEC-2.22.8 §3.8 P1, D-8.12, APPROX A-8.7): PowerFeed's one acting answer: a starved important load whose cause
// is BrokenLink with a really broken blocker (DamageControl.Broken) gets a repair job on the blocker, also in calm, one per
// blocker. Not a DamageDuty key (the spec's (DamageDuty, blocker, PowerFeed)): the damage duties are the dispatch's, published
// only during damage control and withdrawn when not its own; a BoardJob (kind Job, source 41, D-8.35: ErrandSource.PowerRepair)
// runs in calm too. A blocker damage control already has a Device job for is left to it (Dispatch.PublishPowerFeed). Executor:
// vanilla AIObjectiveRepairItem (Ref R114), as the dispatch's device repair. Stake: the oxygen generator's people on the air
// clock (Life when that clock is shorter than the work plus a minute's walk, APPROX), a pump's people in its pool, else
// Weights.PowerFeedLives × aboard; fabricators and deconstructors are Upkeep.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): PowerFeed's repair jobs on broken links.</summary>
    internal static partial class PowerFeed
    {
        /// <summary>The repair jobs' source number (kind Job's Sub): ErrandSource.PowerRepair.</summary>
        internal const int RepairSource = (int)ErrandSource.PowerRepair;
        /// <summary>A want is fresh this long (the dispatch asks once a second).</summary>
        private const double WantFresh = 2.5;
        /// <summary>APPROX A-8.7: the walk added to the work when deciding whether the air clock makes the repair a Life job (s).</summary>
        private const float AirWalk = 60f;
        /// <summary>A blocker not wanted for this long, and not held, is forgotten (s).</summary>
        private const double ForgetAfter = 60.0;
        /// <summary>The report's group of the repair jobs.</summary>
        private const string RepairGroup = "修電";
        /// <summary>The repair's actuation label (vanilla's repair order identifier).</summary>
        private static readonly Identifier RepairLabel = "repairsystems".ToIdentifier();

        /// <summary>One broken blocker's repair job.</summary>
        private sealed class Fix
        {
            /// <summary>The broken junction box, relay or battery.</summary>
            public Item Blocker;
            /// <summary>The (last) starved load it blocks.</summary>
            public Item Load;
            /// <summary>Its board job (made once).</summary>
            public BoardJob Job;
            /// <summary>When the dispatch last wanted it, and when this run of wants began.</summary>
            public double WantedAt = double.NegativeInfinity, Since;
            /// <summary>When it was last priced (several loads in one second: the most at stake wins).</summary>
            public double PricedAt = double.NegativeInfinity;
            /// <summary>Its class (the most at stake this second).</summary>
            public WorkClass Class = WorkClass.Ship;
            /// <summary>Its lives and clock (the most at stake this second).</summary>
            public float Lives, Clock = float.PositiveInfinity;
            /// <summary>Offered this second.</summary>
            public bool Offered;
            /// <summary>The last appraisal's refusal (the dead letter's reason when nobody can).</summary>
            public string Blocked;
            /// <summary>When a bot last appraised it feasible.</summary>
            public double FeasibleAt = double.NegativeInfinity;
            /// <summary>The bot the grant sent (null: none now).</summary>
            public Character Bot;
        }

        /// <summary>The blockers wanted lately.</summary>
        private static Dictionary<Item, Fix> fixes => Mine.fixes;

        /// <summary>A pump downstream of this live repair. The blocker's own room does not identify the flooded pool.</summary>
        internal static Hull BlockedPumpRoom(Item blocker) =>
            blocker != null && !blocker.Removed && fixes.TryGetValue(blocker, out var fix) &&
            (fix.Offered || fix.Bot != null) && DamageControl.Broken(blocker) && fix.Load is Item load && !load.Removed &&
            load.GetComponent<Pump>() != null ? load.CurrentHull : null;

        /// <summary>Blockers to forget (reused).</summary>
        private static readonly List<Item> forget = new List<Item>();
        /// <summary>Repairs asked, granted and finished this round.</summary>
        private static ref int repairWants => ref Mine.repairWants;
        private static ref int repairGrants => ref Mine.repairGrants;
        private static ref int repairsFixed => ref Mine.repairsFixed;

        /// <summary>
        /// The dispatch's want (once a second per BrokenLink load with a broken blocker and no Device job): the blocker's job
        /// priced by the load (the most at stake among its loads this second).
        /// </summary>
        internal static void WantRepair(Item load, Item blocker, double now)
        {
            if (load == null || blocker == null) { return; }
            if (!fixes.TryGetValue(blocker, out var fix)) { fixes[blocker] = fix = new Fix { Blocker = blocker, Since = now }; }
            if (now - fix.WantedAt > WantFresh)
            {
                fix.Since = now;
                repairWants++;
            }
            fix.WantedAt = now;
            Price(fix, load, now);
        }

        /// <summary>The class, lives and clock of the repair for <paramref name="load"/>; kept when another load this second weighs more.</summary>
        private static void Price(Fix fix, Item load, double now)
        {
            var w = Weights.Default;
            int aboard = System.Math.Max(1, HazardMap.Aboard());
            var cls = WorkClass.Ship;
            float lives = w.PowerFeedLives * aboard, clock = float.PositiveInfinity;
            if (load.GetComponent<OxygenGenerator>() != null)
            {
                int people = DamageControl.PeopleOnAirClock();
                clock = DamageControl.AirClock;
                if (people > 0) { lives = people; }
                if (people > 0 && clock < w.DefaultWork + AirWalk) { cls = WorkClass.Life; }
            }
            else if (load.GetComponent<Pump>() != null)
            {
                int people = DamageControl.PeopleInPool(load.CurrentHull);
                if (people > 0) { lives = people; }
            }
            else if (load.GetComponent<Turret>() != null && CutsGun(fix.Blocker)) { lives = GunShare * aboard; }
            else if (load.GetComponent<Fabricator>() != null || load.GetComponent<Deconstructor>() != null) { cls = WorkClass.Upkeep; }
            bool fresh = fix.PricedAt != now;
            if (!fresh && (cls > fix.Class || (cls == fix.Class && lives <= fix.Lives))) { return; }
            fix.PricedAt = now;
            fix.Load = load;
            fix.Class = cls;
            fix.Lives = lives;
            fix.Clock = clock;
        }

        /// <summary>Publishes the wanted repairs whose blocker is still broken; forgets old ones (inside BoardJobs.Tick).</summary>
        private static void PublishRepairs(double now)
        {
            forget.Clear();
            foreach (var pair in fixes)
            {
                var fix = pair.Value;
                var blocker = pair.Key;
                fix.Offered = false;
                bool gone = blocker.Removed || (now - fix.WantedAt > ForgetAfter && fix.Bot == null);
                if (gone) { forget.Add(blocker); continue; }
                if (now - fix.WantedAt > WantFresh || !DamageControl.Broken(blocker)) { continue; }
                var job = RepairJob(fix);
                job.Offer = RepairOffer(fix);
                fix.Offered = BoardJobs.Publish(job);
            }
            foreach (var item in forget) { fixes.Remove(item); }
        }

        /// <summary>The blocker's job (made once).</summary>
        private static BoardJob RepairJob(Fix fix) => fix.Job ??= new BoardJob
        {
            Appraise = (bot, offer) => AppraiseRepair(fix, bot),
            Act = lease => ActRepair(fix, lease),
            Wanted = () => On && !fix.Blocker.Removed && (fix.Offered || fix.Bot != null) && DamageControl.Broken(fix.Blocker),
            Ended = (lease, end, why) => { if (fix.Bot == lease.Bot) { fix.Bot = null; } },
            Group = RepairGroup,
            Priority = () => fix.Class == WorkClass.Upkeep ? Config.MinPriority + Config.Step : Bands.DamageDuty,
        };

        /// <summary>The offer: Life (floor, the air clock), Ship or Upkeep, the lives at stake.</summary>
        private static WorkOffer RepairOffer(Fix fix)
        {
            var w = Weights.Default;
            var key = new WorkKey(WorkKind.Job, fix.Blocker.ID, RepairSource);
            string label = $"修電：{fix.Blocker.Name}（{fix.Load?.Name ?? "?"}缺電）";
            int site = fix.Blocker.CurrentHull?.ID ?? 0;
            float clock = float.IsInfinity(fix.Clock) || float.IsNaN(fix.Clock) ? float.PositiveInfinity : System.Math.Max(1f, fix.Clock);
            var stake = fix.Class switch
            {
                WorkClass.Life => new Stake(Layer.Life, fix.Lives, w.LifeQ, w.DefaultWork),
                WorkClass.Upkeep => new Stake(Layer.Rest, 0f, 0f, w.DefaultWork, prevented: fix.Lives, points: Config.MinPriority + Config.Step),
                _ => new Stake(Layer.Ship, fix.Lives, w.LifeQ, w.DefaultWork),
            };
            return new WorkOffer(key, label, "PowerFeed", LeaseRules.ClassValue(fix.Class), clock, site, fix.Class, ttl: 3f, floor: fix.Class == WorkClass.Life, stake: stake);
        }

        /// <summary>A bot's appraisal: able, allowed by the repair rules, nobody else repairing it, vanilla's skill gate (lifted for a Life job), the walk.</summary>
        private static Appraisal AppraiseRepair(Fix fix, Character bot)
        {
            var item = fix.Blocker;
            string why = !ChoreBoard.Able(bot) ? "不能去"
                : RepairRules.Denied(bot, item, quiet: true) is string denied ? denied
                : AIObjectiveRepairItems.IsItemRepairedByAnother(bot, item) ? "別人在修"
                : Dispatch.RepairChance(BestSkill(item, bot), true, fix.Class == WorkClass.Life) <= 0f ? "技術不夠" : null;
            if (why != null)
            {
                fix.Blocked = why;
                return Appraisal.Blocked(why);
            }
            var a = ChoreBoard.Trip(bot, null, item.CurrentHull, fix.Class);
            if (a.Feasible) { fix.FeasibleAt = GameClock.Now; } else { fix.Blocked = "走不到"; }
            return a;
        }

        /// <summary>The bot's best chance on the item's repairables (0: none).</summary>
        private static float BestSkill(Item item, Character bot)
        {
            float best = 0f;
            foreach (var r in item.Repairables) { best = System.Math.Max(best, r.DegreeOfSuccess(bot)); }
            return best;
        }

        /// <summary>The grant: said (power.fix), logged, and vanilla's repair until the blocker is whole.</summary>
        private static Actuation ActRepair(Fix fix, BoardLease lease)
        {
            var bot = lease.Bot;
            var item = fix.Blocker;
            if (bot == null || item.Removed || !DamageControl.Broken(item)) { return null; }
            fix.Bot = bot;
            repairGrants++;
            string load = fix.Load?.Name ?? "?";
            string stake = fix.Class == WorkClass.Life ? $"{fix.Lives:0} 人在缺氧倒數 {fix.Clock:0} 秒" : $"{(fix.Class == WorkClass.Upkeep ? "雜務" : "船")}，{fix.Lives:0.#} 條命";
            CrewWorkPriorities.Log.Key(LogArea.Damage, $"[CWP 電力] {load}缺電（斷線：{item.Name} {item.ConditionPercentage:0}%）→ {bot.Name} 去修（{stake}）");
            Speech.Say(bot, Talk.Report, Topic.Damage, Lines.Get("power.fix", "[load]沒電了，我去修[blocker]。", ("load", load), ("blocker", item.Name)), $"cwppowerfix{item.ID}", 60f, fresh: true);
            return new Actuation
            {
                Label = RepairLabel,
                Make = (l, m) => new AIObjectiveRepairItem(l.Bot, item, m, 1f, isPriority: true),
                Measure = l => item.ConditionPercentage,
                Done = l => item.ConditionPercentage >= 99.5f,
                Abort = l => item.Removed ? "裝置不見了" : RepairRules.Denied(l.Bot, item, quiet: true),
                OnStop = (l, o) => Repaired(fix, l),
            };
        }

        /// <summary>The repair run stopped: counted and said when the blocker is no longer broken; the item let go.</summary>
        private static void Repaired(Fix fix, BoardLease lease)
        {
            var item = fix.Blocker;
            if (!item.Removed && !DamageControl.Broken(item))
            {
                repairsFixed++;
                CrewWorkPriorities.Log.Key(LogArea.Damage, $"[CWP 電力] {item.Name} 修好了（{lease.Bot?.Name ?? "?"}；{fix.Load?.Name ?? "?"}應該有電了）");
            }
            Actuator.LetGo(lease.Bot, item);
        }

        /// <summary>Off: nothing offered.</summary>
        private static void ClearRepairs()
        {
            foreach (var fix in fixes.Values) { fix.Offered = false; }
        }
    }
}
