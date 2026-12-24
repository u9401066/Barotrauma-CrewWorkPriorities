using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What a bot carries and wears by its profile: fetched, kept filled, swapped for something better. One trip at a time.</summary>
    internal static partial class Loadout
    {
        internal sealed class GearState
        {
            public AIObjective Objective;
            public float MeasureAtStart;
            public double NextTry;
            /// <summary>Fruitless trips in a row; each one doubles the wait.</summary>
            public int Failures;
        }

        /// <summary>The settings were read again: what was worked out from them, and every wait, is forgotten.</summary>
        internal static void Forget()
        {
            fillCache.Clear();
            medicalCache.Clear();
            stocks.Clear();
            supplies.Clear();
            ForgetWalks();
            scanList.Clear();
        }

        private static readonly Identifier MedicJob = "medicaldoctor".ToIdentifier();

        /// <summary>The bot's carry list; standing in for the medic, it also stocks the medic's medicine.</summary>
        internal static IReadOnlyList<CarryEntry> CarryFor(Character character, Profile profile)
        {
            if (character != WorldState.ActingMedic || !Config.JobProfiles.TryGetValue(MedicJob, out var medic) || medic == profile)
            {
                return profile.Carry;
            }
            return profile.Carry.Concat(medic.Carry.Where(e => IsMedical(e) && !profile.Carry.Any(c => c.Key == e.Key))).ToList();
        }

        /// <summary>
        /// Wear / carry / keep-loaded needs, one managed objective at a time (highest priority first).
        /// Entries that made no progress wait a minute before being tried again.
        /// </summary>
        internal static void Ensure(AIObjectiveManager manager, Character character, Profile profile, TaskSpawner.BotState state, double now)
        {
            // A reloaded config has new entries: the per-entry caches would only grow.
            if (cacheVersion != Config.Version)
            {
                cacheVersion = Config.Version;
                supplies.Clear();
                stocks.Clear();
            }
            Executor.Trips.Prune(manager);
            if (character.Inventory == null) { return; }
            long settleStarted = Perf.Begin();
            // 2.26.2: a player has just changed what it wears or fights with: nothing is fetched, put back on or tidied away for a while (the calm only).
            bool dressed = Ownership.Dressed(character) && WorldState.Holds(Cond.Peace);

            foreach (var pair in state.Gear)
            {
                var gs = pair.Value;
                if (gs.Objective == null) { continue; }
                if (manager.Objectives.Contains(gs.Objective))
                {
                    // Already covered some other way (handed an item, picked up an equivalent): stop the trip to the cabinet.
                    if (!pair.Key.fill && ((dressed && pair.Key.entry is WearEntry) || (pair.Key.entry is CarryEntry carried && CountCarried(character, carried) >= carried.Count)))
                    {
                        manager.Objectives.Remove(gs.Objective);
                        gs.Objective = null;
                    }
                    continue;
                }
                gs.Objective = null;
                if (Measure(character, pair.Key.entry, pair.Key.fill) <= gs.MeasureAtStart)
                {
                    // 1, 2, 4, then 8 minutes between fruitless trips.
                    gs.NextTry = now + TaskSpawner.GearRetryInterval * (1 << Math.Min(gs.Failures, 3));
                    gs.Failures++;
                }
                else
                {
                    gs.Failures = 0;
                }
            }
            foreach (var pair in state.Upgrades)
            {
                var us = pair.Value;
                if (us.Objective == null || manager.Objectives.Contains(us.Objective)) { continue; }
                if (us.Target.GetRootInventoryOwner() == character) { FinishUpgrade(character, pair.Key, us, now); }
                else { us.Ignored[us.Target] = now + UpgradeIgnoreTime; }
                us.Objective = null;
                us.Target = null;
                us.Source = null;
            }
            Outfit.Settle(manager, character, now);
            Tidy.Settle(manager, character, now);

            if (!dressed) { WearCarried(character, profile, state, now); }

            Perf.End(PSettle, settleStarted);
            // Only restock aboard our own sub so bots never loot outposts or wrecks; in our station joined to the sub (2.20.6)
            // the station side of it, and a walk aboard for the rest (Loadout.Home.cs).
            var at = GateFor(character);
            if (at == RestockAt.None) { return; }
            AfterTrip(character, profile, state, now);
            if (Timed(PDive, () => DivingGear.Ensure(manager, character, now) || DivingGear.TryStowSuit(manager, character, now))) { return; }
            if (dressed) { return; }
            if (at == RestockAt.Aboard)
            {
                Timed(PBack, () => StationSide(manager, character, profile, state, now));
                return;
            }
            long pickStarted = Perf.Begin();
            var carryList = CarryFor(character, profile);
            var current = Executor.Trips.Active(manager, out var currentInfo);
            if (current != null)
            {
                // Damage control defers restocking to the lowest priority; that mustn't keep the bot from grabbing medicine.
                bool deferred = DamageControl.Active && !currentInfo.Medical && currentInfo.Kind is GearKind.Carry or GearKind.Wear or GearKind.Return or GearKind.Stow;
                bool medicineDue = carryList.Any(e => IsMedical(e) && WorldState.Holds(e.When) && CountCarried(character, e) < e.Count &&
                    !(state.Gear.TryGetValue((e, false), out var due) && (due.Objective != null || now < due.NextTry)) && Aboard(e, false, now));
                if (!deferred || !medicineDue) { return; }
                manager.Objectives.Remove(current);
                TaskSpawner.Forget(character, current);
            }

            GearEntry best = null;
            bool bestFill = false;
            float bestPriority = float.NegativeInfinity;
            Item fillTool = null;
            ItemContainer fillContainer = null;

            void Consider(GearEntry entry, bool fill, float priority, Item tool = null, ItemContainer container = null)
            {
                if (priority <= bestPriority) { return; }
                if (state.Gear.TryGetValue((entry, fill), out var gs) && (gs.Objective != null || now < gs.NextTry)) { return; }
                best = entry;
                bestFill = fill;
                bestPriority = priority;
                fillTool = tool;
                fillContainer = container;
            }

            foreach (var entry in profile.Wear)
            {
                if (!WorldState.Holds(entry.When) || HealthScanner.HoldsWear(character, entry)) { continue; }
                var worn = WornItem(character, entry);
                if (WearDone(character, entry, worn)) { continue; }
                if (worn != null)
                {
                    // Never strip diving gear; only swap other things when allowed and they fit in the backpack.
                    if (DivingGear.IsDivingGear(worn) || !(entry.Replace || Outfit.Swappable(worn, character))) { continue; }
                    if (!worn.AllowedSlots.Contains(InvSlotType.Any) || !character.Inventory.IsAnySlotAvailable(worn)) { continue; }
                }
                if (!Aboard(entry, false, now)) { continue; }
                Consider(entry, false, entry.Priority);
            }
            CarryEntry blocked = null;
            float blockedPriority = float.NegativeInfinity;
            foreach (var entry in carryList)
            {
                if (!WorldState.Holds(entry.When)) { continue; }
                int have = CountCarried(character, entry);
                if (have >= entry.Count || (have > 0 && LeaveForOthers(entry, now)) || Escort.LeftBehind(character, entry)) { continue; }
                if (!Aboard(entry, false, now))
                {
                    if (have == 0) { Lending.Restock(character, entry, now); }
                    continue;
                }
                float priority = Executor.Trips.CarryPriority(entry.Priority, IsMedical(entry));
                // No backpack slot for it: vanilla would juggle it through the hands and drop things.
                if (!Tidy.HasRoom(character, entry))
                {
                    bool waiting = state.Gear.TryGetValue((entry, false), out var gs) && (gs.Objective != null || now < gs.NextTry);
                    if (!waiting && priority > blockedPriority)
                    {
                        blocked = entry;
                        blockedPriority = priority;
                    }
                    continue;
                }
                Consider(entry, false, priority);
            }
            foreach (var entry in profile.Carry.Cast<GearEntry>().Concat(profile.Wear))
            {
                if (entry.Fill.Length == 0 || !WorldState.Holds(entry.When)) { continue; }
                foreach (var tool in character.Inventory.FindAllItems(entry.Matches, recursive: true))
                {
                    if (!NeedsFill(entry, tool, out var container)) { continue; }
                    // A caregiver's scanner: a crewmate brings the cell first (HealthScanner, Recharge).
                    if (HealthScanner.WaitsForBattery(character, tool)) { break; }
                    if (Aboard(entry, true, now)) { Consider(entry, true, entry.Priority - 1f, tool, container); }
                    break;
                }
            }

            // Swapping for a better tool or wearable ranks just below restocking/refilling the same entry.
            GearEntry upgradeEntry = null;
            UpgradeState upgradeState = null;
            foreach (var entry in profile.Carry.Cast<GearEntry>().Concat(profile.Wear))
            {
                float priority = entry.Priority - 2f;
                if (!(entry.Upgrade || Toolkit.IsFor(entry)) || priority <= bestPriority || !WorldState.Holds(entry.When)) { continue; }
                if (!state.Upgrades.TryGetValue(entry, out var us))
                {
                    us = new UpgradeState();
                    state.Upgrades[entry] = us;
                }
                if (us.Objective != null || now < us.NextTry) { continue; }
                // Through every item aboard: repair tools (every bot that carries some) less often.
                us.NextTry = now + (entry.Upgrade ? UpgradeScanInterval : UpgradeScanInterval * 3.0);
                var candidate = FindUpgrade(character, entry, us.Ignored, now);
                if (candidate == null) { continue; }
                us.Target = candidate;
                upgradeEntry = entry;
                upgradeState = us;
                bestPriority = priority;
            }
            if (upgradeEntry != null)
            {
                var target = upgradeState.Target;
                upgradeState.Source = target.ParentInventory;
                upgradeState.Objective = new AIObjectiveGetItem(character, target, manager, equip: false)
                {
                    AllowStealing = false,
                    SpeakIfFails = false,
                    AllowToFindDivingGear = false
                };
                bool wearing = upgradeEntry is WearEntry;
                Executor.Trips.Add(manager, upgradeState.Objective, new TripInfo(wearing ? GearKind.Wear : GearKind.Carry, $"{(wearing ? "換穿" : "換用")}{target.Name}", bestPriority, upgradeEntry.When));
                return;
            }
            Perf.End(PPick, pickStarted);
            // A restock waiting for room: put a stray item away first (ranked like the restock, capped).
            if (blocked != null && blockedPriority > bestPriority)
            {
                float tidy = Math.Max(Tidy.Settings.Priority, Math.Min(blockedPriority, Tidy.Settings.FullPriority));
                bool nothing = false;
                if (Timed(PTidy, () => Tidy.TryStart(manager, character, profile, carryList, tidy, float.NegativeInfinity, full: true, now, out nothing))) { return; }
                if (nothing) { Tidy.NoteFull(character, blocked, now); }
            }
            float above = bestPriority;
            if (Timed(POutfit, () => Outfit.TryStart(manager, character, profile, above, now))) { return; }
            if (Timed(PTidy, () => Tidy.TryStart(manager, character, profile, carryList, Tidy.Settings.Priority, above, full: false, now, out _))) { return; }
            if (Timed(PArm, () => Sidearm.TryStart(manager, character, above, now))) { return; }
            if (Timed(PSmall, () => Recharge.TryStart(manager, character, above, now) || HealthScanner.TryStart(manager, character, above, now))) { return; }
            if (Timed(PSweep, () => FloorSweep.TryStart(manager, character, above, now))) { return; }
            if (Timed(PShelve, () => Storage.TryReshelve(manager, character, above, now))) { return; }
            if (Timed(PBack, () => Ownership.TryCarryBack(manager, character, above, now))) { return; }
            if (best == null) { return; }

            AIObjective objective;
            TripInfo info;
            if (bestFill)
            {
                var fillEntry = best;
                objective = new AIObjectiveContainItem(character, CompatibleFills(fillEntry, fillContainer).ToImmutableHashSet(), fillContainer, manager)
                {
                    ItemCount = 1,
                    ConditionLevel = Math.Max(fillEntry.FillMin + 1f, 50f),
                    GetItemFetchPriority = i => Storage.IsSled(i.Container) ? 0f : 1f, // 2.26.2: never a sled's drive cell
                    RemoveExistingWhenNecessary = true,
                    RemoveExistingPredicate = i => fillEntry.IsFill(i) && i.ConditionPercentage <= fillEntry.FillMin,
                    AllowToFindDivingGear = false
                };
                info = new TripInfo(GearKind.Fill, $"{fillTool.Name}←{string.Join("/", fillEntry.Fill)}", bestPriority, fillEntry.When);
            }
            else if (best is WearEntry wear)
            {
                objective = new AIObjectiveGetItem(character, wear.Items, manager, equip: true, checkInventory: true)
                {
                    ItemCount = 1,
                    AllowStealing = false,
                    SpeakIfFails = false,
                    AllowToFindDivingGear = false,
                    Wear = true,
                    EquipSlotType = wear.Slot,
                    ItemFilter = item => wear.FitsSlot(item) && IsRestockSource(item, character),
                    GetItemPriority = item => ScoreItem(wear, item)
                };
                info = new TripInfo(GearKind.Wear, wear.Key, bestPriority, wear.When);
            }
            else
            {
                var carry = best;
                objective = new AIObjectiveGetItem(character, carry.SearchIds, manager, equip: false, checkInventory: false)
                {
                    ItemCount = 1,
                    AllowStealing = false,
                    SpeakIfFails = false,
                    // Normally an item in a flooded room just waits; medicine (and anything during a flood) is worth suiting up for.
                    AllowToFindDivingGear = DamageControl.Flooding || IsMedical(carry),
                    ItemFilter = item => IsRestockSource(item, character),
                    GetItemPriority = item => ScoreItem(carry, item, character)
                };
                info = new TripInfo(GearKind.Carry, carry.Key, carry.Priority, carry.When) { Medical = IsMedical(carry) };
            }

            if (!state.Gear.TryGetValue((best, bestFill), out var chosen))
            {
                chosen = new GearState();
                state.Gear[(best, bestFill)] = chosen;
            }
            chosen.Objective = objective;
            chosen.MeasureAtStart = Measure(character, best, bestFill);
            Executor.Trips.Add(manager, objective, info);
        }

        // Where the restock pass spends its time (cwp_perf; parts of 工作排程與補貨).
        private static readonly Perf.Slot PSettle = Perf.Part("補貨：結算、穿上身上的"), PDive = Perf.Part("補貨：潛水裝"), PPick = Perf.Part("補貨：挑下一件"),
            POutfit = Perf.Part("補貨：服裝"), PTidy = Perf.Part("補貨：口袋雜物"), PArm = Perf.Part("補貨：配槍"), PSmall = Perf.Part("補貨：充電、掃描器"),
            PSweep = Perf.Part("補貨：地板"), PShelve = Perf.Part("補貨：櫃子歸位"), PBack = Perf.Part("補貨：帶回原處");

        private static bool Timed(Perf.Slot slot, Func<bool> act)
        {
            long started = Perf.Begin();
            try { return act(); }
            finally { Perf.End(slot, started); }
        }

        internal static bool OnOwnSub(Character character) =>
            character.Submarine is Submarine sub && sub.TeamID == character.TeamID && !sub.Info.IsOutpost;

        /// <summary>
        /// Stands at home for its own upkeep (2.20.6): on its own sub, or in our station while it is joined to the sub
        /// (<see cref="HomeScope.IsAtHome"/>). What it fetches from the sub's stock still needs it aboard (<see cref="RestockGate"/>).
        /// </summary>
        internal static bool AtHome(Character character) => OnOwnSub(character) || HomeScope.IsAtHome(character);

        /// <summary>
        /// Loose items or items in containers on our own non-outpost sub; never from someone else's hands, and never a
        /// banned item (medical.xml &lt;Ban&gt;, 2.20.5): every fetch for gear, ammunition, medicine or an ingredient asks here.
        /// The normal need, the sub's own only (a flagged need asks the overload in Loadout.Sources.cs).
        /// </summary>
        internal static bool IsRestockSource(Item item, Character character) => !ItemBans.Banned(item.Prefab) && OursToTake(item, character);

        /// <summary>
        /// <see cref="IsRestockSource(Item, Character)"/>, or with <paramref name="evenBanned"/> whatever the ban list says: the
        /// medic may still take a banned item to the deconstructor (Fabrication's salvage).
        /// </summary>
        internal static bool IsRestockSource(Item item, Character character, bool evenBanned) =>
            (evenBanned || !ItemBans.Banned(item.Prefab)) && OursToTake(item, character);

        /// <summary>
        /// What every restock source shares, the ban list aside: not illegitimate, not in someone else's hands, on our own
        /// non-outpost sub, and not the station's property left aboard (2.20.6 ownership). Only Loadout asks it (a lint keeps it so).
        /// </summary>
        private static bool OursToTake(Item item, Character character)
        {
            // Cargo-mission items and outpost goods: vanilla bots of the crew never take them (stealing; delivery fails).
            if (HomeScope.NotOurs(item)) { return false; }
            var root = item.GetRootInventoryOwner();
            if (root is Character holder && holder != character) { return false; }
            var sub = item.Submarine ?? root?.Submarine;
            return sub != null && sub.TeamID == character.TeamID && !sub.Info.IsOutpost &&
                (HomeScope.Station == null || HomeScope.Origin(item, quiet: true) != HomePlace.Station);
        }

        /// <summary>
        /// A wanted wearable already in the bot's own inventory goes straight on. Fetching only brings it along, and
        /// vanilla never puts it back on once e.g. a diving mask took the slot. One entry per slot (highest priority).
        /// </summary>
        private static void WearCarried(Character character, Profile profile, TaskSpawner.BotState state, double now)
        {
            if (profile.Wear.Count == 0 || character.LockHands || character.IsIncapacitated || character.AIController is not HumanAIController ai) { return; }
            var claimed = new HashSet<InvSlotType>();
            foreach (var entry in profile.Wear.Where(e => WorldState.Holds(e.When)).OrderByDescending(e => e.Priority))
            {
                if (!claimed.Add(entry.Slot)) { continue; }
                var worn = WornItem(character, entry);
                if (worn != null && (WearDone(character, entry, worn) || DivingGear.IsDivingGear(worn) || !(entry.Replace || Outfit.Swappable(worn, character)))) { continue; }
                if (state.EquipRetry.TryGetValue(entry, out double next) && now < next) { continue; }
                var item = character.Inventory.FindAllItems(i => entry.Matches(i) && entry.FitsSlot(i) && i.Condition > 0, recursive: true)
                    .OrderByDescending(i => ScoreItem(entry, i))
                    .FirstOrDefault();
                if (item == null) { continue; }
                if (ai.TakeItem(item, character.Inventory, equip: true, wear: true, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: false) &&
                    WornItem(character, entry) == item)
                {
                    state.EquipRetry.Remove(entry);
                    Log.Line($"[CWP] {character.Name} 戴上身上的 {item.Name}{(worn != null ? $"（{worn.Name} 收進背包）" : "")}", Color.LightGreen);
                }
                else
                {
                    state.EquipRetry[entry] = now + TaskSpawner.GearRetryInterval;
                    Log.Problem(LogArea.Other, $"[CWP] {character.Name} 無法戴上 {item.Name}（{DescribeWear(character, entry)}），60 秒後重試", Color.Orange);
                }
            }
        }
    }
}
