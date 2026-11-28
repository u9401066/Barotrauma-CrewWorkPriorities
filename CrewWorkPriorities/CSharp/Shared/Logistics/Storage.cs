using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>Where a kind of item belongs aboard.</summary>
    internal enum Zone { None, Medical, Workshop, Engineering, Bridge, Airlock, Armory, Cargo }

    /// <summary>
    /// 分區收納 (zoned storage). Vanilla puts an item into the container with the best label (restricted to it 10,
    /// preferred 5, secondary 2, anything 1, fallback locker 0.5) times how close it is to the bot, so whatever has no
    /// label of its own ends up in the locker nearest to where the bot happened to be, and nobody finds it again.
    /// Here every storage container of our sub belongs to a zone by where it is: the room's name (medbay, engine room,
    /// command room, airlock, armory, cargo...), else the devices in its room (medical fabricator or medicine cabinet,
    /// fabricator or deconstructor, reactor or engine, nav terminal, diving lockers or docking port or a door to the
    /// sea, weapon holder or ammo shelf), else the nearest such device within <see cref="Settings.Range"/>.
    /// Items belong to a zone by their own category (any mod): medicine → medical, diving gear and oxygen → airlock,
    /// weapons and ammo → armory, tools, welding fuel and materials → workshop (near the fabricator), fuel and
    /// electrical parts → engineering. A managed bot putting something away (vanilla cleanup, tidying, unequipping)
    /// picks by label × zone × "same kind already in there" × fixed (not a loose crate) × distance: a label still wins,
    /// the zone decides among the unlabeled lockers, and inside the zone the one next to its device comes first.
    /// In peace an idle bot also takes one item that sits in another zone's container (not a labelled spot, not one a
    /// player put there this round) to its own zone, one move at a time for the whole crew.
    /// </summary>
    internal static class Storage
    {
        /// <summary>&lt;Storage&gt;: zoned storage and moving misplaced items back.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Reshelve = true;
            public static float ReshelvePriority = 12f;
            /// <summary>A container in a room without zone joins the nearest zone device this close (pixels; set in metres).</summary>
            public static float Range = 600f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Reshelve = r.Bool("reshelve", true);
                ReshelvePriority = r.Priority("reshelvepriority", 12f);
                Range = r.Float("range", 6f, 0f, 30f) * 100f;
            }
        }

        private static readonly string[] ZoneNames = { "未分區", "醫療區", "工作檯", "工程區", "主控室", "出入口", "軍械", "貨艙" };
        internal static string Name(Zone zone) => ZoneNames[(int)zone];

        private const double MapInterval = 60.0;
        private const double ScanInterval = 30.0;
        private const double MoveTimeout = 120.0;
        private const double SkipTime = 1200.0;
        private const double DecisionLogHold = 60.0;
        /// <summary>A move is only worth it when the target scores at least this many times the current container.</summary>
        private const float MoveGain = 2f;

        private sealed class Box
        {
            public Item Item;
            public ItemContainer Container;
            public Zone Zone;
            /// <summary>1 next to the zone's device, down to 0.7 far from it.</summary>
            public float Near = 1f;
            public string Why;
            public bool Mobile;
        }

        private sealed class Anchor
        {
            public Zone Zone;
            public Hull Hull;
            public Vector2 Pos;
            /// <summary>3 room name, 2 device, 1 labelled container / door to the sea.</summary>
            public int Rank;
            public string Name;
        }

        private sealed class Move
        {
            public Character Bot;
            public AIObjectiveMoveItem Objective;
            public Item Item;
            public Box From, To;
            public Zone Want;
            public double Started;
            /// <summary>Taking a spent tank/cell to a shelf or dock, not a zone move.</summary>
            public bool Refill;
            /// <summary>Taking a topped-up one off a full shelf/dock to make room for a spent one.</summary>
            public bool Rotate;
        }

        private static readonly Dictionary<Item, Box> boxes = new Dictionary<Item, Box>();
        private static readonly List<Anchor> anchors = new List<Anchor>();
        private static readonly Dictionary<ItemPrefab, Zone> itemZones = new Dictionary<ItemPrefab, Zone>();
        private static readonly Dictionary<Item, double> skip = new Dictionary<Item, double>();
        /// <summary>Items a player put into a container this round: left where they are.</summary>
        private static readonly Dictionary<Item, double> placedByPlayer = new Dictionary<Item, double>();
        private static readonly Dictionary<Item, double> decisionLogged = new Dictionary<Item, double>();
        /// <summary>On an item a player put into a storage container: saved with the sub, so it holds across rounds.</summary>
        private static readonly Identifier PlacedTag = "cwpplayerplaced".ToIdentifier();
        private static Submarine mapSub;
        private static double mapUntil = double.NegativeInfinity;
        private static double nextScan;
        private static Move move;
        private static int zoned, moved, failedMoves, refills;

        public static void Reset()
        {
            boxes.Clear();
            anchors.Clear();
            itemZones.Clear();
            skip.Clear();
            placedByPlayer.Clear();
            decisionLogged.Clear();
            mapSub = null;
            mapUntil = double.NegativeInfinity;
            nextScan = 0;
            move = null;
            zoned = moved = failedMoves = refills = 0;
        }

        // ---------------- what belongs where ----------------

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
            if (facts?.IsMedicine == true || category.HasFlag(MapEntityCategory.Medical) || prefab.Tags.Contains("medical".ToIdentifier())) { return Zone.Medical; }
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

        /// <summary>A cabinet, locker, shelf or crate of our sub standing in a room (not a device, not inside an inventory).</summary>
        /// <summary>Tagged as storage (cabinet, locker, crate, shelf), wherever it is (a crate inside a cabinet too).</summary>
        internal static bool IsStorageLike(Item item) => item != null && StorageTags.Any(item.HasTag);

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

        // ---------------- the map ----------------

        private static void EnsureMap(double now)
        {
            var sub = Submarine.MainSub;
            if (sub == mapSub && now < mapUntil) { return; }
            mapSub = sub;
            mapUntil = now + MapInterval;
            boxes.Clear();
            anchors.Clear();
            if (sub == null) { return; }
            foreach (var hull in Hull.HullList)
            {
                if (!WorldState.IsCrewSub(hull.Submarine)) { continue; }
                var zone = RoomZone(hull);
                if (zone != Zone.None) { anchors.Add(new Anchor { Zone = zone, Hull = hull, Pos = hull.WorldPosition, Rank = 3, Name = HullName(hull) }); }
            }
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.CurrentHull == null || item.ParentInventory != null || !WorldState.IsCrewSub(item.Submarine)) { continue; }
                var (zone, rank) = DeviceZone(item);
                if (zone != Zone.None) { anchors.Add(new Anchor { Zone = zone, Hull = item.CurrentHull, Pos = item.WorldPosition, Rank = rank, Name = AnchorName(item) }); }
            }
            foreach (var door in Door.DoorList)
            {
                if (door?.Item == null || door.Item.Removed || !WorldState.IsCrewSub(door.Item.Submarine)) { continue; }
                var gap = door.LinkedGap;
                if (gap == null || gap.IsRoomToRoom) { continue; }
                var hull = gap.linkedTo.OfType<Hull>().FirstOrDefault();
                if (hull != null) { anchors.Add(new Anchor { Zone = Zone.Airlock, Hull = hull, Pos = door.Item.WorldPosition, Rank = 1, Name = "通往海裡的門" }); }
            }
            foreach (var item in Item.ItemList)
            {
                if (!IsStorage(item)) { continue; }
                var box = new Box
                {
                    Item = item,
                    Container = item.GetComponent<ItemContainer>(),
                    // A crate on a shelf stays put like a cabinet.
                    Mobile = item.GetComponent<Pickable>() != null && item.ParentInventory == null
                };
                Place(box);
                boxes[item] = box;
            }
            int count = boxes.Values.Count(b => b.Zone != Zone.None);
            if (count != zoned && Config.IsAuthority)
            {
                zoned = count;
                DebugConsole.NewMessage($"[CWP 收納] 分區：{ZoneCounts()}（cwp_storage 看每個櫃子）", Color.LightBlue);
            }
        }

        private static void Place(Box box)
        {
            var hull = box.Item.CurrentHull;
            var pos = box.Item.WorldPosition;
            var here = anchors.Where(a => a.Hull == hull).ToList();
            Anchor best = here
                .OrderByDescending(a => a.Rank)
                .ThenBy(a => Vector2.DistanceSquared(a.Pos, pos))
                .FirstOrDefault();
            if (best != null)
            {
                box.Zone = best.Zone;
                box.Why = best.Rank == 3 ? $"房間：{best.Name}" : $"同房間有{best.Name}";
            }
            else if (Settings.Range > 0f)
            {
                // A room without zone: the nearest device (not a whole room) close by.
                best = anchors
                    .Where(a => a.Rank < 3 && a.Hull?.Submarine == hull.Submarine && Vector2.DistanceSquared(a.Pos, pos) <= Settings.Range * Settings.Range)
                    .OrderBy(a => Vector2.DistanceSquared(a.Pos, pos))
                    .FirstOrDefault();
                if (best != null)
                {
                    box.Zone = best.Zone;
                    box.Why = $"靠近{best.Name}（{Vector2.Distance(best.Pos, pos) / 100f:0} 公尺）";
                }
            }
            if (box.Zone == Zone.None) { return; }
            var device = anchors
                .Where(a => a.Zone == box.Zone && a.Rank < 3 && a.Hull?.Submarine == hull.Submarine)
                .Select(a => Vector2.Distance(a.Pos, pos))
                .DefaultIfEmpty(0f)
                .Min();
            box.Near = MathHelper.Clamp(1f - Math.Max(0f, device - 200f) / 1500f, 0.7f, 1f);
        }

        private static string ZoneCounts()
        {
            var parts = new List<string>();
            for (var zone = Zone.Medical; zone <= Zone.Cargo; zone++)
            {
                int n = boxes.Values.Count(b => b.Zone == zone);
                if (n > 0) { parts.Add($"{Name(zone)} {n}"); }
            }
            int none = boxes.Values.Count(b => b.Zone == Zone.None);
            parts.Add($"未分區 {none}");
            return string.Join("、", parts) + " 個櫃子";
        }

        /// <summary>The medbay (else the room with the medical fabricator or medicine cabinet) nearest to <paramref name="pos"/>.</summary>
        internal static Hull MedicalHull(Vector2 pos)
        {
            EnsureMap(Timing.TotalTime);
            return anchors
                .Where(a => a.Zone == Zone.Medical && a.Hull != null && !a.Hull.Removed)
                .OrderByDescending(a => a.Rank)
                .ThenBy(a => Vector2.DistanceSquared(a.Pos, pos))
                .Select(a => a.Hull)
                .FirstOrDefault();
        }

        // ---------------- choosing a container ----------------

        /// <summary>Vanilla's label score for putting <paramref name="item"/> into <paramref name="container"/> (0 = can't).</summary>
        private static float Label(ItemContainer container, Item item, Character character)
        {
            if (container == null || !container.Item.HasAccess(character) || !container.Inventory.CanBePut(item)) { return 0f; }
            var root = container.Item.RootContainer ?? container.Item;
            if (root.GetComponent<Fabricator>() != null || root.GetComponent<Deconstructor>() != null) { return 0f; }
            if (!container.ShouldBeContained(item, out bool restricted)) { return 0f; }
            if (restricted) { return 10f; }
            if (item.IsContainerPreferred(container, out bool defined, out bool secondary)) { return !defined ? 1f : secondary ? 2f : 5f; }
            if (defined) { return container.Item.HasTag(Tags.FallbackLocker) ? 0.5f : 0f; }
            return 1f;
        }

        /// <summary>The label of the container an item already sits in (no room needed: it's in there).</summary>
        private static float LabelHere(ItemContainer container, Item item)
        {
            if (container == null || !container.ShouldBeContained(item, out bool restricted)) { return 0f; }
            if (restricted) { return 10f; }
            if (item.IsContainerPreferred(container, out bool defined, out bool secondary)) { return !defined ? 1f : secondary ? 2f : 5f; }
            if (defined) { return container.Item.HasTag(Tags.FallbackLocker) ? 0.5f : 0f; }
            return 1f;
        }

        private static float ZoneFactor(Box box, Zone want)
        {
            var have = box?.Zone ?? Zone.None;
            if (want == Zone.None) { return have == Zone.None ? 1f : 0.8f; }
            if (have == want) { return 4f * box.Near; }
            if (Fallback(want, have)) { return 2f; }
            return have == Zone.None ? 1f : 0.5f;
        }

        /// <summary>The same item already in there (stacks, and that's where people look), else the same zone's things.</summary>
        private static float KindFactor(ItemContainer container, Item item, Zone want)
        {
            bool sameZone = false, other = false;
            foreach (var it in container.Inventory.AllItems)
            {
                if (it == item) { continue; }
                if (it.Prefab == item.Prefab) { return 2f; }
                if (want != Zone.None && ZoneOf(it.Prefab) == want) { sameZone = true; }
                else { other = true; }
            }
            if (sameZone) { return 1.5f; }
            return other && want != Zone.None ? 0.7f : 1f;
        }

        private static Box BoxOf(Item container)
        {
            var root = container.RootContainer ?? container;
            return boxes.TryGetValue(root, out var box) ? box : null;
        }

        /// <summary>What vanilla's search would accept as a container to walk to.</summary>
        private static bool Searchable(Item i, Character character, Item item, IEnumerable<Item> ignored)
        {
            if (i == item || i.RootContainer == item || i.Removed || i.Illegitimate) { return false; }
            // A duffel bag left on the floor is to be emptied (the floor sweep does), never filled.
            if (i.HasTag(DespawnContainer) || (i.RootContainer?.HasTag(DespawnContainer) ?? false)) { return false; }
            if (!i.IsInteractable(character) || (ignored != null && ignored.Contains(i))) { return false; }
            if (i.Submarine == null || !character.IsAllowedToInteractWithItemsOnSub(i.Submarine) || i.CurrentHull == null || i.Condition <= 0f) { return false; }
            var sub = item.Submarine ?? character.Submarine;
            if (sub != null && !sub.IsEntityFoundOnThisSub(i, includingConnectedSubs: true)) { return false; }
            if (character.IsItemTakenBySomeoneElse(i)) { return false; }
            var owner = i.GetRootInventoryOwner();
            if (owner is Character) { return false; }
            return owner is not Item ownerItem || ownerItem.IsInteractable(character);
        }

        private static float Score(Item container, ItemContainer component, Item item, Character character, Zone want, bool withDistance)
        {
            float label = Label(component, item, character);
            if (label <= 0f) { return 0f; }
            var box = BoxOf(container);
            float score = label * ZoneFactor(box, want) * KindFactor(component, item, want) * (box?.Mobile == true ? 0.5f : 1f) * RefillFactor(container, item);
            if (withDistance)
            {
                var root = container.GetRootInventoryOwner() ?? container;
                score *= AIObjective.GetDistanceFactor(character.WorldPosition, root.WorldPosition, 0f, 5f, 10000f);
            }
            return score;
        }

        /// <summary>
        /// Prefix of the static <see cref="HumanAIController.FindSuitableContainer(Character, Item, List{Item}, ref int, out Item)"/>
        /// (vanilla cleanup, tidying and unequipping all go through it): for managed bots aboard our sub the zone decides
        /// among the containers vanilla would accept. Picks at once instead of vanilla's 100 items per frame.
        /// </summary>
        public static bool FindContainerPrefix(Character character, Item containableItem, List<Item> ignoredItems, ref int itemIndex, ref Item suitableContainer, ref bool __result)
        {
            try
            {
                if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority || character == null || containableItem == null) { return true; }
                if (!Config.IsManagedBot(character) || character.AIController is not HumanAIController ai || !WorldState.IsCrewSub(character.Submarine)) { return true; }
                double now = Timing.TotalTime;
                var want = ZoneOf(containableItem.Prefab);
                var best = Pick(character, containableItem, ignoredItems, out bool loose);
                if (best == null) { return true; }
                // Through Compat: FindPath's signature differs between the game LuaCs compiles against and the one running.
                if (Compat.FindPath(ai.PathSteering?.PathFinder, character.SimPosition, Submarine.GetRelativeSimPosition(character, best), character.Submarine,
                    "CWP storage", node => node.Waypoint.CurrentHull != null, character.CurrentHull) is SteeringPath path && path.Unreachable)
                {
                    ignoredItems?.Add(best);
                    itemIndex = 0;
                    suitableContainer = null;
                    __result = false;
                    return false;
                }
                suitableContainer = best;
                __result = true;
                if (containableItem.HasTag(PlacedTag)) { containableItem.RemoveTag(PlacedTag); }
                LogDecision(character, containableItem, best, want, now, loose);
                return false;
            }
            catch (Exception e)
            {
                Patches.Log("Storage.FindContainer", e);
                return true;
            }
        }

        /// <summary>Where a managed bot would put the item away (its zone's labelled spot first, else a general cabinet); null if nowhere.</summary>
        internal static Item ContainerFor(Character character, Item item, List<Item> ignored = null) =>
            Settings.Enabled && character != null && item != null ? Pick(character, item, ignored, out _) : null;

        private static Item Pick(Character character, Item containableItem, List<Item> ignoredItems, out bool loose)
        {
            EnsureMap(Timing.TotalTime);
            var want = ZoneOf(containableItem.Prefab);
            Item best = null;
            float bestScore = 0f;
            foreach (var i in Item.ContainerItems)
            {
                if (i.GetComponent<ItemContainer>() is not ItemContainer component || !Searchable(i, character, containableItem, ignoredItems)) { continue; }
                float score = Score(i, component, containableItem, character, want, withDistance: true);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = i;
                }
            }
            // Nothing its labels accept (its own cabinets locked, full or missing on this sub): vanilla would drop it on
            // the floor or give up. Any general cabinet of ours that physically takes it, the item's zone first.
            loose = false;
            if (best == null)
            {
                foreach (var box in boxes.Values)
                {
                    if (!Searchable(box.Item, character, containableItem, ignoredItems)) { continue; }
                    float score = LooseScore(box, containableItem, character, want);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = box.Item;
                        loose = true;
                    }
                }
            }
            return best;
        }

        /// <summary>
        /// A general cabinet (not a device, not a gun rack or suit locker meant for something else) that takes the item
        /// although its labels don't list it: a tenth of a labelled spot, by zone, kind and distance.
        /// </summary>
        private static float LooseScore(Box box, Item item, Character character, Zone want)
        {
            var component = box.Container;
            if (component == null || box.Item.Removed || !box.Item.HasAccess(character) || !component.Inventory.CanBePut(item)) { return 0f; }
            if (!component.ShouldBeContained(item, out _)) { return 0f; }
            var (deviceZone, _) = DeviceZone(box.Item);
            if (deviceZone != Zone.None && deviceZone != want) { return 0f; }
            float score = 0.1f * ZoneFactor(box, want) * KindFactor(component, item, want) * (box.Mobile ? 0.5f : 1f) * RefillFactor(box.Item, item);
            return score * AIObjective.GetDistanceFactor(character.WorldPosition, box.Item.WorldPosition, 0f, 5f, 10000f);
        }

        private static void LogDecision(Character character, Item item, Item container, Zone want, double now, bool loose = false)
        {
            if (decisionLogged.TryGetValue(item, out double last) && now - last < DecisionLogHold) { return; }
            if (decisionLogged.Count > 512) { decisionLogged.Clear(); }
            decisionLogged[item] = now;
            var box = BoxOf(container);
            string zone = box == null || box.Zone == Zone.None ? "未分區" : Name(box.Zone);
            string kind = want == Zone.None ? "" : $"（屬於{Name(want)}）";
            string refill = NeedsRefill(item, out bool battery) && IsRefiller(container, battery) ? (battery ? "，去充電" : "，去充氣") : "";
            string why = loose ? "，它專用的櫃子都滿了或打不開，先放一般櫃子" : "";
            DebugConsole.NewMessage($"[CWP 收納] {character.Name} 要收 {item.Name}{kind} → {container.Name} @ {HullName(container.CurrentHull)}（{zone}{refill}{why}）", Color.LightGreen);
        }

        // ---------------- player placements ----------------

        /// <summary>Postfix of ItemInventory.TryPutItem (both overloads): a player put it there on purpose.</summary>
        public static void PlayerPutPostfix(ItemInventory __instance, Item item, Character user, bool __result)
        {
            try
            {
                if (!__result || item == null || user == null || !user.IsPlayer || !Config.IsAuthority) { return; }
                var container = __instance?.Container?.Item;
                if (container == null || !IsStorage(container.RootContainer ?? container)) { return; }
                if (placedByPlayer.Count > 2048) { placedByPlayer.Clear(); }
                placedByPlayer[item] = Timing.TotalTime;
                if (!item.HasTag(PlacedTag)) { item.AddTag(PlacedTag); }
            }
            catch (Exception e) { Patches.Log("Storage.PlayerPut", e); }
        }

        // ---------------- moving misplaced items ----------------

        /// <summary>
        /// Called from the bot's restock pass after tidying found nothing: one misplaced item to its zone, at the reshelve
        /// priority (below every task in <paramref name="above"/>), only in peace and only one move at a time crew-wide.
        /// </summary>
        internal static bool TryReshelve(AIObjectiveManager manager, Character character, float above, double now)
        {
            if (!Settings.Enabled || !Settings.Reshelve || !Config.Enabled || Settings.ReshelvePriority <= above) { return false; }
            if (move != null || now < nextScan) { return false; }
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded) { return false; }
            if (!WorldState.IsAvailable(character) || character.CurrentHull == null || !WorldState.IsCrewSub(character.Submarine)) { return false; }
            if (character.Inventory is not CharacterInventory inv || !HasFreeSlot(inv) || DivingGear.OrderKeepsGear(manager)) { return false; }
            var current = manager.CurrentObjective;
            if (current != null && current is not AIObjectiveIdle && current.Priority >= Settings.ReshelvePriority) { return false; }
            nextScan = now + ScanInterval;
            EnsureMap(now);
            var job = FindMisplaced(character, now);
            if (job == null) { return false; }
            var objective = new AIObjectiveMoveItem(character, job.Item, manager, null, job.To.Container)
            {
                TakeWholeStack = true,
                // Can't put it in: the bot keeps it and tidies it away later (never left on the floor).
                DropIfFails = false,
                Equip = false
            };
            job.Objective = objective;
            job.Bot = character;
            job.Started = now;
            move = job;
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Stow, $"歸位{job.Item.Name}", Settings.ReshelvePriority, Cond.Peace));
            if (job.Rotate)
            {
                DebugConsole.NewMessage($"[CWP 收納] 騰位：{character.Name} 把充好的 {job.Item.Name} 從 {job.From.Item.Name} 拿到 {job.To.Item.Name} @ {HullName(job.To.Item.CurrentHull)}，空出位置給沒電/沒氣的", Color.LightBlue);
                return true;
            }
            if (job.Refill)
            {
                DebugConsole.NewMessage($"[CWP 收納] {job.To.Why}：{character.Name} 把 {job.Item.Name}（剩 {job.Item.ConditionPercentage:0}%）從 {job.From.Item.Name} @ {HullName(job.From.Item.CurrentHull)} " +
                    $"拿到 {job.To.Item.Name} @ {HullName(job.To.Item.CurrentHull)}", Color.LightBlue);
                Speech.Say(character, Talk.Chatter, Topic.Tidy, $"{job.Item.Name}快沒了，拿去{job.To.Why}。", "cwprefill", 300f);
                return true;
            }
            DebugConsole.NewMessage($"[CWP 收納] 歸位：{character.Name} 把 {job.Item.Name}（屬於{Name(job.Want)}）從 {job.From.Item.Name} @ {HullName(job.From.Item.CurrentHull)}（{Name(job.From.Zone)}）" +
                $"搬到 {job.To.Item.Name} @ {HullName(job.To.Item.CurrentHull)}（{Name(job.To.Zone)}，{job.To.Why}）", Color.LightBlue);
            Speech.Say(character, Talk.Chatter, Topic.Tidy, $"{job.Item.Name}放錯地方了，我拿回{Name(job.Want)}。", "cwpreshelve", 300f);
            return true;
        }

        private static bool HasFreeSlot(CharacterInventory inv)
        {
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { return true; }
            }
            return false;
        }

        /// <summary>Tank shelves, oxygen generators and charging docks of our sub (any mod using vanilla's tags).</summary>
        internal static IEnumerable<Item> Refillers(bool battery) =>
            Item.ContainerItems.Where(i => !i.Removed && IsRefiller(i, battery) && i.CurrentHull != null && WorldState.IsCrewSub(i.Submarine));

        /// <summary>The nearest shelf/dock of the right kind with room for <paramref name="item"/> that the bot may use.</summary>
        internal static Item NearestRefiller(Item item, bool battery, Character character, Vector2 from)
        {
            Item best = null;
            float bestDistance = float.MaxValue;
            foreach (var refiller in Refillers(battery))
            {
                var container = refiller.GetComponent<ItemContainer>();
                if (container == null || !refiller.HasAccess(character) || !refiller.IsInteractable(character) || !container.Inventory.CanBePut(item)) { continue; }
                if (!container.ShouldBeContained(item, out _)) { continue; }
                float distance = Vector2.DistanceSquared(from, refiller.WorldPosition);
                if (distance >= bestDistance) { continue; }
                bestDistance = distance;
                best = refiller;
            }
            return best;
        }

        /// <summary>A spent tank or cell lying in a cabinet: to the nearest shelf or dock that tops it up.</summary>
        private static Move FindRefill(Character character, double now)
        {
            Move best = null;
            float bestDistance = float.MaxValue;
            foreach (var from in boxes.Values)
            {
                if (from.Item.Removed || from.Item.HasTag("securecontainer".ToIdentifier()) || !from.Item.HasAccess(character) || !from.Item.IsInteractable(character)) { continue; }
                foreach (var item in from.Container.Inventory.AllItems)
                {
                    if (!NeedsRefill(item, out bool battery) || item.ConditionPercentage >= RefillTripBelow || IsRefiller(from.Item, battery) || !Movable(item, character, now)) { continue; }
                    float distance = Vector2.Distance(character.WorldPosition, from.Item.WorldPosition);
                    if (distance >= bestDistance) { continue; }
                    var refiller = NearestRefiller(item, battery, character, from.Item.WorldPosition);
                    if (refiller == null)
                    {
                        // Every shelf/dock is full, of topped-up ones nobody took: one of those goes into this cabinet,
                        // and the spent one takes its place on the next round.
                        if (MakeRoom(item, battery, from, character, now) is Move rotate)
                        {
                            bestDistance = distance;
                            best = rotate;
                            break;
                        }
                        continue;
                    }
                    bestDistance = distance;
                    var want = ZoneOf(item.Prefab);
                    best = new Move
                    {
                        Item = item,
                        From = from,
                        To = new Box { Item = refiller, Container = refiller.GetComponent<ItemContainer>(), Zone = BoxOf(refiller)?.Zone ?? want, Why = battery ? "充電" : "充氣" },
                        Want = want,
                        Refill = true
                    };
                    break;
                }
            }
            return best;
        }

        /// <summary>A topped-up tank/cell on a full shelf/dock of the right kind, to the cabinet the spent one waits in.</summary>
        private static Move MakeRoom(Item spent, bool battery, Box cabinet, Character character, double now)
        {
            foreach (var refiller in Refillers(battery))
            {
                var container = refiller.GetComponent<ItemContainer>();
                if (container?.Inventory == null || !refiller.HasAccess(character) || !refiller.IsInteractable(character)) { continue; }
                if (!container.ShouldBeContained(spent, out _)) { continue; }
                var full = container.Inventory.AllItems.FirstOrDefault(i => Storage.IsRefillable(i, out bool kind) && kind == battery && i.ConditionPercentage >= 99f && Movable(i, character, now));
                if (full == null || !cabinet.Container.Inventory.CanBePut(full)) { continue; }
                return new Move
                {
                    Item = full,
                    From = new Box { Item = refiller, Container = container, Zone = BoxOf(refiller)?.Zone ?? Zone.None },
                    To = cabinet,
                    Want = ZoneOf(full.Prefab),
                    Rotate = true
                };
            }
            return null;
        }

        private static Move FindMisplaced(Character character, double now)
        {
            // Topping up spent tanks and cells comes first: the next one to grab one gets a full one.
            if (FindRefill(character, now) is Move refill) { return refill; }
            Move best = null;
            float bestDistance = float.MaxValue;
            foreach (var from in boxes.Values)
            {
                if (from.Zone == Zone.None || from.Item.Removed || from.Item.HasTag("securecontainer".ToIdentifier()) || !from.Item.HasAccess(character)) { continue; }
                if (!from.Item.IsInteractable(character)) { continue; }
                foreach (var item in from.Container.Inventory.AllItems.ToList())
                {
                    var want = ZoneOf(item.Prefab);
                    if (want == Zone.None || want == from.Zone || Fallback(want, from.Zone)) { continue; }
                    if (!Movable(item, character, now)) { continue; }
                    // A labelled spot (the item's own cabinet type) is right wherever it is.
                    if (LabelHere(from.Container, item) >= 5f) { continue; }
                    float distance = Vector2.Distance(character.WorldPosition, from.Item.WorldPosition);
                    if (distance >= bestDistance) { continue; }
                    float currentScore = ZoneFactor(from, want) * KindFactor(from.Container, item, want) * Math.Max(LabelHere(from.Container, item), 0.5f);
                    var to = BestTarget(item, character, want, currentScore * MoveGain);
                    if (to == null) { continue; }
                    bestDistance = distance;
                    best = new Move { Item = item, From = from, To = to, Want = want };
                }
            }
            return best;
        }

        private static bool Movable(Item item, Character character, double now)
        {
            if (item.Removed || item.Illegitimate || item.IgnoreByAI(character) || !item.IsInteractable(character)) { return false; }
            if (skip.TryGetValue(item, out double until) && now < until) { return false; }
            if (placedByPlayer.ContainsKey(item) || item.HasTag(PlacedTag)) { return false; }
            if (Precious.HasHome(item) || Armory.IsIssued(item)) { return false; }
            // Turret ammo has its own shelves and its own keeper (AmmoStock).
            if (ItemCatalog.Of(item)?.TurretAmmo == true) { return false; }
            return true;
        }

        private static Box BestTarget(Item item, Character character, Zone want, float minScore)
        {
            Box best = null;
            float bestScore = minScore;
            foreach (var box in boxes.Values)
            {
                if (box.Zone != want || box.Mobile || box.Item.Removed || !box.Item.IsInteractable(character)) { continue; }
                float score = Score(box.Item, box.Container, item, character, want, withDistance: false);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = box;
                }
            }
            return best;
        }

        /// <summary>Once per second (world state refresh): the move under way finished, failed or timed out.</summary>
        internal static void Update()
        {
            if (move == null) { return; }
            double now = Timing.TotalTime;
            var job = move;
            var manager = (job.Bot?.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && manager.Objectives.Contains(job.Objective) && !job.Objective.Abandon && job.Bot.IsBot && WorldState.IsAvailable(job.Bot);
            if (running && now - job.Started < MoveTimeout) { return; }
            if (running) { manager.Objectives.Remove(job.Objective); }
            move = null;
            if (job.Item.Removed) { return; }
            if (job.Item.Container == job.To.Item || job.Item.RootContainer == job.To.Item)
            {
                moved++;
                if (job.Refill) { refills++; }
                DebugConsole.NewMessage($"[CWP 收納] 歸位完成：{job.Item.Name} → {job.To.Item.Name} @ {HullName(job.To.Item.CurrentHull)}（{Name(job.To.Zone)}）", Color.LightGreen);
                return;
            }
            failedMoves++;
            // Left on the floor: the floor sweep picks it up (no 20-minute wait); in a cabinet or on the bot: leave it a while.
            bool floor = job.Item.ParentInventory == null;
            if (!floor) { skip[job.Item] = now + SkipTime; }
            string where = job.Item.GetRootInventoryOwner() == job.Bot ? "還在身上，之後收好" : job.Item.Container != null ? $"在 {job.Item.Container.Name}" : "放在地上";
            DebugConsole.NewMessage($"[CWP 收納] 歸位沒完成：{job.Bot?.Name} / {job.Item.Name}（{where}）→ {(floor ? "交給地板巡查收" : "20 分鐘內不再搬它")}", Color.Orange);
        }

        // ---------------- reports ----------------

        public static string Summary()
        {
            if (!Settings.Enabled) { return "分區收納：關閉"; }
            if (mapSub == null) { return "分區收納：還沒建立（回合中第一次收東西時建立）"; }
            string current = move == null ? "" : $"｜進行中：{move.Bot?.Name} 搬 {move.Item.Name} → {Name(move.To.Zone)}";
            return $"分區收納：{ZoneCounts()}｜歸位 {moved} 次（其中送去充電/充氣 {refills}）、沒完成 {failedMoves} 次{(Settings.Reshelve ? "" : "（歸位關閉）")}{current}";
        }

        /// <summary>cwp_storage: every storage container by zone, why it's there and what's in it.</summary>
        public static string Report()
        {
            if (!Config.IsAuthority) { return "[CWP] 只有主機端能看分區（請在 server 主控台執行）"; }
            mapUntil = double.NegativeInfinity;
            EnsureMap(Timing.TotalTime);
            var sb = new StringBuilder();
            sb.AppendLine($"[CWP] 分區收納：{ZoneCounts()}（範圍 {Settings.Range / 100f:0} 公尺；歸位 {(Settings.Reshelve ? "開" : "關")}）");
            foreach (var group in boxes.Values.GroupBy(b => b.Zone).OrderBy(g => g.Key == Zone.None ? 99 : (int)g.Key))
            {
                sb.AppendLine($"== {Name(group.Key)}");
                foreach (var box in group.OrderBy(b => HullName(b.Item.CurrentHull)))
                {
                    var contents = box.Container.Inventory.AllItems.GroupBy(i => i.Name).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key).Take(8).ToList();
                    var wrong = box.Zone == Zone.None ? 0 : box.Container.Inventory.AllItems.Count(i => ZoneOf(i.Prefab) is Zone z && z != Zone.None && z != box.Zone && !Fallback(z, box.Zone));
                    sb.AppendLine($"  {box.Item.Name} @ {HullName(box.Item.CurrentHull)}{(box.Mobile ? "（可移動）" : "")}" +
                        $"{(box.Why != null ? $"｜{box.Why}" : "")}｜{(contents.Count == 0 ? "空" : string.Join("、", contents))}{(wrong > 0 ? $"｜放錯 {wrong}" : "")}");
                }
            }
            return sb.ToString();
        }
    }
}
