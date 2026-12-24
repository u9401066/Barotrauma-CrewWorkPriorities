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
            // 2.21.1: what hurts whoever is near it (an Ignis Latex Canister, tagged medical) isn't put with the medicine.
            bool medicalItem = facts?.Emits != true && (category.HasFlag(MapEntityCategory.Medical) || prefab.Tags.Contains("medical".ToIdentifier()));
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
            // 2.26.2: a mod's surgical kit went from the medbay to the armory with "other" things.
            return NtBridge.IsToolBag(prefab) ? Zone.Medical : Zone.None;
        }

        private static readonly Identifier DespawnContainer = "despawncontainer".ToIdentifier();
        private static readonly Identifier MobileContainerTag = "mobilecontainer".ToIdentifier();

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
                bool medical = item.Prefab.Identifier.Value.Contains("medical", StringComparison.OrdinalIgnoreCase) || item.HasTag(MedicalFabricatorTag);
                return (medical ? Zone.Medical : Zone.Workshop, 2);
            }
            if (item.GetComponent<Deconstructor>() != null) { return (Zone.Workshop, 2); }
            if (item.GetComponent<Reactor>() != null || item.GetComponent<Engine>() != null) { return (Zone.Engineering, 2); }
            if (item.GetComponent<Steering>() != null) { return (Zone.Bridge, 2); }
            if (item.GetComponent<DockingPort>() != null) { return (Zone.Airlock, 2); }
            if (item.GetComponent<ItemContainer>() == null) { return (Zone.None, 0); }
            if (AnyTag(item, MedicalBoxTags)) { return (Zone.Medical, 1); }
            if (AnyTag(item, DivingBoxTags)) { return (Zone.Airlock, 1); }
            if (AnyTag(item, WeaponBoxTags)) { return (Zone.Armory, 1); }
            return (Zone.None, 0);
        }

        /// <summary>The item carries one of the tags.</summary>
        private static bool AnyTag(Item item, Identifier[] tags)
        {
            foreach (var tag in tags) { if (item.HasTag(tag)) { return true; } }
            return false;
        }

        // The tags DeviceZone asks (made once: it is asked of every cabinet for every item put away).
        private static readonly Identifier MedicalFabricatorTag = "medicalfabricator".ToIdentifier();
        private static readonly Identifier[] MedicalBoxTags = { "medcontainer".ToIdentifier(), "toxcontainer".ToIdentifier() };
        private static readonly Identifier[] DivingBoxTags = { "divingsuitcontainer".ToIdentifier(), "oxygentankcontainer".ToIdentifier() };
        private static readonly Identifier[] WeaponBoxTags = { "weaponholder".ToIdentifier(), "securecontainer".ToIdentifier(), "ammoboxcontainer".ToIdentifier(), "railgunammocontainer".ToIdentifier() };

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
            holder == null || !IsSled(holder) && SpareHolder(holder.HasTag(RefuelableTag), holder.HasTag(Tags.DontTakeItems) || holder.HasTag(Tags.DontTakeItemsUnlessEmergency),
                IsStorageLike(holder), IsRefiller(holder, false), holder.GetComponent<Pickable>() != null);

        /// <summary>
        /// 2.26.2: a spare may be fetched out of this holder: what <see cref="HoldsSpares"/>, a crate too, or a toolbox, medical box or bag
        /// (five fetches skipped a tank in any of them, three jobs one in a box). In whose hands it is stays the caller's question, and
        /// what a spare is put INTO is HoldsSpares' alone.
        /// </summary>
        internal static bool MayTakeFrom(Item holder) => HoldsSpares(holder) || (holder.HasTag(MobileContainerTag) && !holder.HasTag(Tags.DontTakeItems) && !holder.HasTag(Tags.DontTakeItemsUnlessEmergency) && !IsSled(holder));

        private static readonly Identifier CrateTag = "crate".ToIdentifier();

        /// <summary>
        /// The shelf or pallet a crate sits on (fixed, its crates are shown and opened in place). Vanilla puts bought cargo into
        /// crates on these; a bot standing there can open the crate, so the crates on it are storage like any cabinet (they were
        /// skipped as "inside an inventory"; 2.26.2: those on a pallet still were, and its cargo was never sorted).
        /// </summary>
        internal static Item ShelfOf(Item item)
        {
            if (item?.ParentInventory?.Owner is not Item shelf || shelf.ParentInventory != null || !item.HasTag(CrateTag)) { return null; }
            return shelf.GetComponent<ItemContainer>() is ItemContainer c && !c.HideItems && !IsMobile(shelf) && IsStorageLike(shelf) ? shelf : null;
        }

        /// <summary>
        /// 2.22.7 (12-18, S7-7, &lt;HomeFixes cleanupcrates&gt;): vanilla's cleanup carries out of this crate what is put into it (tag
        /// allowcleanup): never one to put something into. 2.26.2: only while it stands on the floor, as vanilla asks (AIObjectiveCleanupItems.IsValidContainer).
        /// </summary>
        internal static bool EmptiedByCleanup(Item crate) => Fixes.CleanupCrates.On && crate.ParentInventory == null && crate.HasTag(Tags.AllowCleanup);

        /// <summary>
        /// A cabinet, locker, shelf or crate of our sub standing in a room, or a crate on a shelf (<see cref="ShelfOf"/>);
        /// not a device, not inside another inventory. The crew sub's only (other features ask this); the storage map
        /// uses <see cref="IsHomeStorage"/>.
        /// </summary>
        internal static bool IsStorage(Item item) => StorageAt(item, WorldState.IsCrewSub(item?.Submarine));

        /// <summary>
        /// <see cref="IsStorage"/> anywhere at home (the sub, and our station while it is joined), and real storage
        /// furniture only: nothing worn (a backpack or suit some mod tags as a container) and no carried kit (toolbox,
        /// medkit: "mobilecontainer").
        /// </summary>
        internal static bool IsHomeStorage(Item item) =>
            item != null && StorageAt(item, HomeScope.IsHome(item.Submarine)) && item.GetComponent<Wearable>() == null && !item.HasTag(MobileContainerTag);

        /// <summary>
        /// 2.26.2: a toolbox, a medical box or a pouch lying in a cabinet of home (eight empty ones with 60 slots took a slot each and
        /// were never used): storage for what fits it once the cabinets are full (<see cref="TakesOverflow"/>). Nothing worn,
        /// powered (an artifact case, a scooter) or cold, no duffel bag to be emptied, and nothing is ever gathered out of it.
        /// </summary>
        private static bool IsKit(Item item) =>
            item.HasTag(MobileContainerTag) && item.ParentInventory?.Owner is Item cabinet && cabinet.ParentInventory == null && IsHomeStorage(cabinet) &&
            item.GetComponent<ItemContainer>() != null && item.GetComponent<Wearable>() == null && item.GetComponent<Powered>() == null &&
            !IsSled(item) && !IsColdBox(item) && !item.HasTag(DespawnContainer) && !item.HasTag(Tags.DontTakeItems) && !item.NonInteractable && !HomeScope.NotOurs(item);

        private static bool StorageAt(Item item, bool home)
        {
            // 2.26.2: a mission's crate stands on the same pallet as ours: nothing is sorted out of it, nothing put in.
            if (item == null || !home || item.Removed || item.CurrentHull == null || HomeScope.NotOurs(item)) { return false; }
            if (item.ParentInventory != null && ShelfOf(item) == null) { return false; }
            // Decoration (a cabinet sprite nobody can open) isn't storage.
            if (item.NonInteractable || item.HiddenInGame) { return false; }
            if (item.GetComponent<ItemContainer>() == null) { return false; }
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
