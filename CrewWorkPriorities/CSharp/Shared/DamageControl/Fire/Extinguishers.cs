using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 滅火器整備 (extinguisher upkeep). Extinguishers can't be refilled, and nobody looks at the brackets: after a fire a
    /// bracket stays empty (or gets the nearly spent one back by tidying) until the next fire finds it that way. In
    /// peace, one at a time, an idle bot brings a fuller extinguisher from a cabinet or the floor to an empty bracket,
    /// and swaps one below half for it. What's missing is reported after a fire and by the safety check before leaving.
    /// </summary>
    internal static partial class Extinguishers
    {
        internal static Module Register() => new Module("滅火器整備")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Extinguishers", Settings.Load) }
        };

        /// <summary>&lt;Extinguishers&gt;: keep the brackets filled.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>One in a bracket below this (%) is swapped for a fuller one; this much also makes one usable.</summary>
            public static float SwapBelow = 50f;
            public static float Priority = 20f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                SwapBelow = r.Float("swapbelow", 50f, 5f, 95f);
                Priority = r.Priority("priority", 20f);
            }
        }

        private static readonly Identifier Holder = "extinguisherholder".ToIdentifier();
        private const double UpdateInterval = 3.0;
        /// <summary>A swap has to be worth the walk: this much more (%).</summary>
        private const float MinGain = 25f;
        private const double Timeout = 90.0;
        private const double FailCooldown = 120.0;
        /// <summary>Someone else took the spare (tidying it away, say): the bracket gets another one soon.</summary>
        private const double TakenCooldown = 10.0;
        /// <summary>After a fire: the crew puts its own extinguishers back first, then what's short is reported.</summary>
        private const double ReportDelay = 60.0;

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveMoveItem Objective;
            public Item Spare, Bracket, From;
            public double Started;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): given up like a timed-out one.</summary>
            public bool Lapsed;
            /// <summary>2.22.7 (K4, jobswave2): the board lease it carries out (null: the old pick and its errand claim).</summary>
            public BoardLease Lease;
        }

        private static ref Job job => ref Mine.job;
        private static Dictionary<Item, double> skip => Mine.skip;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref double reportAt => ref Mine.reportAt;
        private static ref bool wasBurning => ref Mine.wasBurning;
        private static ref int filled => ref Mine.filled;
        private static ref int failed => ref Mine.failed;

        public static void Reset()
        {
            job = null;
            skip.Clear();
            ResetReturns();
            ResetBoard();
            ResetFetch();
            nextUpdate = 0;
            reportAt = double.PositiveInfinity;
            wasBurning = false;
            filled = failed = 0;
        }

        private static IEnumerable<Item> Brackets() =>
            Item.ItemList.Where(i => !i.Removed && i.HasTag(Holder) && WorldState.IsCrewSub(i.Submarine) && i.GetComponent<ItemContainer>()?.Inventory != null);

        private static Item In(Item bracket) =>
            bracket.GetComponent<ItemContainer>().Inventory.AllItems.Where(i => i.HasTag(Tags.FireExtinguisher)).OrderByDescending(i => i.ConditionPercentage).FirstOrDefault();

        /// <summary>Every extinguisher of ours aboard, in a bracket, a cabinet, on the floor or on a crewmate.</summary>
        internal static IEnumerable<Item> Aboard() =>
            Item.ItemList.Where(i => !i.Removed && i.HasTag(Tags.FireExtinguisher) && !i.Illegitimate &&
                WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine));

        /// <summary>Extinguishers with something in them: no point in sending more hands to a fire.</summary>
        internal static int Working() => Aboard().Count(i => i.ConditionPercentage > 5f);

        /// <summary>
        /// Every extinguisher of ours at home (2.20.6): the sub's, and our station's while it is joined (a fire at home is
        /// fought with what is at hand there). For the fire team and the spray model only; the brackets, the spares and the
        /// shortage report stay the sub's (<see cref="Aboard"/>: what sails).
        /// </summary>
        internal static IEnumerable<Item> AtHome() =>
            Item.ItemList.Where(i => !i.Removed && i.HasTag(Tags.FireExtinguisher) && !i.Illegitimate &&
                HomeScope.IsHome(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine));

        /// <summary><see cref="Working"/> at home: how many hands a fire at home can use.</summary>
        internal static int WorkingAtHome() => AtHome().Count(i => i.ConditionPercentage > 5f);

        /// <summary>What the brackets are short of (null: every one has a good extinguisher, or there are none).</summary>
        internal static string Shortage()
        {
            var brackets = Brackets().ToList();
            if (brackets.Count == 0) { return null; }
            var all = Aboard().ToList();
            int good = all.Count(i => i.ConditionPercentage >= Settings.SwapBelow);
            int low = all.Count - good;
            if (good >= brackets.Count) { return null; }
            int empty = brackets.Count(b => In(b) == null);
            return $"滅火器不夠：架子 {brackets.Count} 個（空的 {empty} 個），能用的只有 {good} 支" +
                $"{(low > 0 ? $"，另外 {low} 支不到 {Settings.SwapBelow:0}%" : "")}，還缺 {brackets.Count - good} 支（前哨站買，或用製造機做：鋁 1、鈉 2）";
        }

        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpdate, now, UpdateInterval)) { return; }
            // 2.22.5 (K4, <IncidentFixes recovery>): which brackets lost their extinguisher when (recovery's Extinguishers item),
            // even with the bracket upkeep itself off.
            WatchBrackets(now);
            if (!Settings.Enabled) { return; }
            if (FireFighting.Active) { wasBurning = true; }
            else if (wasBurning)
            {
                wasBurning = false;
                reportAt = now + ReportDelay;
            }
            Follow(now);
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded || FireFighting.Burning)
            {
                due.Live = false;
                return;
            }
            if (now >= reportAt && job == null)
            {
                reportAt = double.PositiveInfinity;
                string shortage = Shortage();
                Log.Line($"[CWP 滅火器] 火滅後檢查：{shortage ?? "每個架子都有能用的滅火器"}", shortage == null ? Color.LightGreen : Color.Orange);
                if (shortage != null) { Speech.Say(Speech.Anyone(), Talk.Report, Topic.Damage, $"{shortage}。", "cwpextinguishers", 600f, crew: true); }
            }
            if (job == null) { Start(now); }
        }

        /// <summary>
        /// The emptiest bracket a fuller spare can be brought to. 2.22.5 (K4, R8, recovery on): while a fire's checklist
        /// waits for its extinguishers, the brackets in the fire's own room come first (a full or unservable one there is
        /// passed over for the others); the job ranks one rank step higher (2.22.5 recheck 2, r2b-3: &lt;step&gt;,
        /// not recovery's board points, which are Rest-layer stakes and not an objective priority). 2.22.7 (K4): with the
        /// board's wave-2 jobs on the pair is offered (Extinguishers.Board.cs) instead of a bot picked here.
        /// </summary>
        private static void Start(double now)
        {
            due.Live = false;
            float lift = RecoveryBook.Points(RecoveryItemKind.Extinguishers) > 0f ? Config.Step : 0f;
            float priority = Math.Min(Settings.Priority + lift, Config.TopPriority);
            foreach (var bracket in Brackets().Where(b => !Skipped(b, now)).OrderBy(b => FireFirst(b, now) ? 0 : 1).ThenBy(b => In(b)?.ConditionPercentage ?? -1f))
            {
                var old = In(bracket);
                float has = old?.ConditionPercentage ?? -1f;
                bool first = FireFirst(bracket, now);
                // Sorted: the rest are fuller still (a fire room's bracket only says so of the fire rooms).
                if (has >= Settings.SwapBelow)
                {
                    if (first) { continue; }
                    return;
                }
                var spare = Aboard().Where(i => i != old && i.ConditionPercentage >= Settings.SwapBelow && i.ConditionPercentage >= has + MinGain && IsSpare(i, now) &&
                        HomeScope.MayStore(i, bracket))
                    .OrderByDescending(i => i.ConditionPercentage).ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, bracket.WorldPosition)).FirstOrDefault();
                // None for the emptiest one: none for the others either.
                if (spare == null)
                {
                    if (first) { continue; }
                    return;
                }
                if (ChoreBoard.On)
                {
                    Offer(bracket, old, has, spare, priority, now);
                    return;
                }
                // 2.22.9 recheck 2 (r2a-2): the old pick only with jobswave2 itself off (board off or isolated: vanilla).
                if (!ChoreBoard.OldPick) { return; }
                var bot = PickBot(spare, bracket, priority);
                if (bot?.AIController is not HumanAIController) { return; }
                Begin(bot, bracket, old, has, spare, priority, now, null);
                ChoreBoard.Ran(job != null);
                return;
            }
        }

        /// <summary>
        /// The swap under way: put in (counted), or over (failed, too long, the spare taken; 2.22.7: or its board lease
        /// <paramref name="ended"/>): the bracket and the spare wait (<see cref="FailCooldown"/>, or <see cref="TakenCooldown"/>
        /// when someone else took the spare), and a live board lease is let go.
        /// </summary>
        private static void Follow(double now, bool ended = false)
        {
            if (job == null) { return; }
            if (!job.Spare.Removed && job.Spare.Container == job.Bracket)
            {
                filled++;
                Log.Line($"[CWP 滅火器] {job.Bot.Name} 放好了（{Storage.HullName(job.Bracket.CurrentHull)}）", Color.LightGreen);
                LetGo(job, "放好了");
                job = null;
                return;
            }
            var manager = (job.Bot.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && !job.Objective.Abandon && !job.Objective.IsCompleted && manager.Objectives.Contains(job.Objective);
            if (running && !ended && now - job.Started < Timeout && !job.Spare.Removed && !job.Bracket.Removed && !job.Lapsed) { return; }
            if (running) { job.Objective.Abandon = true; }
            LetGo(job, "沒放成");
            failed++;
            bool taken = job.Spare.Removed || (job.Spare.GetRootInventoryOwner() != job.Bot && (job.Spare.Container != job.From || job.Spare.GetRootInventoryOwner() is Character));
            double wait = taken ? TakenCooldown : FailCooldown;
            skip[job.Spare] = now + wait;
            // 2.22.8 (K1, W5): with the board's wave-2 jobs the bracket's wait is this bot's failure memory on its job key (the
            // board offers the bracket to the others meanwhile); the old pick keeps the bracket's own wait. Same seconds.
            if (ChoreBoard.On)
            {
                FailMemory.Note(job.Bot, new WorkKey(WorkKind.Job, job.Bracket.ID, (int)ErrandSource.Extinguisher), taken ? EndCause.Taken : EndCause.Failed, now,
                    taken ? "那支被別人拿走了" : "沒放成", (float)wait);
            }
            else { skip[job.Bracket] = now + wait; }
            Log.Line($"[CWP 滅火器] {job.Bot.Name} 沒放成（{Storage.HullName(job.Bracket.CurrentHull)}{(taken ? "，那支被別人拿走了" : job.Lapsed ? "，一直在做別的，租約逾時" : "")}）→ {wait:0} 秒後再看", Color.Orange);
            job = null;
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "滅火器：關閉"; }
            var brackets = Brackets().ToList();
            return $"滅火器：架子 {brackets.Count} 個、空 {brackets.Count(b => In(b) == null)} 個、低於 {Settings.SwapBelow:0}% {brackets.Count(b => In(b) is Item i && i.ConditionPercentage < Settings.SwapBelow)} 個" +
                $"，船上能用的 {Working()} 支｜補好 {filled} 次、沒補成 {failed} 次{(job == null ? "" : $"｜{job.Bot.Name} 正在補")}";
        }

        /// <summary>2.22.5 (K4): what one bracket held at the last look, and when its extinguisher was last seen gone.</summary>
        private sealed class BracketWatch
        {
            /// <summary>An extinguisher was in it at the last look.</summary>
            public bool Held;
            /// <summary>When it was last seen emptied (−∞: never this round).</summary>
            public double TakenAt = double.NegativeInfinity;
            /// <summary>2.22.5 review (experience-3): the extinguisher last seen in it (null: none seen yet).</summary>
            public Item Last;
        }

        /// <summary>2.22.5 (K4): the brackets are listed again this often (the item list is long; brackets rarely change).</summary>
        private const double BracketRefresh = 30.0;
        /// <summary>2.22.5 (K4): a fire room recovery asked about within this long still has its brackets first (R8).</summary>
        private const double FireAskKeep = 10.0;
        /// <summary>2.22.5 (K4): the brackets of our subs (refreshed every <see cref="BracketRefresh"/> s while recovery is on).</summary>
        private static List<Item> watched => Mine.watched;
        /// <summary>2.22.5 (K4): each bracket's last look.</summary>
        private static Dictionary<Item, BracketWatch> bracketWatch => Mine.bracketWatch;
        /// <summary>2.22.5 (K4): the fire rooms recovery asked about (<see cref="Returns"/>) and when.</summary>
        private static Dictionary<Hull, double> fireRooms => Mine.fireRooms;
        /// <summary>2.22.5 (K4): when the bracket list is due again.</summary>
        private static ref double watchedUntil => ref Mine.watchedUntil;

        /// <summary>2.22.5 (K4): forgets the brackets' looks and the fire rooms.</summary>
        private static void ResetReturns()
        {
            watched.Clear();
            bracketWatch.Clear();
            fireRooms.Clear();
            watchedUntil = 0;
        }

        /// <summary>
        /// 2.22.5 (K4): every 3 s while &lt;IncidentFixes recovery&gt; is on, each bracket: holding an extinguisher or not, and
        /// when it was last seen emptied. Off: nothing is kept. No allocation but the list's refresh every 30 s.
        /// </summary>
        private static void WatchBrackets(double now)
        {
            if (!Fixes.IncidentRecovery.On)
            {
                if (bracketWatch.Count > 0 || watched.Count > 0) { ResetReturns(); }
                return;
            }
            if (now >= watchedUntil)
            {
                watchedUntil = now + BracketRefresh;
                watched.Clear();
                watched.AddRange(Brackets());
            }
            foreach (var bracket in watched)
            {
                if (bracket.Removed) { continue; }
                var item = HeldIn(bracket);
                bool held = item != null;
                if (!bracketWatch.TryGetValue(bracket, out var w))
                {
                    bracketWatch[bracket] = new BracketWatch { Held = held, Last = item };
                    continue;
                }
                if (w.Held && !held) { w.TakenAt = now; }
                w.Held = held;
                if (held) { w.Last = item; }
            }
        }

        /// <summary>2.22.5 (K4): the extinguisher in the bracket (any condition: the crew put theirs back; the swap tops it up later); null: none.</summary>
        private static Item HeldIn(Item bracket)
        {
            var inventory = bracket.GetComponent<ItemContainer>()?.Inventory;
            if (inventory == null) { return null; }
            foreach (var item in inventory.AllItems)
            {
                if (item != null && item.HasTag(Tags.FireExtinguisher)) { return item; }
            }
            return null;
        }

        /// <summary>
        /// 2.22.5 review (experience-3): the bracket's last extinguisher is in a living player's inventory. The crew can't put
        /// it back (the swap never takes from a character), so recovery counts it as back, as the Suits item never counts a
        /// player's suit. APPROX A40: the extinguisher last seen in the bracket (sampled every 3 s) stands for the one taken.
        /// </summary>
        private static bool PlayerKeeps(Item item) =>
            item != null && !item.Removed && item.GetRootInventoryOwner() is Character c && c.IsPlayer && !c.IsDead && !c.Removed;

        /// <summary>2.22.5 (K4, R8): the bracket is in a fire room whose checklist still waits for extinguishers (asked lately).</summary>
        private static bool FireFirst(Item bracket, double now) =>
            fireRooms.Count > 0 && bracket.CurrentHull is Hull hull && fireRooms.TryGetValue(hull, out double at) && now - at <= FireAskKeep &&
            RecoveryBook.Pending(RecoveryItemKind.Extinguishers, hull.ID);

        /// <summary>
        /// 2.22.5 (K4, SPEC-2.22.5 §3.2 R8): of the brackets on the fire's sub, those emptied since <paramref name="since"/>
        /// (the fire's Detected time; sampled every 3 s, APPROX: a bracket emptied and refilled between two looks isn't seen)
        /// and how many of them hold one again, or whose extinguisher a player keeps (2.22.5 review, experience-3; recovery's
        /// Extinguishers item: Done when Returned equals Taken). Asking
        /// also puts the fire room's brackets first for the peace job (R8). Recovery off: (0, 0).
        /// </summary>
        internal static (int Returned, int Taken) Returns(Hull fireHull, double since)
        {
            if (!Fixes.IncidentRecovery.On) { return (0, 0); }
            if (fireHull != null) { fireRooms[fireHull] = GameClock.Now; }
            int returned = 0, taken = 0;
            foreach (var pair in bracketWatch)
            {
                var bracket = pair.Key;
                if (bracket.Removed || pair.Value.TakenAt < since || (fireHull != null && bracket.Submarine != fireHull.Submarine)) { continue; }
                taken++;
                if (pair.Value.Held || PlayerKeeps(pair.Value.Last)) { returned++; }
            }
            return (returned, taken);
        }
    }
}
