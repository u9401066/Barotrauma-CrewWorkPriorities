using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 隨手充電換氣 (swap spent cells and tanks). Gear runs down and nobody notices until it's needed: a diving suit
    /// put back in its locker with the tank empty, a scooter with a dead battery, a flashlight or stun baton nearly out,
    /// a plasma cutter on its last oxygen. Vanilla only swaps the tank a bot is breathing from. In peace an idle managed
    /// bot takes one such item at a time for the whole crew (its own carried gear first): it gets a full tank or charged
    /// cell that fits (from a tank shelf / charging dock first, which leaves room there for the spent one), swaps it in
    /// where the gear lies and takes the spent one to a shelf or dock to be topped up (no shelf with room: it keeps it
    /// and tidying puts it there later). Spent tanks and cells lying loose in cabinets go to the shelves through zoned
    /// storage's reshelving; this is the gear holding them.
    /// A powered item carried with its battery slot empty gets a charged cell too (2.20.0: nothing used to notice an empty
    /// slot, the swap needed an old cell to take out). A caregiver's health scanner (<see cref="HealthScanner"/>) is swapped
    /// by the medic itself unless a crewmate is already bringing the cell (Teamwork, for at most
    /// <see cref="HealthScanner.Settings.Wait"/> seconds), below blood typing and the blood bank
    /// (<see cref="HealthScanner.Settings.Priority"/>), and only in peace. 2.21.1: the spare scanners at home come before
    /// the crew-wide scan (<see cref="HealthScanner.NextSpare"/>: an empty slot too, on the floor too), a scanner's cell is
    /// swapped below <see cref="HealthScanner.Settings.Below"/>, an empty slot takes the fullest cell there is when none is
    /// charged (<see cref="ScannerMin"/>), and no cell at all is said (<see cref="HealthScanner.NoCell"/>), not skipped silently.
    /// </summary>
    internal static partial class Recharge
    {
        internal static Module Register() => new Module("隨手充電換氣") { Tick = (m, c) => Update(), Reset = Reset, Sections = new[] { new SettingsSection("Recharge", Settings.Load) } };

        /// <summary>&lt;Recharge&gt;: swap spent tanks/cells in gear that's stored or carried.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Priority = 22f;
            /// <summary>Gear whose tank or cell is below this (%) gets a fresh one.</summary>
            public static float Below = 60f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 22f);
                Below = r.Float("below", 60f, 1f, 95f);
            }
        }

        /// <summary>What goes in counts as fresh from this (%).</summary>
        internal const float FreshCondition = 90f;
        /// <summary>
        /// A medic's own medical gear outside peace (a fight, monsters around): above manning a gun, below first aid. A
        /// defibrillator with a dead cell is no defibrillator: the medic carried one at 0% for ten minutes of fighting
        /// while a passenger went into cardiac arrest.
        /// </summary>
        private const float MedicalPriority = 55f;
        private static readonly Identifier MedicalTag = "medical".ToIdentifier();
        private const double ScanInterval = 20.0;
        private const double JobTimeout = 180.0;
        /// <summary>After the swap, the walk with the spent one to a shelf gets this much longer before it is taken off (2.20.7).</summary>
        private const double ReturnTimeout = 180.0;
        private const double SkipTime = 1200.0;

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveSwap Objective;
            public Item Gear;
            public double Started;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): taken off like a called-away one.</summary>
            public bool Lapsed;
            /// <summary>2.22.7 (K4, jobswave2): the board lease it carries out (null: the old pick and its errand claim).</summary>
            public BoardLease Lease;
        }

        private static ref Job job => ref Mine.job;
        private static ref double nextScan => ref Mine.nextScan;
        private static Dictionary<Item, double> skip => Mine.skip;
        private static ref int swapped => ref Mine.swapped;
        private static ref int failed => ref Mine.failed;
        /// <summary>2.21.1 (P2): the stored-gear search's and the fresh-cell search's parts of whatever slot runs them (cwp_perf).</summary>
        private static readonly Perf.Slot PStored = Perf.Part("補貨：找要換電池的裝備（掃描）"), PFresh = Perf.Part("補貨：找充飽的電池（掃描）");

        public static void Reset()
        {
            job = null;
            nextScan = 0;
            skip.Clear();
            swapped = failed = 0;
            ResetBoard();
            // 2.21.1 (E-06; contentcache retired 2.22.9, always on): which cell a prefab takes is read again from the loaded content each round.
            cellIndex.Clear();
        }

        /// <summary>
        /// The spent tank or cell inside portable gear (not a bag, a cabinet or a shelf): the gear uses what it holds.
        /// A suit with a refilling locker around it is left to the locker.
        /// </summary>
        internal static Item SpentIn(Item gear, out bool battery)
        {
            battery = false;
            if (gear == null || gear.Removed || gear.GetComponent<Pickable>() == null || gear.HasTag(MobileContainer)) { return null; }
            var container = gear.GetComponent<ItemContainer>();
            if (container?.Inventory == null || Storage.IsStorage(gear)) { return null; }
            // A scanner's cell has its own threshold (2.21.1, <Scanner below>): a player scans a cell down in minutes.
            float below = HealthScanner.IsScanner(gear) ? HealthScanner.Settings.Below : Settings.Below;
            foreach (var item in container.Inventory.AllItems)
            {
                if (!Storage.IsRefillable(item, out battery) || item.ConditionPercentage >= below) { continue; }
                if (Storage.IsRefiller(gear, battery) || Storage.IsRefiller(gear.RootContainer, battery)) { return null; }
                // 1.15's diving suit locker tops up the suit's tank itself (a Vent fed by the oxygen generator, powered),
                // also on older subs whose saved locker lacks the refiller tag; 2.20.7: only one that really does (a locker
                // with no power or no oxygen flowing gets its suit's tank swapped like any other).
                var root = gear.RootContainer;
                if (!battery && root?.GetComponent<Vent>() is Vent vent && (Storage.RefillerWorks(root) || (!Storage.IsRefillerKind(root, false) && Storage.FlowSeenAt(vent)))) { return null; }
                return item;
            }
            return null;
        }

        /// <summary>
        /// Portable gear that runs on a battery (a powered part or a scanner) with no battery cell in it and room for one:
        /// a fresh cell goes in, with nothing to take out.
        /// </summary>
        internal static bool EmptyCellSlot(Item gear)
        {
            if (gear == null || gear.Removed) { return false; }
            var cells = CellContainer(gear);
            return WantsCell(gear.GetComponent<Pickable>() != null && !gear.HasTag(MobileContainer) && !Storage.IsStorage(gear),
                gear.GetComponent<Powered>() != null || HealthScanner.IsScanner(gear), cells != null, HealthScanner.Battery(gear) != null,
                cells != null && cells.Inventory.AllItems.Count() < cells.Capacity);
        }

        /// <summary>The rule of <see cref="EmptyCellSlot"/> (pure): portable, runs on power, takes a cell, has none, and has room.</summary>
        internal static bool WantsCell(bool portable, bool powered, bool takesCell, bool hasCell, bool room) => portable && powered && takesCell && !hasCell && room;

        /// <summary>The container of the gear that takes a battery cell (null: none).</summary>
        internal static ItemContainer CellContainer(Item gear)
        {
            if (gear == null) { return null; }
            // Which of its containers takes a cell depends on the kind of item only: worked out once per kind (2.20.3: it
            // went through every item prefab of every mod for every container a bot carried, on each of its scans; with
            // nine bots that was three quarters of what CWP took of the server's time).
            if (!cellIndex.TryGetValue(gear.Prefab, out int index))
            {
                batteryPrefabs ??= ItemPrefab.Prefabs.Where(p => p.Tags.Contains(MobileBattery)).ToList();
                index = -1;
                int i = 0;
                foreach (var c in gear.GetComponents<ItemContainer>())
                {
                    if (batteryPrefabs.Any(p => c.CanBeContained(p))) { index = i; break; }
                    i++;
                }
                cellIndex[gear.Prefab] = index;
            }
            return index < 0 ? null : gear.GetComponents<ItemContainer>().ElementAtOrDefault(index);
        }

        /// <summary>A bag or a toolbelt (asked of every item in the world by the stored gear's scan: made once).</summary>
        private static readonly Identifier MobileContainer = "mobilecontainer".ToIdentifier();
        private static readonly Identifier MobileBattery = "mobilebattery".ToIdentifier();
        private static List<ItemPrefab> batteryPrefabs;
        private static Dictionary<ItemPrefab, int> cellIndex => Mine.cellIndex;

        /// <summary>
        /// A fresh one of the same kind that this gear takes: from the gear's own place (the sub's gear and what the bot
        /// carries from our sub, our station's gear from the station's, 2.20.6; never across), not in someone else's hands
        /// or in other gear. Fresh from <paramref name="min"/> % (<see cref="FreshCondition"/>; less for a scanner's empty
        /// slot when nothing is charged, <see cref="ScannerMin"/>).
        /// </summary>
        internal static bool IsFreshFor(Item candidate, ItemContainer gear, bool battery, Character character, float min = FreshCondition)
        {
            if (candidate == null || candidate.Removed || candidate.ConditionPercentage < min) { return false; }
            if (!Storage.IsRefillable(candidate, out bool kind) || kind != battery || !gear.CanBeContained(candidate)) { return false; }
            if (GearPlace(gear.Item) == HomePlace.Station
                ? !Loadout.IsRestockSource(candidate, character, DrawNeed.Normal, HomePlace.Station, 0, 0, true)
                : !Loadout.IsRestockSource(candidate, character)) { return false; }
            // Not one that is in use in other gear (a suit's tank, a lamp's cell): loose, on a shelf/dock, in a cabinet or a bag.
            // Any shelf or dock of its kind, working or not: a full cell in a dock with no power (a blackout) is still full.
            var holder = candidate.Container;
            if (!(holder == null || Storage.IsStorageLike(holder) || Storage.IsRefillerKind(holder, battery) || holder.HasTag(MobileContainer))) { return false; }
            // 2.22.7 review (jobs-6): never one a player has, has open or just put down (TakeGate), unless the bot carries it already.
            return candidate.GetRootInventoryOwner() == character || TakeGate.Judge(candidate) == PlayerFirstVerdict.Free;
        }

        /// <summary>
        /// What counts as fresh for a scanner's cell (2.21.1): <see cref="FreshCondition"/> while there is such a cell; else,
        /// for an empty slot, the fullest down to &lt;Recharge below&gt; (a half cell scans; an empty slot doesn't), for a
        /// low cell one 20 points fuller and at least &lt;Scanner below&gt;. NaN: none aboard at all.
        /// </summary>
        internal static float ScannerMin(ItemContainer cells, Item spent, Character character)
        {
            if (cells == null) { return float.NaN; }
            if (Item.ItemList.Any(i => IsFreshFor(i, cells, true, character))) { return FreshCondition; }
            float floor = spent == null ? Settings.Below : Math.Max(HealthScanner.Settings.Below, spent.ConditionPercentage + 20f);
            return floor < FreshCondition && Item.ItemList.Any(i => i != spent && IsFreshFor(i, cells, true, character, floor)) ? floor : float.NaN;
        }

        /// <summary>A swap is under way on this gear (2.21.1: the scanner upkeep leaves it alone then).</summary>
        internal static bool Working(Item gear) => gear != null && job?.Gear == gear;

        /// <summary>This gear failed lately and waits (<see cref="SkipTime"/>).</summary>
        internal static bool Skipped(Item gear, double now) => gear != null && skip.TryGetValue(gear, out double until) && now < until;

        /// <summary>
        /// The bot may swap in this gear lying at <paramref name="root"/> (its cabinet, crate, or itself on the floor): its
        /// side of the dock, the home gate for upkeep there, access and reach.
        /// </summary>
        internal static bool MayServe(Character character, Item gear, Item root)
        {
            if (root == null || !HomeScope.IsHome(root.Submarine) || !OnSideOf(gear, character)) { return false; }
            if (HomeScope.WhyNotAt(character, root.Submarine, HomeWork.Upkeep, false, quiet: true) != null) { return false; }
            return root.HasAccess(character) && root.IsInteractable(character) && gear.IsInteractable(character);
        }

        /// <summary>Whose gear it is (checked by cwp:selftest): our station's stays the station's, anything else is the crew's (the sub's).</summary>
        internal static HomePlace GearPlace(HomePlace origin) => origin == HomePlace.Station ? HomePlace.Station : HomePlace.Sub;

        /// <summary>Whose this gear is, by its origin (the sub's while there is no own station).</summary>
        private static HomePlace GearPlace(Item gear) => HomeScope.Station == null || gear == null ? HomePlace.Sub : GearPlace(HomeScope.Origin(gear, quiet: true));

        /// <summary>
        /// The bot stands where it can find a fresh one for this gear (vanilla's search only looks on its side of the
        /// docking hatch): on the sub for the crew's gear, in our station for the station's.
        /// </summary>
        private static bool OnSideOf(Item gear, Character character) =>
            HomeScope.Station == null || GearPlace(gear) == (Loadout.OnOwnSub(character) ? HomePlace.Sub : HomeScope.PlaceOf(character.Submarine));

        /// <summary>Once per second: the swap under way finished, failed or timed out.</summary>
        internal static void Update()
        {
            if (job == null) { return; }
            double now = GameClock.Now;
            var current = job;
            var manager = (current.Bot?.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && manager.Objectives.Contains(current.Objective) && !current.Objective.Abandon && current.Bot.IsBot && WorldState.IsAvailable(current.Bot);
            // 2.20.7: swapped and still walking to the shelf with the spent one is no stuck job (it was taken off at 180 s and
            // the spent one stayed in the pocket).
            double limit = current.Objective.Swapped && !current.Objective.IsCompleted ? JobTimeout + ReturnTimeout : JobTimeout;
            if (running && now - current.Started < limit && !current.Lapsed) { return; }
            Finish(current, manager, running, limit, now);
        }

        /// <summary>
        /// The swap under way is over (done, failed, timed out, called away; 2.22.7: or its board lease ended): out of the bot's
        /// list, a board lease let go, counted, the spent one handed to the empties if it is still on the bot, and the gear
        /// waits a minute (called away) or twenty (failed).
        /// </summary>
        private static void Finish(Job current, AIObjectiveManager manager, bool running, double limit, double now)
        {
            // Always out of the bot's list: one knocked out (or taken over) would otherwise resume it later, untracked.
            if (manager != null && manager.Objectives.Contains(current.Objective))
            {
                bool lapsed = running && current.Lapsed && now - current.Started < limit;
                Executor.Trips.Drop(manager, current.Objective, lapsed ? TripEnd.Preempted : running ? TripEnd.TimedOut : TripEnd.Removed, lapsed ? "換電池換氧氣：一直在做別的，租約逾時" : "換電池換氧氣做太久或被叫走");
            }
            job = null;
            // 2.22.7: a board grant is let go (no longer the job, so its Ended finds nothing); a lease that ended already is not live.
            if (current.Lease != null && current.Lease.Live) { Leases.Release(current.Lease, LeaseEnd.Released, "換電池換氧氣結束"); }
            if (current.Objective.Swapped)
            {
                swapped++;
                // The spent one still on the bot (called away, no shelf reached): the empties take it over, never kept silently.
                var spent = current.Objective.Spent;
                if (spent != null && !spent.Removed && spent.GetRootInventoryOwner() == current.Bot && !current.Objective.Returned)
                {
                    bool taken = Empties.Stow(current.Bot, spent);
                    Log.Line($"[CWP 充電] {current.Bot.Name}：換下的 {spent.Name}（{spent.ConditionPercentage:0}%）還沒放上架子 → {(taken ? "交給回收" : "先帶在身上（之後收）")}", Color.LightBlue);
                }
                return;
            }
            // Called away (a fight, a crisis) or the gear taken by someone (2.21.1) isn't a failure: tried again soon.
            if (current.Objective.Failure == null)
            {
                skip[current.Gear] = now + 60.0;
                return;
            }
            failed++;
            skip[current.Gear] = now + SkipTime;
            Log.Line($"[CWP 充電] {current.Bot?.Name}：{current.Gear.Name} 沒換成（{current.Objective.Failure}）→ 20 分鐘內不再試", Color.Orange);
        }

        public static string Summary() => !Settings.Enabled ? "隨手充電換氣：關閉" :
            $"隨手充電換氣：換了 {swapped} 次、沒換成 {failed} 次{(job != null ? $"｜進行中：{job.Bot?.Name} → {job.Gear.Name}" : "")}";
    }
}
