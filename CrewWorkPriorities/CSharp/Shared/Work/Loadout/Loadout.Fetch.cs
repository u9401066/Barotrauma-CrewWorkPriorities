using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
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
            bool own = fill && CarriesFill(character, entry, container), sub = OnSub(entry, fill, tool), here = HomeScope.InStation(character);
            var from = !own && (here || !sub) ? StationPick(character, entry, fill, container) : null;
            if (from == null && !own && (here || !sub))
            {
                if (!sub) { gs.NextTry = now + TaskSpawner.GearRetryInterval; }
                return false;
            }

            AIObjective objective;
            var kind = fill ? GearKind.Fill : entry is WearEntry ? GearKind.Wear : GearKind.Carry;
            string label = fill ? $"{tool.Name}←{string.Join("/", CompatibleFills(entry, container))}" : entry.Key;
            if (from != null)
            {
                var given = new AIObjectiveGetItem(character, from, manager, equip: entry is WearEntry && !fill)
                {
                    AllowStealing = false,
                    SpeakIfFails = false,
                    AllowToFindDivingGear = false
                };
                if (fill)
                {
                    given.MustBeSpecificItem = true;
                    given.TargetCondition = 0f;
                    given.AbortCondition = objectiveState => from.GetRootInventoryOwner() != character &&
                        (tool.Removed || tool.GetRootInventoryOwner() != character || !NeedsFill(entry, tool, out _) ||
                            !StationGives(from) || !FitsFill(from, container, entry, FillFloor(entry)) || !CanDrawSupply(from, character));
                }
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
                objective = new AIObjectiveToolFill(character, manager, container, entry, FillFloor(entry), priority);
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
                    ItemFilter = item => wear.FitsSlot(item) && IsRestockSource(item, character) && !Pockets.ReservedForDuty(character, item, ownWear: true),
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
                    ItemFilter = item => entry.Matches(item) && !UnsafeLoad(item) && IsRestockSource(item, character),
                    GetItemPriority = item => ReadyScore(entry, item, character)
                };
            }
            if (!fill && entry is WearEntry requested && objective is AIObjectiveGetItem fetch)
            {
                // A player, a rescue or an equipment order can take the slot while the bot walks.
                var original = WornItem(character, requested);
                fetch.AbortCondition = _ =>
                {
                    var target = fetch.TargetItem;
                    if (target != null && WornItem(character, requested) == target) { return false; }
                    return WornItem(character, requested) != original || (original != null && !Replaceable(character, requested, original)) ||
                        (target != null && (Pockets.ReservedForDuty(character, target, ownWear: true) ||
                            (target.GetRootInventoryOwner() is Character holder && holder != character)));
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
            Replaceable(character, entry, worn) && worn.AllowedSlots.Contains(InvSlotType.Any) && character.Inventory.IsAnySlotAvailable(worn);

        /// <summary>A profile's replace flag only overrides everyday clothing preferences.</summary>
        private static bool Replaceable(Character character, WearEntry entry, Item worn) =>
            entry.Replace ? !DivingGear.IsDivingGear(worn) && !CombatGear.HoldsItem(character, worn) &&
                !Tidy.IsGiven(worn, character) && !Pockets.ReservedForDuty(character, worn) : Outfit.Swappable(worn, character);

        /// <summary>The best thing for the need that our station gives this bot (nobody else on the way to it), the nearest of equals; null: none.</summary>
        private static Item StationPick(Character character, GearEntry entry, bool fill, ItemContainer container) =>
            !HomeScope.Supplies(character) ? null : Scan(entry, fill)
                .Where(i => SpareKind(entry, fill, i, container) && StationGives(i) && !Outfit.IsReserved(i, character) && !Armory.IsLocked(i, character))
                .OrderByDescending(i => fill ? i.ConditionPercentage : ReadyScore(entry, i, character))
                .ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, character.WorldPosition))
                .FirstOrDefault();
    }
}
