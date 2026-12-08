using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Which zone an item, a device or a room belongs to.</summary>
    internal static partial class Storage
    {
        internal static Zone ZoneOf(ItemPrefab prefab)
        {
            if (prefab == null) { return Zone.None; }
            if (!itemZones.TryGetValue(prefab, out var zone))
            {
                zone = Classify(prefab);
                itemZones[prefab] = zone;
            }
            return zone;
        }

        private static readonly Identifier ReactorFuelTag = "reactorfuel".ToIdentifier();

        /// <summary>
        /// By what the item is for. Order matters: a real weapon goes to the armory even if it doubles as a tool, but a
        /// tool, welding fuel, a battery cell or a fuel rod doesn't just because some gun or baton loads it (a stun baton
        /// takes battery cells, a flamer welding fuel). <see cref="WeaponInfo"/> exists for every item (WeaponLike false
        /// when it isn't one), so it is never tested for null.
        /// </summary>
        private static Zone Classify(ItemPrefab prefab)
        {
            var facts = ItemCatalog.Of(prefab);
            var category = prefab.Category;
            bool weapon = facts?.Weapon?.IsWeapon == true;
            // A repair tool that also treats something stays a tool (Neurotrauma sets dislocations with the wrench), and
            // so does a weapon (Neurotrauma's diving knife cuts a tourniquet: 2.17 moved it into full medical cabinets).
            bool tool = facts != null && facts.ToolTags.Count > 0;
            bool medicalItem = category.HasFlag(MapEntityCategory.Medical) || prefab.Tags.Contains("medical".ToIdentifier());
            bool armed = weapon || category.HasFlag(MapEntityCategory.Weapon);
            if (medicalItem || (facts?.IsMedicine == true && !tool && !armed)) { return Zone.Medical; }
            if ((facts != null && (facts.Diving || facts.Oxygen)) || category.HasFlag(MapEntityCategory.Diving)) { return Zone.Airlock; }
            if (weapon) { return Zone.Armory; }
            if (facts != null && (facts.WeldingFuel || facts.ToolTags.Count > 0)) { return Zone.Workshop; }
            if (prefab.Tags.Contains(ReactorFuelTag) || facts?.Battery == true) { return Zone.Engineering; }
            if (facts?.TurretAmmo == true) { return Zone.Armory; }
            // Materials before handheld ammo: modded guns that fire scrap take iron and steel (tested in game).
            if (category.HasFlag(MapEntityCategory.Material)) { return Zone.Workshop; }
            if (category.HasFlag(MapEntityCategory.Fuel) || category.HasFlag(MapEntityCategory.Electrical)) { return Zone.Engineering; }
            bool ammo = facts != null && facts.AmmoFor.Any(p => Weapons.Get(p)?.IsWeapon == true);
            if (ammo || category.HasFlag(MapEntityCategory.Weapon)) { return Zone.Armory; }
            return Zone.None;
        }

        // ---------------- recharging and refilling ----------------

        private static readonly Identifier OxygenRefillerTag = "oxygentankrefiller".ToIdentifier();
        private static readonly Identifier BatteryRechargerTag = "batterycellrecharger".ToIdentifier();
        private static readonly Identifier RefillableOxygenTag = "refillableoxygensource".ToIdentifier();
        private static readonly Identifier MobileBatteryTag = "mobilebattery".ToIdentifier();
        /// <summary>A tank or cell below this (%) goes to a shelf or dock that tops it up.</summary>
        private static readonly Identifier DespawnContainer = "despawncontainer".ToIdentifier();
        internal const float RefillBelow = 95f;
        /// <summary>A trip of its own to a shelf/dock only below this (put away anyway: below <see cref="RefillBelow"/>).</summary>
        internal const float RefillTripBelow = 80f;

        /// <summary>An oxygen tank the tank shelves / oxygen generator refill, or a battery cell the charging docks charge.</summary>
        internal static bool IsRefillable(Item item, out bool battery)
        {
            battery = false;
            if (item == null) { return false; }
            if (item.HasTag(RefillableOxygenTag)) { return true; }
            battery = item.HasTag(MobileBatteryTag);
            return battery;
        }

        /// <summary>A tank shelf, oxygen generator or charging dock for this kind of refillable (any mod using vanilla's tags).</summary>
        internal static bool IsRefiller(Item container, bool battery) =>
            container != null && !container.NonInteractable && container.HasTag(battery ? BatteryRechargerTag : OxygenRefillerTag);

        /// <summary>Wants topping up: a refillable below <see cref="RefillBelow"/>.</summary>
        internal static bool NeedsRefill(Item item, out bool battery) => IsRefillable(item, out battery) && item.ConditionPercentage < RefillBelow;

        /// <summary>
        /// A spent tank or cell belongs where it gets refilled (the shelf or dock, ×8), not back into a cabinet or into
        /// a stored suit or lamp (×0.25), where the next one to grab it gets an empty one.
        /// </summary>
        private static float RefillFactor(Item container, Item item)
        {
            if (!NeedsRefill(item, out bool battery)) { return 1f; }
            var root = container.RootContainer ?? container;
            if (IsRefiller(container, battery)) { return 8f; }
            return root != container || container.GetComponent<Wearable>() != null || container.GetComponent<Pickable>() != null ? 0.25f : 1f;
        }

        /// <summary>Zones that are a fair second choice ("loose but orderly").</summary>
        private static bool Fallback(Zone want, Zone have) => want switch
        {
            Zone.Workshop => have is Zone.Engineering or Zone.Cargo,
            Zone.Engineering => have is Zone.Workshop or Zone.Cargo,
            Zone.Armory => have == Zone.Bridge,
            _ => false
        };

        private static Zone RoomZone(Hull hull)
        {
            string room = (hull.RoomName ?? "").ToLowerInvariant();
            if (room.Length == 0) { return Zone.None; }
            if (room.Contains("med")) { return Zone.Medical; }
            if (room.Contains("reactor") || room.Contains("engine") || room.Contains("electrical")) { return Zone.Engineering; }
            if (room.Contains("command") || room.Contains("bridge")) { return Zone.Bridge; }
            if (room.Contains("airlock") || room.Contains("dock")) { return Zone.Airlock; }
            if (room.Contains("armory") || room.Contains("armoury")) { return Zone.Armory; }
            if (room.Contains("cargo") || room.Contains("stowage") || room.Contains("storage")) { return Zone.Cargo; }
            return Zone.None;
        }

        private static (Zone zone, int rank) DeviceZone(Item item)
        {
            if (item.GetComponent<Fabricator>() != null)
            {
                bool medical = item.Prefab.Identifier.Value.Contains("medical", StringComparison.OrdinalIgnoreCase) || item.HasTag("medicalfabricator".ToIdentifier());
                return (medical ? Zone.Medical : Zone.Workshop, 2);
            }
            if (item.GetComponent<Deconstructor>() != null) { return (Zone.Workshop, 2); }
            if (item.GetComponent<Reactor>() != null || item.GetComponent<Engine>() != null) { return (Zone.Engineering, 2); }
            if (item.GetComponent<Steering>() != null) { return (Zone.Bridge, 2); }
            if (item.GetComponent<DockingPort>() != null) { return (Zone.Airlock, 2); }
            if (item.GetComponent<ItemContainer>() == null) { return (Zone.None, 0); }
            if (item.HasTag("medcontainer".ToIdentifier()) || item.HasTag("toxcontainer".ToIdentifier())) { return (Zone.Medical, 1); }
            if (item.HasTag("divingsuitcontainer".ToIdentifier()) || item.HasTag("oxygentankcontainer".ToIdentifier())) { return (Zone.Airlock, 1); }
            if (item.HasTag("weaponholder".ToIdentifier()) || item.HasTag("securecontainer".ToIdentifier()) ||
                item.HasTag("ammoboxcontainer".ToIdentifier()) || item.HasTag("railgunammocontainer".ToIdentifier()))
            {
                return (Zone.Armory, 1);
            }
            return (Zone.None, 0);
        }

        private static readonly Identifier[] StorageTags =
            new[] { "container", "locker", "crate", "cargocontainer", "suppliescontainer", "weaponholder" }.Select(t => t.ToIdentifier()).ToArray();

        /// <summary>Tagged as storage (cabinet, locker, crate, shelf), wherever it is (a crate inside a cabinet too).</summary>
        internal static bool IsStorageLike(Item item) => item != null && StorageTags.Any(item.HasTag);

        private static readonly Identifier RefuelableTag = "refuelableitem".ToIdentifier();

        /// <summary>
        /// What a spare (a tank, a cell, fuel) may be taken out of, or lie in as a thing someone left (checked by
        /// cwp:selftest): never a machine it feeds (refuelable, an oxygen dispenser), nothing tagged "don't take", and
        /// otherwise storage, a refill shelf, or a fixed container; not a piece of someone's gear (a mask, a welder).
        /// </summary>
        internal static bool SpareHolder(bool refuelable, bool dontTake, bool storageLike, bool refiller, bool pickable) =>
            !refuelable && !dontTake && (storageLike || refiller || !pickable);

        /// <summary><see cref="SpareHolder"/> for this holder (null: lying loose, fine).</summary>
        internal static bool HoldsSpares(Item holder) =>
            holder == null || SpareHolder(holder.HasTag(RefuelableTag), holder.HasTag(Tags.DontTakeItems) || holder.HasTag(Tags.DontTakeItemsUnlessEmergency),
                IsStorageLike(holder), IsRefiller(holder, false), holder.GetComponent<Pickable>() != null);

        private static readonly Identifier CrateTag = "crate".ToIdentifier();

        /// <summary>
        /// The shelf a crate sits on (a crate shelf of our sub: its crates are shown and opened in place). Vanilla puts
        /// bought cargo into crates on these shelves; a bot standing at the shelf can open the crate, so the crates on a
        /// shelf are storage like any cabinet (they were skipped as "inside an inventory").
        /// </summary>
        internal static Item ShelfOf(Item item)
        {
            if (item?.ParentInventory?.Owner is not Item shelf || shelf.ParentInventory != null || !item.HasTag(CrateTag)) { return null; }
            return shelf.GetComponent<ItemContainer>() is ItemContainer c && !c.HideItems && c.ItemsUseInventoryPlacement && IsStorageLike(shelf) ? shelf : null;
        }

        /// <summary>
        /// A cabinet, locker, shelf or crate of our sub standing in a room, or a crate on a shelf (<see cref="ShelfOf"/>);
        /// not a device, not inside another inventory.
        /// </summary>
        internal static bool IsStorage(Item item)
        {
            if (item.Removed || item.CurrentHull == null || item.Illegitimate) { return false; }
            if (item.ParentInventory != null && ShelfOf(item) == null) { return false; }
            // Decoration (a cabinet sprite nobody can open) isn't storage.
            if (item.NonInteractable || item.HiddenInGame) { return false; }
            if (!WorldState.IsCrewSub(item.Submarine) || item.GetComponent<ItemContainer>() == null) { return false; }
            if (item.GetComponent<Fabricator>() != null || item.GetComponent<Deconstructor>() != null || item.GetComponent<Reactor>() != null ||
                item.GetComponent<Turret>() != null || item.GetComponent<Engine>() != null || item.GetComponent<Steering>() != null)
            {
                return false;
            }
            return StorageTags.Any(item.HasTag);
        }

        internal static string HullName(Hull hull) => hull == null ? "船外" : hull.DisplayName?.Value is string s && s.Length > 0 ? s : hull.RoomName ?? hull.ToString();

        private static string AnchorName(Item item) => item.Name;
    }
}
