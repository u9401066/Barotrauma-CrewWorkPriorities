// What the test harness reads and sets in Logistics's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class DivingGear
    {
        internal static string StowReason(Character character) => states.TryGetValue(character, out var state) ? state.StowReason : null;
    }

    internal static partial class SuitChoice
    {
        /// <summary>Every bot's current pick (the smoke check reads them).</summary>
        internal static List<(Character Bot, Item Item)> Picks() => commits.Keys.ToList().Select(b => (b, Committed(b))).Where(p => p.Item2 != null).ToList();
    }

    internal static partial class SuitRun
    {
        /// <summary>For the test harness and the meltdown ticks: what the run has for this bot ("" nothing).</summary>
        internal static string Describe(Character c)
        {
            if (c == null || !plans.TryGetValue(c, out var p) || !p.Active) { return ""; }
            return p.Suit != null ? $"潛水衣@{Storage.HullName(Place(p.Suit))} 約 {p.Seconds:0} 秒" : $"躲在 {Storage.HullName(p.Refuge)}";
        }
    }

    internal static partial class Empties
    {
        /// <summary>The recipe recycles <paramref name="prefab"/> and takes it at <paramref name="percent"/> (the smoke check's "a real recipe").</summary>
        internal static bool RecipeTakes(FabricationRecipe recipe, ItemPrefab prefab, float percent) =>
            recipe != null && recipe.RequiredItems.Any(r => IsRecycleRequirement(r) && r.ItemPrefabs.Contains(prefab) && r.IsConditionSuitable(percent));
    }

    internal static partial class CarryLedger
    {
        /// <summary>When the item was first seen on vanilla's re-equip list (null: not seen there).</summary>
        internal static double? UnequippedSince(Item item) => item != null && unequippedSince.TryGetValue(item, out double since) ? since : null;
    }

    internal static partial class Refuel
    {
        /// <summary>The oxygen machine in this very room (the emptiest of several), or null when the room has none of its own (the smoke check asks).</summary>
        internal static Item RoomMachineItem(Hull hull, out float level) => RoomMachine(hull?.Submarine, hull, out level)?.Item;

        /// <summary>One machine as the swap rules see it now (the smoke check compares the parts with each other).</summary>
        internal sealed class MachineProbe
        {
            public Item Machine;
            public HomePlace Place;
            public bool Oxygen, Wanted, Due, TopUp, Critical;
            public float Level, Threshold, Leave;
            /// <summary>The spare a swap would take now (no bot asked), and what the check right before the swap says of it (null: wanted).</summary>
            public Item Spare;
            public string Recheck;
            /// <summary>How many of the home's loose items fit its fuel slot at all.</summary>
            public int Fitting;
            /// <summary>A swap of it is under way (its spare is spoken for).</summary>
            public bool Busy;
        }

        /// <summary>Every machine of home as the swap rules see it this second (assessing measures nothing new: the burn is kept).</summary>
        internal static List<MachineProbe> ProbeMachines()
        {
            var list = new List<MachineProbe>();
            double now = GameClock.Now;
            RefreshSpares(now);
            foreach (var m in machines.Where(m => !m.Item.Removed && m.Container.Inventory != null).ToList())
            {
                float level = FuelLevel(m, out _);
                float left = SecondsLeft(level, m.Rate);
                bool failing = AirFailingOn(m.Sub);
                bool critical = Critical(m.Oxygen, PeopleOn(m.Sub), failing, level, Threshold(m), left, Settings.Lead);
                bool due = m.Item.Condition > 0f && DueNow(m, level, left, failing);
                bool topUp = !due && m.Item.Condition > 0f && m.Place == HomePlace.Station && leaving && TopUpDue(level, Leave(m));
                var spare = due || topUp ? PickSpare(m, null, level, NeedOf(critical), now, topUp) : null;
                list.Add(new MachineProbe
                {
                    Machine = m.Item, Place = m.Place, Oxygen = m.Oxygen, Wanted = Wanted(m.Place, Settings.Station, Settings.Sub, critical), Due = due, TopUp = topUp,
                    Critical = critical, Level = level, Threshold = Threshold(m), Leave = Leave(m), Spare = spare,
                    Recheck = spare != null ? NotNeeded(m, spare, topUp) : null, Fitting = spares.Count(s => Fits(m, s.Item.Prefab)), Busy = TripOf(m) != null
                });
            }
            return list;
        }
    }

    internal static partial class Storage
    {
        /// <summary>How many cabinets at a place carry a kind's main-cabinet tag (one is right).</summary>
        internal static int MainTags(HomePlace place, StoreKind kind) => boxes.Values.Count(b => b.Place == place && b.Item.HasTag(HomeTag(kind)));

        /// <summary>The kind's main cabinet can hold this item at all (its rules and labels; room not needed).</summary>
        internal static bool MainTakes(Item cabinet, Item item) =>
            cabinet != null && item != null && boxes.TryGetValue(cabinet, out var box) && Takes(box, item, HomeZone(item.Prefab));

        /// <summary>
        /// Where gathering would move <paramref name="item"/> next, if it lay in <paramref name="at"/> (default: where it
        /// lies); null: it stays. The waits after a move are ignored (the decision itself is checked), the rest of what may
        /// be moved (a player's placing, treasures, issued weapons, turret ammo, spent tanks, an empty in the empties bin) is not.
        /// </summary>
        internal static Item GatherTarget(Item item, Character bot, Item at = null)
        {
            if (item == null || bot == null || NeedsRefill(item, out _)) { return null; }
            var where = at ?? item.Container;
            if (where == null || !boxes.TryGetValue(where, out var from)) { return null; }
            // Gathering leaves the empties bin's empties alone (FindGather's Empties.InBin, read here from where it would lie).
            if (where.HasTag(Empties.BinTag) && Empties.Classify(item) != EmptyKind.Keep) { return null; }
            if (item.Removed || item.Illegitimate || item.IgnoreByAI(bot) || placedByPlayer.ContainsKey(item) || item.HasTag(PlacedTag)) { return null; }
            if (Precious.HasHome(item) || Armory.IsIssued(item) || ItemCatalog.Of(item)?.TurretAmmo == true) { return null; }
            return GatherStep(item, bot, from)?.To.Item;
        }
    }

    internal static partial class Tidy
    {
        /// <summary>What tidying would put back now (the smoke check): the same choice as a trip, without starting one.</summary>
        internal static List<Item> JunkFor(Character character)
        {
            var profile = Config.GetProfile(character);
            if (profile == null || character.Inventory is not CharacterInventory inv || character.AIController is not HumanAIController ai) { return new List<Item>(); }
            var kept = Kept(character, profile, Loadout.CarryFor(character, profile), ai, inv, full: false);
            return CarryLedger.Settings.On ? CarryLedger.Orphans(character, kept, GameClock.Now) : OldJunk(character, inv, kept);
        }

        /// <summary>The item the bot's tidying trip is carrying now (null: none).</summary>
        internal static Item TripItem(Character character) => states.TryGetValue(character, out var state) && state.Objective != null ? state.Item : null;
    }

    internal static partial class SupplySource
    {
        /// <summary>Look through the sub again on the next question (the test harness adds items within the second).</summary>
        internal static void Forget()
        {
            indexAt = double.NegativeInfinity;
            if (ItemScan.Snapshot) { ItemScan.Refresh(GameClock.Now); }
        }
    }

    internal static partial class Upkeep
    {
        /// <summary>This bot is on an overhaul (the smoke check).</summary>
        internal static bool Overhauling(Character bot) => bot != null && overhauls.ContainsKey(bot);

        /// <summary>
        /// The smoke check (2.22.2 meaning): an overhaul no longer goes through the bot's repair jobs, so a released one can't
        /// be left in them. Held: one of those jobs has the device now; Released: none keeps it while the bot isn't at it.
        /// </summary>
        internal static (bool Held, bool Released) ProbeRelease(Character bot, Item item)
        {
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || item == null) { return (false, true); }
            bool held = false;
            foreach (var loop in RepairJobs(manager, item))
            {
                if (loop.Objectives.ContainsKey(item) || loop.ReportedTargets.Contains(item)) { held = true; }
            }
            return (held, !held || !OnlyOverhaul(item) || bot.SelectedItem == item);
        }

        /// <summary>
        /// The smoke check: Given: vanilla's single repair would take the device from this bot (viable for it, nobody better
        /// at it, CWP's repair filter lets it); NotGiven: the bot's own repair jobs take the "nearly full" device without an
        /// overhaul (they must not); Jobs: how many repair jobs cover it.
        /// </summary>
        internal static (bool Given, bool NotGiven, int Jobs) ProbeOverhaul(Character bot, Item item)
        {
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || item == null) { return (false, false, 0); }
            var loops = RepairJobs(manager, item).ToList();
            bool notGiven = loops.Any(l => l.IsValidTarget(item));
            bool given = Compat.ViableForRepair(item, bot, (HumanAIController)bot.AIController, false, true) && !AIObjectiveRepairItems.IsItemRepairedByAnother(bot, item) &&
                RepairRules.Allowed(bot, item);
            return (given, notGiven, loops.Count);
        }
    }
}
