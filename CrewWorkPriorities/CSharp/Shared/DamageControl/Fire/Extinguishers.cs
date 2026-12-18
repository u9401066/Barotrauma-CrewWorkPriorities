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
        }

        private static Job job;
        private static readonly Dictionary<Item, double> skip = new Dictionary<Item, double>();
        private static double nextUpdate, reportAt = double.PositiveInfinity;
        private static bool wasBurning;
        private static int filled, failed;

        public static void Reset()
        {
            job = null;
            skip.Clear();
            ResetReturns();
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
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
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
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded || FireFighting.Burning) { return; }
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
        /// not recovery's board points, which are Rest-layer stakes and not an objective priority).
        /// </summary>
        private static void Start(double now)
        {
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
                var bot = PickBot(spare, bracket, priority);
                if (bot?.AIController is not HumanAIController ai) { return; }
                var manager = ai.ObjectiveManager;
                var objective = new AIObjectiveMoveItem(bot, spare, manager, null, bracket.GetComponent<ItemContainer>())
                {
                    // Both hands; the spent one comes out and is tidied away like anything else.
                    Equip = true,
                    DropIfFails = false,
                    RemoveExistingWhenNecessary = old != null,
                    RemoveExistingPredicate = i => i == old,
                    StoreRemovedItems = true
                };
                var started = new Job { Bot = bot, Objective = objective, Spare = spare, Bracket = bracket, From = spare.Container, Started = now };
                job = started;
                Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Stow, $"滅火器 {spare.Name}", priority, Cond.Peace));
                RosterSweep.Claim(bot, ErrandSource.Extinguisher, bracket.ID, $"補滅火器@{Storage.HullName(bracket.CurrentHull)}", "Extinguishers", WorkClass.Ship,
                    bracket.CurrentHull, objective, held: () => job == started, lapse: () => started.Lapsed = true);
                string what = old == null ? "補上空架子" : $"換掉剩 {has:0}% 的";
                Log.Line($"[CWP 滅火器] {bot.Name} 把 {spare.Name}（{spare.ConditionPercentage:0}%，在 {spare.Container?.Name ?? Storage.HullName(spare.CurrentHull)}）" +
                    $"拿到 {Storage.HullName(bracket.CurrentHull)} 的架子，{what}", Color.LightBlue);
                Speech.Say(bot, Talk.Chatter, Topic.Tidy, old == null ? $"{Storage.HullName(bracket.CurrentHull)}的滅火器架是空的，我去補一支。" : $"{Storage.HullName(bracket.CurrentHull)}的滅火器快沒了，我換一支。", "cwpextinguisher", 300f);
                return;
            }
        }

        private static bool Skipped(Item item, double now) => skip.TryGetValue(item, out double until) && now < until;

        /// <summary>Not in a bracket, not on anyone, and free to take.</summary>
        private static bool IsSpare(Item i, double now) =>
            !Skipped(i, now) && i.GetRootInventoryOwner() is not Character && i.Container?.HasTag(Holder) != true &&
            i.ParentInventory is not CharacterInventory && !Precious.IsPrecious(i);

        /// <summary>The nearest free bot with both hands free that can take the spare to the bracket, for work at <paramref name="priority"/>.</summary>
        private static Character PickBot(Item spare, Item bracket, float priority)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            var need = FreeNeed.Legacy(priority, FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.Rescuer, FreeFlags.MainSub | FreeFlags.BothHands,
                bracket.CurrentHull, WorkClass.Ship);
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                // 2.21: the common part through the roster; only someone with nothing better to do, and with its hands free.
                bool legacy = WorldState.IsAvailable(c) && WorldState.HasHands(c, both: true) && !Escort.HasActiveOrders(ai.ObjectiveManager) && !BuddyAid.IsHelping(c) &&
                    !SelfRescue.IsBreaching(c) && !OutsideRescue.IsRescuer(c) &&
                    !(ai.ObjectiveManager.CurrentObjective is AIObjective current && current is not AIObjectiveIdle && current.Priority >= priority);
                if (!RosterSweep.Free(c, need, "Extinguishers.PickBot", legacy)) { continue; }
                if (!Loadout.OnOwnSub(c) || c.CurrentHull == null || Casualty.IsWounded(c)) { continue; }
                if (c.HeldItems.Any(Haul.HandsOnly) || !Loadout.IsRestockSource(spare, c) || !spare.IsInteractable(c) || !bracket.IsInteractable(c)) { continue; }
                if (spare.Container != null && !spare.Container.HasAccess(c)) { continue; }
                float d = Vector2.Distance(c.WorldPosition, spare.WorldPosition);
                if (d >= bestDistance) { continue; }
                best = c;
                bestDistance = d;
            }
            return best;
        }

        private static void Follow(double now)
        {
            if (job == null) { return; }
            if (!job.Spare.Removed && job.Spare.Container == job.Bracket)
            {
                filled++;
                Log.Line($"[CWP 滅火器] {job.Bot.Name} 放好了（{Storage.HullName(job.Bracket.CurrentHull)}）", Color.LightGreen);
                job = null;
                return;
            }
            var manager = (job.Bot.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && !job.Objective.Abandon && !job.Objective.IsCompleted && manager.Objectives.Contains(job.Objective);
            if (running && now - job.Started < Timeout && !job.Spare.Removed && !job.Bracket.Removed && !job.Lapsed) { return; }
            if (running) { job.Objective.Abandon = true; }
            failed++;
            bool taken = job.Spare.Removed || (job.Spare.GetRootInventoryOwner() != job.Bot && (job.Spare.Container != job.From || job.Spare.GetRootInventoryOwner() is Character));
            double wait = taken ? TakenCooldown : FailCooldown;
            skip[job.Bracket] = skip[job.Spare] = now + wait;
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
        private static readonly List<Item> watched = new List<Item>();
        /// <summary>2.22.5 (K4): each bracket's last look.</summary>
        private static readonly Dictionary<Item, BracketWatch> bracketWatch = new Dictionary<Item, BracketWatch>();
        /// <summary>2.22.5 (K4): the fire rooms recovery asked about (<see cref="Returns"/>) and when.</summary>
        private static readonly Dictionary<Hull, double> fireRooms = new Dictionary<Hull, double>();
        /// <summary>2.22.5 (K4): when the bracket list is due again.</summary>
        private static double watchedUntil;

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
            if (fireHull != null) { fireRooms[fireHull] = Timing.TotalTime; }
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
