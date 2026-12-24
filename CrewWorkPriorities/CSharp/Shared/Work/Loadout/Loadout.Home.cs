using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The restock gate at home (2.20.6): where a bot stands decides what of its own upkeep it does. On its own sub,
    /// everything, as before. In our station while it is joined to the sub: what is done there (diving gear for a flood,
    /// stowing a suit, a spent cell or tank of the station's own gear, taking another place's things back, and since 2.26.2
    /// its gear from what the station gives, <see cref="StationGives"/>); what it lacks and only the sub has is a walk aboard first,
    /// since vanilla's search only looks on the bot's side of the docking hatch. Anywhere else (an NPC outpost, a wreck, the water): nothing.
    /// </summary>
    internal static partial class Loadout
    {
        /// <summary>What the restock pass does where the bot stands (<see cref="RestockGate"/>).</summary>
        internal enum RestockAt { None, Here, Aboard }

        /// <summary>A bot that walked aboard for its gear (or couldn't) waits this long before the next walk.</summary>
        private const double WalkAboardEvery = 60.0;
        private static Dictionary<Character, double> nextWalk => Mine.nextWalk;
        private static ref int walksAboard => ref Mine.walksAboard;

        /// <summary>
        /// The restock gate on plain values (checked by cwp:selftest): on its own sub the whole pass; in our station joined
        /// to the sub the station side, and a walk aboard for what the sub has; anywhere else nothing (no looting outposts
        /// or wrecks).
        /// </summary>
        internal static RestockAt RestockGate(bool onOwnSub, bool inHomeStation) =>
            onOwnSub ? RestockAt.Here : inHomeStation ? RestockAt.Aboard : RestockAt.None;

        /// <summary>The gate for this bot where it stands now.</summary>
        internal static RestockAt GateFor(Character character) =>
            RestockGate(OnOwnSub(character), HomeScope.InStation(character) && HomeScope.IsAtHome(character));

        /// <summary>
        /// The restock pass of a bot in our station (after its diving gear): a spent cell or tank of the station's gear,
        /// another place's things back where they belong, then what it lacks: from the station, or, if only the sub has it, a walk
        /// aboard (once a minute at most; the departure recall has its own walk), then (2.26.2) better tools and clothes. True
        /// while it took the bot's managed slot.
        /// </summary>
        private static bool StationSide(AIObjectiveManager manager, Character character, Profile profile, TaskSpawner.BotState state, double now)
        {
            if (Executor.Trips.Active(manager, out _) != null || HomeScope.Recall) { return false; }
            if (Recharge.TryStart(manager, character, float.NegativeInfinity, now)) { return true; }
            if (Ownership.TryCarryBack(manager, character, float.NegativeInfinity, now)) { return true; }
            var need = Lacking(character, profile, state, now);
            if (need.Entry != null && Fetch(manager, character, state, need.Entry, need.Fill, need.Priority, need.Tool, need.Tool?.GetComponent<ItemContainer>(), now)) { return true; }
            if (need.Entry != null && OnSub(need.Entry, need.Fill) && WalkAboard(manager, character, need.Fill ? Speech.Names(need.Entry.Fill) : need.Entry.Label, need.Priority,
                !need.Fill && IsMedical(need.Entry), now)) { return true; }
            return HomeScope.Supplies(character) &&
                (TryUpgrade(manager, character, profile, state, float.NegativeInfinity, now) || Outfit.TryStart(manager, character, profile, float.NegativeInfinity, now));
        }

        /// <summary>The walk aboard for something only the sub has (once a minute at most).</summary>
        private static bool WalkAboard(AIObjectiveManager manager, Character character, string label, float priority, bool medical, double now)
        {
            if (nextWalk.TryGetValue(character, out double next) && now < next) { return false; }
            nextWalk[character] = now + WalkAboardEvery;
            var room = Haul.EntryHull(character, h => !h.IsWetRoom && h.WaterPercentage < 30f) ?? Haul.EntryHull(character);
            if (room == null) { return false; }
            var walk = new AIObjectiveGoTo(room, character, manager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 150f)
            {
                SpeakIfFails = false,
                DebugLogWhenFails = false,
                requiredCondition = () => OnOwnSub(character) && character.CurrentHull != null
            };
            Executor.Trips.Add(manager, walk, new TripInfo(GearKind.Carry, $"上船拿{label}", priority, Cond.None) { Medical = medical });
            walksAboard++;
            Log.Detail(LogArea.Home, $"[CWP 哨站] {character.Name} 在站裡，缺 {label}：先回船上拿（船上的東西在船上拿）", Color.LightBlue);
            return true;
        }

        /// <summary>
        /// The most important thing the bot lacks that lies at home (worn, carried or a refill for its tool), as the restock
        /// pass would rank it; no entry if nothing.
        /// </summary>
        private static (GearEntry Entry, bool Fill, float Priority, Item Tool) Lacking(Character character, Profile profile, TaskSpawner.BotState state, double now)
        {
            (GearEntry Entry, bool Fill, float Priority, Item Tool) best = (null, false, float.NegativeInfinity, null);
            bool Waiting(GearEntry entry, bool fill) => state.Gear.TryGetValue((entry, fill), out var gs) && (gs.Objective != null || now < gs.NextTry);
            foreach (var entry in profile.Wear)
            {
                if (entry.Priority <= best.Priority || !WorldState.Holds(entry.When) || HealthScanner.HoldsWear(character, entry) || Waiting(entry, false)) { continue; }
                var worn = WornItem(character, entry);
                if (worn != null && (WearDone(character, entry, worn) || DivingGear.IsDivingGear(worn) || !(entry.Replace || Outfit.Swappable(worn, character)))) { continue; }
                if (!Aboard(entry, false, now, character)) { continue; }
                best = (entry, false, entry.Priority, null);
            }
            foreach (var entry in CarryFor(character, profile))
            {
                float priority = Executor.Trips.CarryPriority(entry.Priority, IsMedical(entry));
                if (priority <= best.Priority || !WorldState.Holds(entry.When) || Waiting(entry, false)) { continue; }
                int have = CountCarried(character, entry);
                if (have >= entry.Count || (have > 0 && LeaveForOthers(entry, now)) || Escort.LeftBehind(character, entry) || !Tidy.HasRoom(character, entry)) { continue; }
                if (!Aboard(entry, false, now, character)) { continue; }
                best = (entry, false, priority, null);
            }
            foreach (var entry in profile.Carry.Cast<GearEntry>().Concat(profile.Wear))
            {
                if (entry.Fill.Length == 0 || entry.Priority - 1f <= best.Priority || !WorldState.Holds(entry.When) || Waiting(entry, true)) { continue; }
                var tool = character.Inventory.FindItem(i => entry.Matches(i) && NeedsFill(entry, i, out _), recursive: true);
                if (tool == null || !(CarriesFill(character, entry, tool.GetComponent<ItemContainer>()) || Aboard(entry, true, now, character))) { continue; }
                best = (entry, true, entry.Priority - 1f, tool);
            }
            return best;
        }

        /// <summary>cwp_status: how often a bot in the station walked aboard for its gear (nothing if never).</summary>
        internal static string HomeSummary() => walksAboard > 0 ? $"｜從哨站回船補給 {walksAboard} 次" : "";

        /// <summary>No waits, no count.</summary>
        private static void ForgetWalks()
        {
            nextWalk.Clear();
            walksAboard = 0;
        }
    }
}
