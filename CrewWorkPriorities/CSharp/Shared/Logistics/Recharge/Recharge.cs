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
    internal static class Recharge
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
            public AIObjectiveSwapCharge Objective;
            public Item Gear;
            public double Started;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): taken off like a called-away one.</summary>
            public bool Lapsed;
        }

        private static Job job;
        private static double nextScan;
        private static readonly Dictionary<Item, double> skip = new Dictionary<Item, double>();
        private static int swapped, failed;
        /// <summary>2.21.1 (P2): the stored-gear search's and the fresh-cell search's parts of whatever slot runs them (cwp_perf).</summary>
        private static readonly Perf.Slot PStored = Perf.Part("補貨：找要換電池的裝備（掃描）"), PFresh = Perf.Part("補貨：找充飽的電池（掃描）");

        public static void Reset()
        {
            job = null;
            nextScan = 0;
            skip.Clear();
            swapped = failed = 0;
            // 2.21.1 (E-06, <StationFixes contentcache>): which cell a prefab takes is read again from the loaded content each round.
            if (Fixes.ContentCache.On) { cellIndex.Clear(); }
        }

        /// <summary>
        /// The spent tank or cell inside portable gear (not a bag, a cabinet or a shelf): the gear uses what it holds.
        /// A suit with a refilling locker around it is left to the locker.
        /// </summary>
        internal static Item SpentIn(Item gear, out bool battery)
        {
            battery = false;
            if (gear == null || gear.Removed || gear.GetComponent<Pickable>() == null || gear.HasTag("mobilecontainer".ToIdentifier())) { return null; }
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
            return WantsCell(gear.GetComponent<Pickable>() != null && !gear.HasTag("mobilecontainer".ToIdentifier()) && !Storage.IsStorage(gear),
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

        private static readonly Identifier MobileBattery = "mobilebattery".ToIdentifier();
        private static List<ItemPrefab> batteryPrefabs;
        private static readonly Dictionary<ItemPrefab, int> cellIndex = new Dictionary<ItemPrefab, int>();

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
            return holder == null || Storage.IsStorageLike(holder) || Storage.IsRefillerKind(holder, battery) || holder.HasTag("mobilecontainer".ToIdentifier());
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

        /// <summary>
        /// From the restock pass, after tidying: one swap at <see cref="Settings.Priority"/> (above tidying, below every
        /// task in <paramref name="above"/>), only in peace, one job crew-wide.
        /// </summary>
        internal static bool TryStart(AIObjectiveManager manager, Character character, float above, double now)
        {
            if (!Settings.Enabled || !Config.Enabled || job != null || WorldState.Boarded) { return false; }
            // Outside peace only a medic's own medical gear.
            bool peace = WorldState.Holds(Cond.Peace) && !DamageControl.Active;
            if (!peace && !character.IsMedic) { return false; }
            float priority = peace ? Settings.Priority : Math.Max(Settings.Priority, MedicalPriority);
            // A scanner's cell ranks below blood typing and the blood bank (HealthScanner), and only in peace.
            float scannerPriority = Math.Min(Settings.Priority, HealthScanner.Settings.Priority);
            if (Math.Min(priority, scannerPriority) <= above) { return false; }
            var current = manager.CurrentObjective;
            // 2.21: the common part through the roster.
            bool legacy = WorldState.IsAvailable(character) && !(current != null && current is not AIObjectiveIdle && current.Priority >= priority);
            if (!RosterSweep.Free(character, FreeNeed.Legacy(priority, FreeClaims.None, FreeFlags.MainSub | FreeFlags.AllowOrdered), "Recharge.TryStart", legacy)) { return false; }
            if (!WorldState.HasHands(character, both: false) || character.CurrentHull == null || !Loadout.AtHome(character)) { return false; }
            if (character.Inventory is not CharacterInventory inv || DivingGear.OrderKeepsGear(manager)) { return false; }
            // Its own gear doesn't wait for the crew-wide scan (medical gear first); anyone else's stored gear does.
            var (gear, spent, battery) = FindOwn(character, now, medical: true, peace, priority > above, scannerPriority > above);
            if (gear == null && peace) { (gear, spent, battery) = FindOwn(character, now, medical: false, peace, priority > above, scannerPriority > above); }
            // 2.21.1: the spare scanners (cabinets, crates, the floor) before the crew-wide scan, at the scanner's rank.
            if (gear == null && peace && scannerPriority > above) { (gear, spent) = HealthScanner.NextSpare(character, now); battery = gear != null; }
            if (gear != null && HealthScanner.IsScanner(gear)) { priority = scannerPriority; }
            if (gear == null)
            {
                if (!peace || now < nextScan) { return false; }
                nextScan = now + ScanInterval;
                long scanned = Perf.Begin();
                (gear, spent, battery) = FindStored(character, now);
                Perf.End(PStored, scanned);
            }
            if (gear == null) { return false; }
            var container = spent == null ? CellContainer(gear) ?? gear.GetComponent<ItemContainer>() : gear.GetComponent<ItemContainer>();
            bool scanner = HealthScanner.IsScanner(gear);
            float min = scanner ? ScannerMin(container, spent, character) : FreshCondition;
            // No cell for a scanner aboard: said (once in ten minutes), not skipped silently (2.21.1).
            if (float.IsNaN(min))
            {
                HealthScanner.NoCell(gear, character, now);
                skip[gear] = now + SkipTime / 4;
                return false;
            }
            // Fetching a fresh one takes a free backpack slot (the swap itself trades places, no second one).
            bool carriesFresh = inv.FindItem(i => i != spent && IsFreshFor(i, container, battery, character, min), recursive: true) != null;
            // A caregiver's scanner with a crewmate already bringing the cell (Teamwork): the medic swaps it in when it comes.
            if (!carriesFresh && scanner && HealthScanner.WaitsForBattery(character, gear)) { return false; }
            if (!carriesFresh && !Enumerable.Range(0, inv.Capacity).Any(i => inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null)) { return false; }
            long looked = Perf.Begin();
            // With <StationFixes perf>: only the items whose prefab the gear can hold (the shared index; the test per item is the same).
            bool none = !carriesFresh && !(Fixes.RestockPerf.On && container != null ? ItemIndex.Candidates(container, battery, p => container.CanBeContained(p)) : (IEnumerable<Item>)Item.ItemList)
                .Any(i => IsFreshFor(i, container, battery, character, min));
            Perf.End(PFresh, looked);
            if (none) { skip[gear] = now + SkipTime / 4; return false; }
            var objective = new AIObjectiveSwapCharge(character, manager, gear, spent, battery, priority, min);
            var started = new Job { Bot = character, Objective = objective, Gear = gear, Started = now };
            job = started;
            RosterSweep.Claim(character, ErrandSource.Recharge, character.ID, $"{(battery ? "換電池" : "換氧氣瓶")}@{gear.Name}", "Recharge", WorkClass.Upkeep, null, objective,
                held: () => job == started, lapse: () => started.Lapsed = true);
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Fill, $"{(battery ? "換電池" : "換氧氣瓶")}({gear.Name})", priority, peace ? Cond.Peace : Cond.None));
            string where = gear.GetRootInventoryOwner() == character ? "身上的" : $"{(gear.RootContainer ?? gear).Name} 裡的";
            if (scanner) { HealthScanner.NoteSwap(character, gear, spent, carriesFresh); }
            else
            {
                DebugConsole.NewMessage(spent == null
                    ? $"[CWP 充電] {character.Name}：{where}{gear.Name} 沒有電池 → 裝一個充飽的{(carriesFresh ? "（身上就有）" : "")}"
                    : $"[CWP 充電] {character.Name}：{where}{gear.Name} 的 {spent.Name} 剩 {spent.ConditionPercentage:0}% → 換一個{(battery ? "充飽的電池" : "滿的氧氣瓶")}，舊的拿去{(battery ? "充電" : "充氣")}{(carriesFresh ? "（身上就有）" : "")}", Color.LightBlue);
            }
            Speech.Say(character, Talk.Chatter, Topic.Tidy, $"{gear.Name}的{(battery ? "電池" : "氧氣")}快沒了，我換一個。", "cwprecharge", 300f);
            return true;
        }

        /// <summary>
        /// Gear the bot carries (not worn diving gear: the diving modules swap that while it's in use); medical gear or the
        /// rest; a spent cell or tank, or an empty cell slot. A scanner only in peace and when its rank is free
        /// (<paramref name="scanners"/>), other gear when its own is (<paramref name="others"/>).
        /// </summary>
        private static (Item, Item, bool) FindOwn(Character character, double now, bool medical, bool peace, bool others, bool scanners)
        {
            foreach (var gear in character.Inventory.FindAllItems(i => i.OwnInventory != null && i.HasTag(MedicalTag) == medical, recursive: true))
            {
                if (skip.TryGetValue(gear, out double until) && now < until) { continue; }
                if ((DivingGear.IsDivingGear(gear) && character.HasEquippedItem(gear)) || !OnSideOf(gear, character)) { continue; }
                bool scanner = HealthScanner.IsScanner(gear);
                if (scanner ? !(peace && scanners) : !others) { continue; }
                var spent = SpentIn(gear, out bool battery);
                if (spent != null) { return (gear, spent, battery); }
                if (EmptyCellSlot(gear)) { return (gear, null, true); }
            }
            return (null, null, false);
        }

        /// <summary>
        /// The nearest gear stored in a cabinet or locker at home that the bot may open: the sub's for a bot aboard, our
        /// station's (joined, 2.20.6) for a bot in the station that the station gate lets work there.
        /// </summary>
        private static (Item, Item, bool) FindStored(Character character, double now)
        {
            Item bestGear = null, bestSpent = null;
            bool bestBattery = false;
            float bestDistance = float.MaxValue;
            foreach (var gear in Item.ItemList)
            {
                if (gear.Removed || gear.OwnInventory == null || gear.Container == null || gear.Illegitimate) { continue; }
                var root = gear.RootContainer;
                if (root == null || !Storage.IsStorage(root) || Skipped(gear, now) || !MayServe(character, gear, root)) { continue; }
                var spent = SpentIn(gear, out bool battery);
                if (spent == null) { continue; }
                float distance = Vector2.DistanceSquared(character.WorldPosition, root.WorldPosition);
                if (distance >= bestDistance) { continue; }
                bestDistance = distance;
                bestGear = gear;
                bestSpent = spent;
                bestBattery = battery;
            }
            return (bestGear, bestSpent, bestBattery);
        }

        /// <summary>Once per second: the swap under way finished, failed or timed out.</summary>
        internal static void Update()
        {
            if (job == null) { return; }
            double now = Timing.TotalTime;
            var current = job;
            var manager = (current.Bot?.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && manager.Objectives.Contains(current.Objective) && !current.Objective.Abandon && current.Bot.IsBot && WorldState.IsAvailable(current.Bot);
            // 2.20.7: swapped and still walking to the shelf with the spent one is no stuck job (it was taken off at 180 s and
            // the spent one stayed in the pocket).
            double limit = current.Objective.Swapped && !current.Objective.IsCompleted ? JobTimeout + ReturnTimeout : JobTimeout;
            if (running && now - current.Started < limit && !current.Lapsed) { return; }
            // Always out of the bot's list: one knocked out (or taken over) would otherwise resume it later, untracked.
            if (manager != null && manager.Objectives.Contains(current.Objective))
            {
                bool lapsed = running && current.Lapsed && now - current.Started < limit;
                Managed.Drop(manager, current.Objective, lapsed ? ManagedEnd.Preempted : running ? ManagedEnd.TimedOut : ManagedEnd.Removed, lapsed ? "換電池換氧氣：一直在做別的，租約逾時" : "換電池換氧氣做太久或被叫走");
            }
            job = null;
            if (current.Objective.Swapped)
            {
                swapped++;
                // The spent one still on the bot (called away, no shelf reached): the empties take it over, never kept silently.
                var spent = current.Objective.Spent;
                if (spent != null && !spent.Removed && spent.GetRootInventoryOwner() == current.Bot && !current.Objective.Returned)
                {
                    bool taken = Empties.Stow(current.Bot, spent);
                    DebugConsole.NewMessage($"[CWP 充電] {current.Bot.Name}：換下的 {spent.Name}（{spent.ConditionPercentage:0}%）還沒放上架子 → {(taken ? "交給回收" : "先帶在身上（之後收）")}", Color.LightBlue);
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
            DebugConsole.NewMessage($"[CWP 充電] {current.Bot?.Name}：{current.Gear.Name} 沒換成（{current.Objective.Failure}）→ 20 分鐘內不再試", Color.Orange);
        }

        public static string Summary() => !Settings.Enabled ? "隨手充電換氣：關閉" :
            $"隨手充電換氣：換了 {swapped} 次、沒換成 {failed} 次{(job != null ? $"｜進行中：{job.Bot?.Name} → {job.Gear.Name}" : "")}";
    }
}
