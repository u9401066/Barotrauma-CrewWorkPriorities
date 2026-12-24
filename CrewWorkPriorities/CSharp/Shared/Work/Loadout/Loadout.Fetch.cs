using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The trip for one need: from the sub's stock, or (2.26.2) one given thing out of our station's.</summary>
    internal static partial class Loadout
    {
        /// <summary>A thing picked out in our station is kept for the bot this long.</summary>
        private const double StationHold = 120.0;

        /// <summary>
        /// Starts the trip for a need. In our station the thing comes from there (it is nearer), aboard only when the sub has none:
        /// one given item, since vanilla's search doesn't look across the dock. False: nothing the bot may take where it stands.
        /// </summary>
        private static bool Fetch(AIObjectiveManager manager, Character character, TaskSpawner.BotState state, GearEntry entry, bool fill, float priority, Item tool,
            ItemContainer container, double now)
        {
            if (!state.Gear.TryGetValue((entry, fill), out var gs))
            {
                gs = new GearState();
                state.Gear[(entry, fill)] = gs;
            }
            bool own = fill && CarriesFill(character, entry, container), sub = OnSub(entry, fill), here = HomeScope.InStation(character);
            var from = !own && (here || !sub) ? StationPick(character, entry, fill, container) : null;
            if (from == null && !own && (here || !sub))
            {
                if (!sub) { gs.NextTry = now + TaskSpawner.GearRetryInterval; }
                return false;
            }

            AIObjective objective;
            var kind = fill ? GearKind.Fill : entry is WearEntry ? GearKind.Wear : GearKind.Carry;
            string label = fill ? $"{tool.Name}←{string.Join("/", entry.Fill)}" : entry.Key;
            if (from != null)
            {
                var given = new AIObjectiveGetItem(character, from, manager, equip: entry is WearEntry && !fill)
                {
                    AllowStealing = false,
                    SpeakIfFails = false,
                    AllowToFindDivingGear = false
                };
                if (!fill && entry is WearEntry w)
                {
                    given.Wear = true;
                    given.EquipSlotType = w.Slot;
                }
                objective = given;
                Outfit.Reserve(from, character, StationHold);
                stationSpares.Clear();
                Log.Detail(LogArea.Home, $"[CWP 哨站] {character.Name} 從哨站拿 {from.Name}（{(here ? "就在哨站裡" : "船上沒有")}）", Color.LightBlue);
            }
            else if (fill)
            {
                objective = new AIObjectiveContainItem(character, CompatibleFills(entry, container).ToImmutableHashSet(), container, manager)
                {
                    ItemCount = 1,
                    ConditionLevel = Math.Max(entry.FillMin + 1f, 50f),
                    GetItemFetchPriority = i => Storage.IsSled(i.Container) ? 0f : 1f, // 2.26.2: never a sled's drive cell
                    RemoveExistingWhenNecessary = true,
                    RemoveExistingPredicate = i => entry.IsFill(i) && i.ConditionPercentage <= entry.FillMin,
                    AllowToFindDivingGear = false
                };
            }
            else if (entry is WearEntry wear)
            {
                objective = new AIObjectiveGetItem(character, wear.Items, manager, equip: true, checkInventory: true)
                {
                    ItemCount = 1,
                    AllowStealing = false,
                    SpeakIfFails = false,
                    AllowToFindDivingGear = false,
                    Wear = true,
                    EquipSlotType = wear.Slot,
                    // 2.26.2: nor what somebody gave up for a crewmate (a guard fetched the helmet he had just given away).
                    ItemFilter = item => wear.FitsSlot(item) && IsRestockSource(item, character) && !Outfit.IsReserved(item, character),
                    GetItemPriority = item => ScoreItem(wear, item)
                };
            }
            else
            {
                objective = new AIObjectiveGetItem(character, entry.SearchIds, manager, equip: false, checkInventory: false)
                {
                    ItemCount = 1,
                    AllowStealing = false,
                    SpeakIfFails = false,
                    // Normally an item in a flooded room just waits; medicine (and anything during a flood) is worth suiting up for.
                    AllowToFindDivingGear = DamageControl.Flooding || IsMedical(entry),
                    ItemFilter = item => IsRestockSource(item, character),
                    GetItemPriority = item => ScoreItem(entry, item, character)
                };
            }
            gs.Objective = objective;
            gs.From = from;
            gs.MeasureAtStart = Measure(character, entry, fill);
            var when = from != null && entry.When == Cond.None ? Cond.Peace : entry.When;
            Executor.Trips.Add(manager, objective, new TripInfo(kind, label, kind == GearKind.Carry ? entry.Priority : priority, when)
            {
                Medical = kind == GearKind.Carry && IsMedical(entry),
                FromStation = from != null
            });
            return true;
        }

        /// <summary>
        /// What the bot wears may make way for the entry's: never diving gear, other things when allowed and when they fit in the backpack
        /// (else vanilla drops them on the floor).
        /// </summary>
        private static bool ComesOff(Character character, WearEntry entry, Item worn) =>
            !DivingGear.IsDivingGear(worn) && (entry.Replace || Outfit.Swappable(worn, character)) &&
            worn.AllowedSlots.Contains(InvSlotType.Any) && character.Inventory.IsAnySlotAvailable(worn);

        /// <summary>A bag or a toolbelt.</summary>
        private static readonly Identifier MobileContainer = "mobilecontainer".ToIdentifier();

        /// <summary>A refill for the tool is in the bot's own pockets (fetched from the station a moment ago).</summary>
        private static bool CarriesFill(Character character, GearEntry entry, ItemContainer container) =>
            character.Inventory.FindItem(i => i.Container != container.Item && i.ConditionPercentage >= Math.Max(entry.FillMin + 1f, 50f) && entry.IsFill(i) &&
                container.CanBeContained(i) && (i.Container == null || i.Container.HasTag(MobileContainer)), recursive: true) != null;

        /// <summary>The best thing for the need that our station gives this bot (nobody else on the way to it), the nearest of equals; null: none.</summary>
        private static Item StationPick(Character character, GearEntry entry, bool fill, ItemContainer container) =>
            !HomeScope.Supplies(character) ? null : Scan(entry, fill)
                .Where(i => SpareKind(entry, fill, i) && StationGives(i) && !Outfit.IsReserved(i, character) && !Armory.IsLocked(i, character) && (!fill || container.CanBeContained(i)))
                .OrderByDescending(i => fill ? i.ConditionPercentage : ScoreItem(entry, i, character))
                .ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, character.WorldPosition))
                .FirstOrDefault();
    }
}
