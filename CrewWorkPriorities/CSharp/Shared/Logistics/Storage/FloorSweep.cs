using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 地板巡查 (floor sweep). Vanilla cleanup only picks up items that list a preferred container (most modded items
    /// don't), only with a free backpack slot or free hands, and never empties the duffel bags that new hires and
    /// benched crew leave on the floor; what a failed move drops stays there. Here, in peace, a free managed bot takes
    /// one item that has lain on our sub's floor for a while (or one thing out of a duffel bag) to where storage puts
    /// it (<see cref="Storage.HomeFor"/>), carried there by a move of our own (2.20.7; vanilla's cleanup failed 89 of 141
    /// trips). Turret ammo is left to the ammo keeper, wired or attached things, rooms on fire or flooded, and items another
    /// bot is already carrying are skipped. A kind with no cabinet at a place waits as a kind; an item nobody could pick up
    /// is retried later and later; being called away is no failure (FloorSweep.Trips.cs).
    /// </summary>
    internal static partial class FloorSweep
    {
        internal static Module Register() => new Module("地板巡查")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("FloorSweep", Settings.Load) },
            Patches = p =>
            {
                // What the sweep keeps failing on, vanilla's cleanup leaves alone too.
                p.Patch(typeof(AIObjectiveCleanupItems), nameof(AIObjectiveCleanupItems.IsValidTarget), typeof(FloorSweep), postfix: nameof(CleanupTargetPostfix),
                    args: new[] { typeof(Item), typeof(Character), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
                // 2.22.1 (stationtidy): each cleanup attempt's start and give-up, to find the spin (FloorSweep.Harbor.cs).
                p.Patch(typeof(AIObjectiveCleanupItems), nameof(AIObjectiveCleanupItems.ObjectiveConstructor), typeof(FloorSweep), postfix: nameof(CleanupStartPostfix));
                p.Patch(typeof(AIObjective), nameof(AIObjective.OnAbandon), typeof(FloorSweep), postfix: nameof(CleanupAbandonPostfix));
            }
        };

        /// <summary>&lt;FloorSweep&gt;: free bots put away what lies on the floor (and empty duffel bags).</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Priority = 35f;
            /// <summary>Seconds an item lies on the floor before it counts (not just put down for a moment).</summary>
            public static float Settle = 20f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 35f);
                Settle = r.Float("settle", 20f, 0f, 600f);
            }
        }

        private const double ScanInterval = 4.0;
        private const int MaxJobs = 3;
        /// <summary>Items of one kind failing this often in a row: that kind is left alone for a while (pet droppings that break when picked up...).</summary>
        private const int PrefabFailLimit = 3;
        private const double PrefabSkip = 1200.0;
        private const double JobTimeout = 120.0;
        private const double QuickFail = 2.0;
        private const double FailBackoff = 180.0;
        private const double MaxBackoff = 1800.0;
        private const double ReportInterval = 120.0;
        private static readonly Identifier DespawnContainer = "despawncontainer".ToIdentifier();

        private sealed class Job
        {
            public Character Bot;
            public Item Item;
            public Item Bag;
            public AIObjective Objective;
            /// <summary>The cabinet it goes to (null for an obstacle with no cabinet).</summary>
            public Item Target;
            public double Started;
            public string From;
            /// <summary>Carrying off something that blocked the way: picked up is good enough.</summary>
            public bool Obstacle;
        }

        private static readonly List<Job> jobs = new List<Job>();
        private static readonly Dictionary<Item, double> looseSince = new Dictionary<Item, double>();
        private static readonly Dictionary<Item, (double Until, int Failures)> skip = new Dictionary<Item, (double, int)>();
        /// <summary>Due: on the floor long enough (or in a duffel bag on the floor).</summary>
        private static readonly List<Item> due = new List<Item>();
        private static readonly Dictionary<ItemPrefab, (int Failures, double Until)> prefabFails = new Dictionary<ItemPrefab, (int, double)>();
        /// <summary>Due items no cabinet has room for (the suit lockers full, say): told apart in the report.</summary>
        private static readonly HashSet<Item> noRoom = new HashSet<Item>();
        /// <summary>Kinds of item with no cabinet at a place, until when: one wait per kind and place, not per item.</summary>
        private static readonly Dictionary<(ItemPrefab, HomePlace), double> noPlace = new Dictionary<(ItemPrefab, HomePlace), double>();
        private static double nextScan, nextReport;
        private static int swept, failed;

        public static void Reset()
        {
            jobs.Clear();
            looseSince.Clear();
            skip.Clear();
            due.Clear();
            // What couldn't be stowed last round gets one try in the new one, not three (2.20.3: the same skins and nests
            // cost three trips each at the start of every round).
            foreach (var prefab in prefabFails.Keys.ToList())
            {
                if (prefabFails[prefab].Failures >= PrefabFailLimit) { prefabFails[prefab] = (PrefabFailLimit - 1, 0.0); }
                else { prefabFails.Remove(prefab); }
            }
            noRoom.Clear();
            noPlace.Clear();
            nextScan = nextReport = 0.0;
            swept = failed = 0;
            ResetHarbor();
        }

        // ---------------------------------------------------------------- scan and settle

        /// <summary>From the per-bot tick; scans the floor every few seconds and settles finished trips.</summary>
        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            Settle(now);
            if (now < nextScan) { return; }
            nextScan = now + ScanInterval;
            due.Clear();
            stationDue.Clear();
            ScanHarbor(now);
            // 2.22.1 (stationtidy): docked at home, the station's loose items too (Harbor's Tidy jobs, not this sweep's trips).
            var station = Fixes.StationTidy.On && HomeScope.Joined ? HomeScope.Station : null;
            var seen = new HashSet<Item>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.ParentInventory != null || item.CurrentHull == null) { continue; }
                if (station != null && item.Submarine == station)
                {
                    if (!item.HasTag(DespawnContainer) && Candidate(item, inBag: false)) { NoteStationLoose(item, now, seen); }
                    continue;
                }
                if (!WorldState.IsCrewSub(item.Submarine)) { continue; }
                if (item.HasTag(DespawnContainer) && item.OwnInventory != null)
                {
                    // A duffel bag on the floor: what's inside goes to the cabinets.
                    foreach (var inside in item.OwnInventory.AllItems)
                    {
                        if (Candidate(inside, inBag: true)) { due.Add(inside); }
                    }
                    continue;
                }
                if (!Candidate(item, inBag: false)) { continue; }
                seen.Add(item);
                if (!looseSince.TryGetValue(item, out double since))
                {
                    looseSince[item] = now;
                    continue;
                }
                if (now - since >= Settings.Settle) { due.Add(item); }
            }
            foreach (var item in looseSince.Keys.Where(i => !seen.Contains(i)).ToList()) { looseSince.Remove(item); }
            noRoom.RemoveWhere(i => i.Removed || !due.Contains(i));
            foreach (var item in skip.Keys.Where(i => i.Removed || now > skip[i].Until + MaxBackoff).ToList()) { skip.Remove(item); }
            if (now >= nextReport && due.Count > 0)
            {
                nextReport = now + ReportInterval;
                var waiting = due.Where(i => !(skip.TryGetValue(i, out var s) && now < s.Until)).ToList();
                var parked = due.Count - waiting.Count;
                int full = due.Count(noRoom.Contains);
                if (waiting.Count > 0 || parked > 0)
                {
                    DebugConsole.NewMessage($"[CWP 地板] 地上待收 {waiting.Count} 件" +
                        (waiting.Count > 0 ? $"：{string.Join("、", waiting.Take(6).Select(i => $"{i.Name}@{Storage.HullName(i.CurrentHull)}"))}{(waiting.Count > 6 ? "…" : "")}" : "") +
                        (parked > 0 ? $"｜{parked} 件之前收不進櫃子，稍後再試" : "") +
                        (full > 0 ? $"（其中 {full} 件是船上沒有櫃子放得下：{string.Join("、", due.Where(noRoom.Contains).Select(i => i.Name).Distinct().Take(3))}，櫃子滿了要賣掉、拆解或加櫃子）" : ""), Color.LightBlue);
                }
            }
        }

        /// <summary>Lying loose on our floor and something a bot can carry off (vanilla's own cleanup rules, minus "has a preferred container").</summary>
        private static bool Candidate(Item item, bool inBag)
        {
            if (item.Removed || item.NonInteractable || item.HiddenInGame || item.Illegitimate || item.DontCleanUp) { return false; }
            if (Item.DeconstructItems.Contains(item)) { return false; }
            if (!item.GetComponents<Pickable>().Any(c => c is not Door && c.CanBePicked)) { return false; }
            if (item.GetComponent<Holdable>() is Holdable holdable && holdable.Attached) { return false; }
            if (item.GetComponent<Wire>() is Wire wire && wire.Connections.Any(c => c != null)) { return false; }
            if (item.GetComponent<ConnectionPanel>() is ConnectionPanel panel && panel.Connections.Any(c => c.Wires.Count > 0)) { return false; }
            if (item.HasTag(DespawnContainer)) { return false; }
            // Turret ammo has its keeper; a weapon or a treasure with a home goes back through their own modules.
            if (Armory.IsIssued(item) || Precious.HasHome(item)) { return false; }
            if (Unstuck.IsTrap(item.WorldPosition)) { return false; }
            // 2.21.1: something that hurts whoever is near (an Ignis Latex Canister), or a bag holding one: not carried about.
            if (Hazards.CarriesSource(item) || Hazards.CarriesSource(item.Container)) { return false; }
            // The other home place's (a station tank left aboard): the carry-back takes it home, not into our cabinets.
            if (!HomeScope.MayTidy(item)) { return false; }
            // Empties (spent tanks, cells, done rods) are the empties routine's: refill, recycle or the bin, not a cabinet first.
            if (Empties.Settings.Enabled && Empties.Classify(item) != EmptyKind.Keep) { return false; }
            // Turret ammo goes to the ammo shelves (the ammo keeper); with every shelf full it would lie on the floor for
            // good (a dropped pulse laser box blocked a walkway for twenty minutes): then into a cabinet like anything else.
            if (ItemCatalog.Of(item)?.TurretAmmo == true && AmmoStock.ShelfTakes(item)) { return false; }
            var hull = item.CurrentHull;
            if (hull == null || hull.FireSources.Count > 0 || hull.WaterPercentage > 50f) { return false; }
            return inBag || item.ParentInventory == null;
        }

        // ---------------------------------------------------------------- one trip

        /// <summary>From the bot's restock pass, before reshelving: the nearest due item this bot can carry and that has a place.</summary>
        internal static bool TryStart(AIObjectiveManager manager, Character character, float above, double now)
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority || Settings.Priority <= above || due.Count == 0) { return false; }
            if (jobs.Count >= MaxJobs || jobs.Any(j => j.Bot == character)) { return false; }
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active || WorldState.Boarded) { return false; }
            var current = manager.CurrentObjective;
            // 2.21: the common part through the roster.
            bool legacy = WorldState.IsAvailable(character) && !character.IsIncapacitated && !Escort.HasActiveOrders(manager) &&
                !(current != null && current is not AIObjectiveIdle && current.Priority >= Settings.Priority);
            if (!RosterSweep.Free(character, FreeNeed.Legacy(Settings.Priority, FreeClaims.None, FreeFlags.MainSub), "FloorSweep.TryStart", legacy)) { return false; }
            if (character.CurrentHull == null || !WorldState.IsCrewSub(character.Submarine)) { return false; }
            if (character.LockHands || character.Inventory is not CharacterInventory inv || DivingGear.OrderKeepsGear(manager)) { return false; }

            Item pick = null;
            Item target = null;
            float best = float.MaxValue;
            foreach (var item in due)
            {
                if (item.Removed || (skip.TryGetValue(item, out var s) && now < s.Until) || jobs.Any(j => j.Item == item)) { continue; }
                if (prefabFails.TryGetValue(item.Prefab, out var pf) && now < pf.Until) { continue; }
                // The list is a few seconds old: still on the floor, or still in a duffel bag that is on the floor.
                bool inBag = item.ParentInventory != null;
                if (inBag && !(item.Container is Item holder && holder.HasTag(DespawnContainer) && holder.ParentInventory == null)) { continue; }
                float distance = Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition);
                if (distance >= best || !CanCarry(character, inv, item) || Carried(item)) { continue; }
                var place = HomeScope.PlaceOf(item.Submarine);
                if (noPlace.TryGetValue((item.Prefab, place), out double waitUntil) && now < waitUntil) { continue; }
                var container = Storage.ContainerFor(character, item);
                if (container == null) { noRoom.Add(item); } else { noRoom.Remove(item); }
                if (container == null && Storage.Settings.Homes)
                {
                    // No cabinet for this kind at this place: the kind waits, not item by item.
                    noPlace[(item.Prefab, place)] = now + FailBackoff;
                    DebugConsole.NewMessage($"[CWP 地板] 沒有地方收 {item.Name}（{Storage.HomeReason(item)}）→ {FailBackoff / 60:0} 分鐘內{HomeScope.PlaceName(place)}的這種東西先不收", Color.Orange);
                    continue;
                }
                if (container == null || container == item.Container)
                {
                    skip[item] = (now + FailBackoff, skip.TryGetValue(item, out var f) ? f.Failures + 1 : 1);
                    continue;
                }
                pick = item;
                target = container;
                best = distance;
            }
            if (pick == null) { return false; }

            var bag = pick.ParentInventory != null ? pick.Container : null;
            AIObjective objective = bag == null && !Storage.Settings.Homes
                // 2.20.6 (<Storage homes="false">): vanilla's cleanup with its container named up front.
                ? new AIObjectiveCleanupItem(pick, character, manager) { PreferredContainer = target.GetComponent<ItemContainer>() }
                // A move of our own, like reshelving: picks it up (into the hands if it only goes there) and puts it in.
                : new AIObjectiveMoveItem(character, pick, manager, null, target.GetComponent<ItemContainer>())
                {
                    TakeWholeStack = true,
                    DropIfFails = false,
                    Equip = false
                };
            string from = bag != null ? $"{bag.Name}裡" : $"地上（{Storage.HullName(pick.CurrentHull)}）";
            jobs.Add(new Job { Bot = character, Item = pick, Bag = bag, Objective = objective, Target = target, Started = now, From = from });
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Stow, $"收{pick.Name}", Settings.Priority, Cond.Peace));
            DebugConsole.NewMessage($"[CWP 地板] {character.Name} 去收{from}的 {pick.Name} → {target.Name} @ {Storage.HullName(target.CurrentHull)}", Color.LightBlue);
            Speech.Say(character, Talk.Chatter, Topic.Tidy, bag != null ? $"把{bag.Name}裡的{pick.Name}收好。" : $"地上有{pick.Name}，我收起來。", "cwpfloor", 300f);
            return true;
        }

        /// <summary>A vanilla cleanup target CWP gave up on for now (it failed again and again): vanilla leaves it too.</summary>
        internal static bool Skipping(Item item)
        {
            if (item == null) { return false; }
            // Lying in a spot that traps whoever goes in to pick it up.
            if (item.ParentInventory == null && Unstuck.IsTrap(item.WorldPosition)) { return true; }
            if (skip.Count == 0 && prefabFails.Count == 0 && noPlace.Count == 0) { return false; }
            double now = Timing.TotalTime;
            // A kind with no cabinet at this place: vanilla would walk over, find none and give up, again and again.
            return (skip.TryGetValue(item, out var s) && now < s.Until && s.Failures >= 2) ||
                (prefabFails.TryGetValue(item.Prefab, out var pf) && now < pf.Until) ||
                (noPlace.TryGetValue((item.Prefab, HomeScope.PlaceOf(item.Submarine)), out double wait) && now < wait);
        }

        /// <summary>
        /// AIObjectiveCleanupItems.IsValidTarget postfix: what CWP's floor sweep keeps failing on (an item lying where no
        /// bot can reach it, one that breaks when picked up) is skipped by vanilla's cleanup as well: in one session
        /// the bots set off for the same Barracuda Skin every minute or two for an hour. Whatever &lt;FloorSweep&gt; says, the
        /// ownership boundary: nothing of the other home place (vanilla would store it where it lies) and no pen's food.
        /// </summary>
        public static void CleanupTargetPostfix(Item item, Character character, ref bool __result)
        {
            try
            {
                if (__result && Config.Enabled && !HomeScope.MayTidy(item)) { __result = false; }
                if (__result && Config.Enabled && Config.IsAuthority && Roster.TetherBlocks(character, item.CurrentHull)) { __result = false; }
                if (__result && Settings.Enabled && Config.Enabled && Skipping(item)) { __result = false; }
                if (__result && Config.Enabled && Hazards.CarriesSource(item)) { __result = false; } // 2.21.1: an Ignis Latex Canister or what holds it
                if (__result && Config.Enabled && Config.IsAuthority && HarborRefuses(item, character)) { __result = false; } // 2.22.1: the spin, a player's thing (at home)
            }
            catch (Exception e) { ModLog.Error("FloorSweep.CleanupTarget", e); }
        }

        /// <summary>
        /// Something lying in a stuck bot's way (see <see cref="SelfRescue"/>): this bot picks it up and puts it away now,
        /// at any time (not only in peace), above what it was doing; no cabinet for it: it just picks it up (the path is
        /// clear, tidying puts it away later). Returns what was started, or null.
        /// </summary>
        internal static string Clear(Character character, Item item, double now)
        {
            if (!Config.Enabled || !Config.IsAuthority || item == null || item.Removed || item.ParentInventory != null) { return null; }
            if (character.AIController is not HumanAIController ai || character.Inventory is not CharacterInventory inv || character.LockHands) { return null; }
            if (jobs.Any(j => j.Item == item) || Carried(item)) { return $"{item.Name} 擋路，已經有人去搬"; }
            if (!CanCarry(character, inv, item)) { return null; }
            var manager = ai.ObjectiveManager;
            var current = manager.CurrentObjective;
            float priority = Math.Min(Math.Max(current?.Priority ?? 0f, Settings.Priority) + 1f, AIObjectiveManager.LowestOrderPriority - 0.3f);
            var busy = Managed.Active(manager, out _);
            if (busy != null)
            {
                manager.Objectives.Remove(busy);
                TaskSpawner.Forget(character, busy);
            }
            skip.Remove(item);
            var container = Storage.ContainerFor(character, item);
            AIObjective objective = container != null && container != item.Container
                ? new AIObjectiveCleanupItem(item, character, manager) { PreferredContainer = container.GetComponent<ItemContainer>() }
                : new AIObjectiveGetItem(character, item, manager, equip: false);
            string from = $"擋路（{Storage.HullName(item.CurrentHull)}）";
            jobs.Add(new Job { Bot = character, Item = item, Bag = null, Objective = objective, Target = container, Started = now, From = from, Obstacle = true });
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Clear, $"搬開{item.Name}", priority, Cond.None));
            string where = container != null ? $"收進 {container.Name} @ {Storage.HullName(container.CurrentHull)}" : "先撿起來（沒有櫃子放得下）";
            Speech.Say(character, Talk.Report, Topic.SelfRescue, $"有{item.Name}擋在路上，我先把它搬開。", "cwpclear", 60f, fresh: true);
            return $"{item.Name}#{item.ID} 擋在路上（{Vector2.Distance(item.WorldPosition, character.WorldPosition) / 100f:0.#} m）→ 撿起來{where}";
        }

        /// <summary>Like vanilla: a backpack slot for it, or free hands for something carried in the hands.</summary>
        private static bool CanCarry(Character character, CharacterInventory inv, Item item)
        {
            if (item.AllowedSlots.Contains(InvSlotType.Any) && inv.IsAnySlotAvailable(item)) { return true; }
            return character.HeldItems.All(h => h == null || (h.AllowedSlots.Contains(InvSlotType.Any) && inv.IsAnySlotAvailable(h)));
        }

        /// <summary>Another bot is already taking it somewhere (vanilla cleanup, a move, a tidy trip).</summary>
        private static bool Carried(Item item)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || c.AIController is not HumanAIController ai) { continue; }
                foreach (var o in ai.ObjectiveManager.Objectives)
                {
                    foreach (var sub in o.GetSubObjectivesRecursive(includingSelf: true))
                    {
                        if (sub is AIObjectiveCleanupItem cleanup && cleanup.item == item) { return true; }
                        if (sub is AIObjectiveMoveItem move && move.TargetItem == item) { return true; }
                    }
                }
            }
            return false;
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "地板巡查：關閉"; }
            return $"地板巡查：收好 {swept} 件、沒收成 {failed} 次｜地上待收 {due.Count} 件{(jobs.Count > 0 ? $"｜進行中：{string.Join("、", jobs.Select(j => $"{j.Bot.Name} 收 {j.Item.Name}"))}" : "")}";
        }
    }
}
