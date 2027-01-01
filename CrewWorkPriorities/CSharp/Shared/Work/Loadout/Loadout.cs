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
            /// <summary>2.26.2: the thing the trip fetches from our station (null: whatever vanilla's search finds aboard).</summary>
            public Item From;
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
            if (character.Inventory == null || Facts.Reserved(character)) { return; }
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
                if (gs.From != null ? gs.From.GetRootInventoryOwner() != character : Measure(character, pair.Key.entry, pair.Key.fill) <= gs.MeasureAtStart)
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

            // A medic may otherwise restock, change outfits and run chores for minutes before being able to examine anyone.
            if (current == null && WorldState.IsCaregiver(character) && Timed(PSmall, () => HealthScanner.PrepareKit(manager, character, now))) { return; }
            long pickStarted = Perf.Begin();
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
                if (WearDone(character, entry, worn) || (worn != null && !ComesOff(character, entry, worn))) { continue; }
                if (!Aboard(entry, false, now, character)) { continue; }
                Consider(entry, false, entry.Priority);
            }
            CarryEntry blocked = null;
            float blockedPriority = float.NegativeInfinity;
            foreach (var entry in carryList)
            {
                if (!WorldState.Holds(entry.When)) { continue; }
                int have = CountCarried(character, entry);
                if (have >= entry.Count || (have > 0 && LeaveForOthers(entry, now)) || Escort.LeftBehind(character, entry)) { continue; }
                if (!Aboard(entry, false, now, character))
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
                    if (CarriesFill(character, entry, container) || Aboard(entry, true, now, character)) { Consider(entry, true, entry.Priority - 1f, tool, container); }
                    break;
                }
            }

            if (TryUpgrade(manager, character, profile, state, bestPriority, now)) { return; }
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

            Fetch(manager, character, state, best, bestFill, bestPriority, fillTool, fillContainer, now);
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
        /// The normal need: the sub's own, and (2.26.2) for a bot standing in our station what that gives (vanilla's search looks on
        /// the bot's side of the dock only; one given item may lie across it: <see cref="MayFetch"/>). A flagged need asks the
        /// overload in Loadout.Sources.cs.
        /// </summary>
        internal static bool IsRestockSource(Item item, Character character) =>
            !ItemBans.Banned(item.Prefab) && (OursToTake(item, character) || (HomeScope.InStation(character) && StationGives(item)));

        /// <summary>
        /// An ingredient: the sub's own only, never the station's; with <paramref name="evenBanned"/> whatever the ban list says: the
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
