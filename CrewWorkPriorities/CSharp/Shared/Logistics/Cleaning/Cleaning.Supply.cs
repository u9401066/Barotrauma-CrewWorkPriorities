// 2.23.0 K3 (SPEC-2.23.0 §3): what cleaning needs. A sprayer is recognised by its component, the cleaning liquid by the
// sprayer's own colour table (vanilla's rule: a liquid whose colour is fully transparent cleans; Ref R232), never by
// name. The liquid (vanilla: ethanol) is also fuel and medicine: only what lies above the most any of them keeps is taken
// (the sub: its readiness list with the medic's share, the ledger's targets and the medical kit; the station: its fuel
// machines' spares), opened bottles counted like full ones, because a generator's swap takes them (2.23.0 review, cleaning-1).
// Whether a copy may be taken at all is SupplySource's rule and the player-first gate's.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The cleaning's sprayers and its liquid: which there are, which may be used, and what is lacking.</summary>
    internal static partial class Cleaning
    {
        /// <summary>A bottle with less than this in it (percent) is as good as empty.</summary>
        internal const float LowLiquid = 5f;

        /// <summary>Whether an item prefab is a sprayer that can clean (looked at once per prefab).</summary>
        private static readonly Dictionary<ItemPrefab, bool> sprayerPrefabs = new Dictionary<ItemPrefab, bool>();
        /// <summary>The cleaning liquids of the sprayers seen.</summary>
        private static readonly HashSet<Identifier> cleaners = new HashSet<Identifier>();
        /// <summary>The usable sprayers of the last scan, and the bottles free for cleaning at the last count (<see cref="CountBottles"/>).</summary>
        private static List<Item> sprayers => Mine.sprayers;
        private static List<Item> bottles => Mine.bottles;
        /// <summary>Scratch: the bottles of one side of the dock.</summary>
        private static readonly List<Item> subBottles = new List<Item>(), stationBottles = new List<Item>();
        /// <summary>The station's refuelable devices, whatever they burn (<see cref="ReadLayout"/>, once a minute).</summary>
        private static List<Item> fuelMachines => Mine.fuelMachines;
        /// <summary>Scratch of the item scans.</summary>
        private static List<Item> found => Mine.found;
        /// <summary>The stock row asked for while no sprayer is at home (empty: none asked for).</summary>
        private static List<StockTarget> sprayerRow => Mine.sprayerRow;

        /// <summary>What stops the cleaning ("" when nothing does).</summary>
        private static ref string Lack => ref Mine.Lack;
        /// <summary>What is lacking is on its way without a player (the sprayer is being crafted).</summary>
        private static ref bool LackIsQueued => ref Mine.LackIsQueued;

        /// <summary>Round start: nothing found, nothing asked for (the prefabs' kinds don't change).</summary>
        private static void ResetSupply()
        {
            sprayers.Clear();
            bottles.Clear();
            fuelMachines.Clear();
            Lack = "";
            LackIsQueued = false;
            WantSprayer(false);
        }

        /// <summary>The prefab is a sprayer with a cleaning liquid.</summary>
        private static bool IsSprayer(ItemPrefab prefab)
        {
            if (prefab == null) { return false; }
            if (sprayerPrefabs.TryGetValue(prefab, out bool known)) { return known; }
            bool cleans = false;
            foreach (var part in prefab.ConfigElement.Elements())
            {
                if (part.Name.ToString().ToLowerInvariant() != "sprayer") { continue; }
                foreach (var table in part.Elements())
                {
                    if (table.Name.ToString().ToLowerInvariant() != "paintcolors") { continue; }
                    foreach (var color in table.Elements())
                    {
                        if (color.GetAttributeColor("color", Microsoft.Xna.Framework.Color.Transparent).A != 0) { continue; }
                        var liquid = color.GetAttributeIdentifier("paintitem", Identifier.Empty);
                        if (liquid.IsEmpty) { continue; }
                        cleaners.Add(liquid);
                        cleans = true;
                    }
                }
            }
            return sprayerPrefabs[prefab] = cleans;
        }

        /// <summary>The cleaning liquid in the sprayer, with enough left to use (null: none).</summary>
        internal static Item LiquidIn(Sprayer sprayer)
        {
            if (sprayer?.LiquidContainer?.Inventory == null) { return null; }
            foreach (var item in sprayer.LiquidContainer.Inventory.AllItems)
            {
                if (item.Condition > 0f && sprayer.LiquidColors != null && sprayer.LiquidColors.TryGetValue(item.Prefab.Identifier, out var color) && color.A == 0) { return item; }
            }
            return null;
        }

        /// <summary>A player's paint is in it: it is being used for painting and is left alone.</summary>
        private static bool Paints(Sprayer sprayer)
        {
            if (sprayer?.LiquidContainer?.Inventory == null) { return false; }
            foreach (var item in sprayer.LiquidContainer.Inventory.AllItems)
            {
                if (item.Condition > 0f && !cleaners.Contains(item.Prefab.Identifier)) { return true; }
            }
            return false;
        }

        /// <summary>Loose or in a cabinet: not in a machine, a tool or somebody's bag.</summary>
        private static bool Stored(Item item) => item.Container == null || Storage.IsStorageLike(item.Container);

        /// <summary>The copy may be taken by the crew (the shared supply rule, then the players' things).</summary>
        private static bool MayTake(Item item) =>
            SupplySource.Judge(item, SupplyAsk.Delivery(null, DrawNeed.Restock)) == SupplyMiss.None && TakeGate.Judge(item) == PlayerFirstVerdict.Free;

        /// <summary>A bot of ours carries it.</summary>
        private static bool HeldByOurs(Item item) => item.GetRootInventoryOwner() is Character holder && Config.IsManagedBot(holder);

        /// <summary>Every <see cref="ScanEvery"/> s while a room is due: the sprayers, the bottles, and what is lacking in words.</summary>
        private static void StepSupply(double now)
        {
            sprayers.Clear();
            bottles.Clear();
            Lack = "";
            LackIsQueued = false;
            bool busy = Working != null;
            if (due.Count == 0 && !busy)
            {
                WantSprayer(false);
                return;
            }
            bool painted = false, loaded = false;
            ItemScan.Candidates(IsSprayer, found);
            foreach (var item in found)
            {
                if (item.Condition <= 0f || item.GetComponent<Sprayer>() is not Sprayer sprayer) { continue; }
                if (Paints(sprayer)) { painted = true; continue; }
                // One of ours still has it from the last room: the next room is that bot's (PickKit).
                if (!(HeldByOurs(item) || (Stored(item) && MayTake(item)))) { continue; }
                sprayers.Add(item);
                loaded |= LiquidIn(sprayer) is Item liquid && liquid.Condition > LowLiquid;
            }
            WantSprayer(sprayers.Count == 0 && !busy);
            if (sprayers.Count == 0 && !busy)
            {
                Lack = $"{(painted ? "噴灑器裝著油漆" : "沒有噴灑器")}，{SprayerWay()}";
                return;
            }
            string liquids = CountBottles();
            if (!loaded && bottles.Count == 0 && !busy) { Lack = $"沒有能用的清潔劑（{liquids}）"; }
        }

        /// <summary>
        /// The bottles free for cleaning now, into <see cref="bottles"/>: of each side of the dock, what is above the most its other
        /// users keep, the emptiest first, so the fullest stay. Every bottle counts, opened or not: a generator's swap takes one
        /// from about a quarter on, the emptiest first. Only a station bottle no machine there would take
        /// (<see cref="Refuel.TooLittle"/>) is free whatever the count, and one somebody is already fetching is neither free nor
        /// kept (<see cref="SpokenFor"/>). Counted again whenever a bottle is picked. Returns the counts in words.
        /// </summary>
        private static string CountBottles()
        {
            ItemScan.Candidates(p => cleaners.Contains(p.Identifier), found);
            bottles.Clear();
            subBottles.Clear();
            stationBottles.Clear();
            Item sample = null;
            foreach (var item in found)
            {
                if (!cleaners.Contains(item.Prefab.Identifier) || item.Condition <= LowLiquid || !Stored(item) || !MayTake(item) || SpokenFor(item)) { continue; }
                sample ??= item;
                // Whose it is: where it came from, as the swaps count it (Refuel.RefreshSpares).
                var origin = HomeScope.Origin(item, quiet: true);
                bool station = (origin == HomePlace.Away ? HomeScope.PlaceOf(item.Submarine) : origin) == HomePlace.Station;
                if (station && Refuel.TooLittle(item)) { bottles.Add(item); }
                else { (station ? stationBottles : subBottles).Add(item); }
            }
            if (sample == null) { return "一瓶都沒有"; }
            int subKeep = SubKeep(sample), stationKeep = StationKeep(sample.Prefab);
            AddFree(subBottles, subKeep);
            AddFree(stationBottles, stationKeep);
            return $"{sample.Name}：船上 {subBottles.Count} 瓶、要留 {subKeep}，哨站 {stationBottles.Count} 瓶、要留 {stationKeep}";
        }

        /// <summary>The emptiest of <paramref name="side"/> above <paramref name="keep"/> are free.</summary>
        private static void AddFree(List<Item> side, int keep)
        {
            side.Sort((a, b) => a.Condition.CompareTo(b.Condition));
            int free = DirtRules.Free(side.Count, keep);
            for (int i = 0; i < free; i++) { bottles.Add(side[i]); }
        }

        /// <summary>
        /// Somebody is about to use it: another cleaning, a machine's swap, a carry over the dock, a stock move, an errand. It is
        /// left out of the count, so two takers never share the one bottle above the keep.
        /// </summary>
        private static bool SpokenFor(Item item)
        {
            foreach (var job in jobs.Values) { if (job.Objective?.Pending == item) { return true; } }
            if (residentWork?.Pending == item || Refuel.SpareTaken(item) || SupplySource.Claimed(item, out _)) { return true; }
            foreach (var carry in Harbor.Carried) { if (carry.Item == item) { return true; } }
            foreach (var job in StockTargets.Jobs) { if (job.Item == item) { return true; } }
            return false;
        }

        /// <summary>What the sub keeps of the liquid: the readiness list with the medic's share, the ledger's targets, the medical kit's need.</summary>
        private static int SubKeep(Item sample)
        {
            int keep = Math.Max(Upkeep.SubKeepOf(sample), Harbor.SubStockWant(sample));
            foreach (var row in StockLedger.All)
            {
                if (row.Side == HomeSide.Sub && row.Id.Kind == StockKind.Medicine && row.Id.Variant == sample.Prefab.Identifier.Value) { keep = Math.Max(keep, row.Want); }
            }
            return keep;
        }

        /// <summary>
        /// What the station keeps for the machines that burn this liquid: the spares target for as many as there are, counted
        /// from the devices themselves, so it holds while &lt;Refuel station&gt; is off and while the harbor's scan rests (a busy
        /// stay); at least the harbor's own target, which adds this stay's use. 0: nothing there burns it.
        /// </summary>
        private static int StationKeep(ItemPrefab liquid)
        {
            int machines = 0, known = 0;
            foreach (var item in fuelMachines) { if (item.Submarine == HomeScope.Station && Refuel.RunsOn(item, liquid)) { machines++; } }
            foreach (var item in Refuel.StationMachineItems) { if (Refuel.RunsOn(item, liquid)) { known++; } }
            machines = Math.Max(machines, known);
            if (machines == 0) { return 0; }
            int keep = Harbor.SparesTarget(false, machines, HomeScope.Settings.ReserveFuel, 0);
            foreach (var line in Harbor.SpareLines) { if (!line.Oxygen) { keep = Math.Max(keep, line.Target); } }
            return keep;
        }

        /// <summary>
        /// The sprayer and, when it has no cleaning liquid, the bottle for one worker (null: for anybody): the one it carries
        /// first, then a loaded one, then the room's side of the dock. A station resident only gets the station's own things.
        /// False: nothing now. Asked per bot by the board's pricing too, so it writes nothing.
        /// </summary>
        private static bool PickKit(Character bot, Hull room, bool resident, out Item sprayer, out Item bottle)
        {
            sprayer = bottle = null;
            var side = HomeScope.PlaceOf(room.Submarine);
            float best = float.MaxValue;
            foreach (var item in sprayers)
            {
                if (item.Removed) { continue; }
                var holder = item.GetRootInventoryOwner() as Character;
                if (holder != null ? resident || (bot != null && holder != bot) : !Stored(item) || (resident && !StationOwn(item)) || TakeGate.Judge(item) != PlayerFirstVerdict.Free) { continue; }
                bool full = LiquidIn(item.GetComponent<Sprayer>()) is Item liquid && liquid.Condition > LowLiquid;
                float score = (holder != null ? 0f : 2000f) + (full ? 0f : 1000f) + (HomeScope.PlaceOf(item.Submarine) == side ? 0f : 500f) + Walk(item, room);
                if (score < best) { (sprayer, best) = (item, score); }
            }
            if (sprayer == null) { return false; }
            if (LiquidIn(sprayer.GetComponent<Sprayer>()) is Item left && left.Condition > LowLiquid) { return true; }
            bottle = BottleFor(room, resident);
            return bottle != null;
        }

        /// <summary>The free bottle for a worker: the emptiest first, then the room's side of the dock, then the nearest (null: none may be used).</summary>
        private static Item BottleFor(Hull room, bool resident)
        {
            var side = HomeScope.PlaceOf(room.Submarine);
            Item bottle = null;
            float best = float.MaxValue;
            foreach (var item in bottles)
            {
                if (item.Removed || item.Condition <= LowLiquid || !Stored(item) || (resident && !StationOwn(item))) { continue; }
                if (TakeGate.Judge(item) != PlayerFirstVerdict.Free) { continue; }
                float score = item.ConditionPercentage * 10f + (HomeScope.PlaceOf(item.Submarine) == side ? 0f : 500f) + Walk(item, room);
                if (score < best) { (bottle, best) = (item, score); }
            }
            return bottle;
        }

        /// <summary>The bottle went empty in the middle of a room: the next free one, counted now (null: the rest is somebody's keep, the work stops).</summary>
        internal static Item NextBottle(Hull room, bool resident)
        {
            CountBottles();
            return BottleFor(room, resident);
        }

        /// <summary>The station's own thing, in the station (all a resident may touch).</summary>
        private static bool StationOwn(Item item) =>
            HomeScope.PlaceOf(item.Submarine) == HomePlace.Station && HomeScope.Origin(item, quiet: true) == HomePlace.Station;

        /// <summary>Walking seconds between the item and the room (capped, so an unknown way still ranks).</summary>
        private static float Walk(Item item, Hull room) => item.CurrentHull == null ? 400f : Math.Min(400f, HullChart.Seconds(item.CurrentHull, room));

        /// <summary>
        /// No sprayer at home: one is wanted as an ordinary stock row, so the stock planner crafts it when it may
        /// (&lt;HomeFixes craft&gt;) and the purchase list advises it when nobody can. Once there is one the row goes.
        /// </summary>
        private static void WantSprayer(bool want)
        {
            if (want && sprayerRow.Count == 0 && SprayerToMake() is ItemPrefab prefab)
            {
                sprayerRow.Add(new StockTarget(StockKind.Material, prefab.Identifier.Value, HomeSide.Sub, TargetScale.Fixed, 0f, 1, true, false, $"{prefab.Name.Value}（打掃用）"));
            }
            else if (!want && sprayerRow.Count > 0) { sprayerRow.Clear(); }
            else if (!want || sprayerRow.Count == 0) { return; }
            StockTargets.Settings.WithHouse(sprayerRow);
        }

        /// <summary>The sprayer to craft or buy: the first that isn't banned, one with a recipe before one without.</summary>
        private static ItemPrefab SprayerToMake()
        {
            ItemPrefab any = null;
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                if (!IsSprayer(prefab) || ItemBans.Banned(prefab)) { continue; }
                if (prefab.FabricationRecipes.Count > 0) { return prefab; }
                any ??= prefab;
            }
            return any;
        }

        /// <summary>How the missing sprayer comes: crafted (queued by the stock ledger), or the player has to get one, with what the craft lacks.</summary>
        private static string SprayerWay()
        {
            if (sprayerRow.Count == 0) { return "要你買一個"; }
            var row = StockLedger.Of(StockLedger.IdOf(sprayerRow[0]));
            string name = sprayerRow[0].Label;
            if (row == null) { return $"{name} 排進庫存目標"; }
            if (row.Missing <= 0) { return "有一個在別人手上、鎖著或裝著油漆，等它空出來"; }
            if (row.First is RemedyKind.Craft or RemedyKind.Move)
            {
                LackIsQueued = true;
                return $"{name} 排進{(row.First == RemedyKind.Craft ? "製作" : "搬運")}了";
            }
            return $"要你買或做一個 {name}{(string.IsNullOrEmpty(row.Why) ? "" : $"（{row.Why}）")}";
        }
    }
}
