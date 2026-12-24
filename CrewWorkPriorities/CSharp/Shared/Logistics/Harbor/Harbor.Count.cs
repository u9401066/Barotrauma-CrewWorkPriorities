// 2.26.2 (docs/design/2.23-STATION.md §7): the balance's count: one look at the item scan every ten seconds while docked at
// home. Which row a kind of item belongs to is asked once per kind and count; where a thing lies is the stock targets' own question
// (StockTargets.SpotOf), so what is no stock there is none here.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The counting of the balance's rows.</summary>
    internal static partial class Harbor
    {
        /// <summary>The row of each kind of item of this count (null: none; emptied by each count).</summary>
        private static Dictionary<ItemPrefab, BalanceRow> rowOf => Mine.rowOf;
        /// <summary>The rows by key.</summary>
        private static Dictionary<string, BalanceRow> rowsByKey => Mine.rowsByKey;
        /// <summary>What a carry of the balance has or is about to fetch, and the side it goes to.</summary>
        private static Dictionary<Item, HomePlace> onTheWay => Mine.onTheWay;

        /// <summary>Makes the table anew: every stock's count on both sides, then the wants.</summary>
        private static void CountTable(double now)
        {
            LookAround(now);
            rowOf.Clear();
            rowsByKey.Clear();
            onTheWay.Clear();
            foreach (var c in carries.Values) { if (c.Row.Length > 0) { foreach (var item in c.Items) { onTheWay[item] = c.To ?? HomePlace.Sub; } } }
            // The rows people read about are there with nothing lying anywhere too: the sub's targets, the station's air, fuel, guns and food.
            foreach (var r in StockTargets.Rows) { if (r.Target.Side == HomeSide.Sub) { TargetRow(r.Target); } }
            if (Refuel.StationMachines(true) > 0 && !rowsByKey.ContainsKey(airKey)) { TargetRow(stationAir); }
            if (Refuel.StationMachines(false) > 0) { FuelRow(null); }
            if (look.Guards > 0) { GunRow(); }
            if (look.Residents > 0) { FoodRow(); }
            ItemScan.Candidates(hasRow, scan);
            foreach (var item in scan)
            {
                if (item.Removed || !HomeScope.IsHome(item.Submarine)) { continue; }
                if (KnownRow(item.Prefab) is BalanceRow row) { Count(row, item); }
            }
            table.Clear();
            table.AddRange(rowsByKey.Values);
            foreach (var row in table) { SetSides(row); }
            table.Sort(byTier);
        }

        /// <summary>The row of a kind of item in this count, asked once per kind.</summary>
        private static BalanceRow KnownRow(ItemPrefab prefab) => rowOf.TryGetValue(prefab, out var row) ? row : rowOf[prefab] = RowFor(prefab);

        /// <summary>The oxygen the station's machines breathe, as a target (with none of the sub's in force).</summary>
        private static readonly StockTarget stationAir = StockRules.Defaults.First(t => t.Kind == StockKind.O2Tanks && t.Side == HomeSide.Sub);
        /// <summary>Its row's key (made once: the count asks it for each kind of item).</summary>
        private static readonly string airKey = KeyOf(stationAir);

        /// <summary>The scan's question: the kind belongs to a row.</summary>
        private static readonly Func<ItemPrefab, bool> hasRow = p => KnownRow(p) != null;

        /// <summary>The fullest first (whole stacks from one cabinet).</summary>
        private static readonly Comparison<Item> byLoad = (a, b) =>
        {
            int full = ((int)(b.ConditionPercentage / 10f)).CompareTo((int)(a.ConditionPercentage / 10f));
            return full != 0 ? full : (a.Container?.ID ?? 0).CompareTo(b.Container?.ID ?? 0);
        };

        /// <summary>The plainest gun first: the crew keeps its best.</summary>
        private static readonly Comparison<Item> byGun = (a, b) => (Weapons.Get(a)?.Score ?? 0f).CompareTo(Weapons.Get(b)?.Score ?? 0f);

        /// <summary>The tiers in order, in one the biggest share missing first.</summary>
        private static readonly Comparison<BalanceRow> byTier = (a, b) =>
        {
            int tier = a.Tier.CompareTo(b.Tier);
            if (tier != 0) { return tier; }
            int gap = Gap(b).CompareTo(Gap(a));
            return gap != 0 ? gap : string.CompareOrdinal(a.Key, b.Key);
        };

        /// <summary>The bigger share missing of the two sides.</summary>
        private static float Gap(BalanceRow row) => Math.Max(row.Boat.Missing / (float)Math.Max(1, row.Boat.Want), row.Station.Missing / (float)Math.Max(1, row.Station.Want));

        /// <summary>One item counted on its side, and listed there.</summary>
        private static void Count(BalanceRow row, Item item)
        {
            if (HomeScope.NotOurs(item) || !Good(row, item)) { return; }
            if (onTheWay.TryGetValue(item, out var to))
            {
                if (to == HomePlace.Station) { row.StationHave++; } else { row.BoatHave++; }
                return;
            }
            bool station, lies = true;
            if (row.Floor)
            {
                // A module's crate counts wherever it stands, on the floor too, but in nobody's hands, nor what the players want sold or taken apart.
                if (item.GetRootInventoryOwner() is Character || DeconBins.IsBin(item.Container) || Storage.InSalePile(item)) { return; }
                station = HomeScope.PlaceOf(item.Submarine) == HomePlace.Station;
            }
            else
            {
                var spot = StockTargets.SpotOf(default, item, anyCondition: true);
                if (spot == StockTargets.Spot.None)
                {
                    if (InUseThere(row, item)) { row.StationHave++; }
                    return;
                }
                station = spot == StockTargets.Spot.StationStocked;
                // Loose aboard or in a machine's output: it counts, but putting it away is the floor sweep's and the machines' job, not a second bot's.
                lies = spot != StockTargets.Spot.SubLoose;
            }
            // A tank under what a swap puts into the station's machines is stock aboard only, and nothing to carry over.
            bool little = row.Tier == BalanceTier.Air && Refuel.TooLittle(item);
            if (!station) { row.BoatHave++; }
            else if (!little) { row.StationHave++; }
            if (!little && lies) { (station ? row.StationItems : row.BoatItems).Add(item); }
        }

        /// <summary>
        /// No stock to carry, but the station's want is met by it: food in the residents' own machines, and a suit or a gun's rounds a resident
        /// has on him or left lying there (while the diver wore his suit another one was brought).
        /// </summary>
        private static bool InUseThere(BalanceRow row, Item item)
        {
            var holder = item.GetRootInventoryOwner() as Character;
            if (row.Key == FoodKey) { return holder == null && HomeScope.IsHarborMachine(item.Container); }
            if (row.Kind != StockKind.Suits && (row.Tier != BalanceTier.Arms || row.Key == GunKey || row.Kind == StockKind.TurretAmmo)) { return false; }
            return holder != null ? HomeScope.IsDweller(holder)
                : item.Container == null && HomeScope.PlaceOf(item.Submarine) == HomePlace.Station && HomeScope.Origin(item, quiet: true) == HomePlace.Station;
        }

        /// <summary>The item counts for its row: usable for what the row is for.</summary>
        private static bool Good(BalanceRow row, Item item) =>
            row.Target is StockTarget t ? StockTargets.Usable(t, item)
            : row.Tier == BalanceTier.Energy ? !Refuel.TooLittle(item)
            : row.Kind == StockKind.TurretAmmo ? item.ConditionPercentage >= Gunnery.Settings.LowAmmo
            : row.Key == GunKey ? Weapons.Works(item)
            : item.Condition > 0f;

        /// <summary>
        /// The item may go to <paramref name="to"/> as stock, or why not: the dock's gate lets it, nobody has it, is on his way for it or failed
        /// with it just now, and it lies empty in a plain cabinet or crate (or loose), in no bin.
        /// </summary>
        private static bool MayGive(Item item, HomePlace to, double now, out string why)
        {
            if (!DockGate.May(item, to, DrawNeed.Restock, out why)) { return false; }
            why = Claimed(item) || !Takeable(item, null, now) ? "有人要用，或剛才沒搬成"
                : !Storage.HoldsSpares(item.Container) || Empties.InBin(item) ? "不在一般的櫃子裡"
                : item.OwnInventory != null && !item.OwnInventory.IsEmpty() && item.GetComponent<Wearable>() == null && !IsGun(item) ? "裡面還有東西" : null;
            return why == null;
        }

        /// <summary>The station gives the sub this piece now: it may go, or somebody is bringing it already (the stock targets' count).</summary>
        internal static bool Gives(Item item, double now) => (onTheWay.TryGetValue(item, out var to) && to == HomePlace.Sub) || MayGive(item, HomePlace.Sub, now, out _);

        /// <summary>
        /// What never crosses the dock (<see cref="DockGate.StaysPut"/>), in words (null: it may): a mission's cargo, what the armory issued,
        /// a weapon's or loader's rounds, a thing with a place of its own, and but for a rescue what an operation or a hand-over keeps
        /// (the operation's own fetch is one) and what does harm.
        /// </summary>
        internal static string StaysPut(Item item, DrawNeed need) =>
            HomeScope.Foreign(item) ? "任務的貨"
            : Armory.IsIssued(item) || Armory.InsideWeapon(item) || (item.Container != null && look.LoaderItems.Contains(item.Container)) ? "武器或裝備在用"
            : Precious.HasHome(item) ? "它有自己的位置"
            : need == DrawNeed.Rescue ? null
            : FloorSweep.Kept(item) ? FloorSweep.KeptWords(item)
            : Hazards.CarriesSource(item) ? "會傷到旁邊的人" : null;

        /// <summary>It crossed the dock this stay and stays where it went.</summary>
        internal static bool Crossed(Item item) => crossed.Contains(item);

        /// <summary>
        /// How many of the thing's kind that side keeps for itself (<see cref="DockGate.FloorOf"/>), by the last table; of a kind it
        /// doesn't know, or away from home, the sub's own needs (<see cref="BoatFloor"/>) and the station's &lt;HomeStock stationkeep&gt;.
        /// </summary>
        internal static int FloorOf(Item sample, HomePlace side)
        {
            if (sample?.Prefab == null) { return 0; }
            bool station = side == HomePlace.Station;
            if (table.Count > 0 && rowOf.TryGetValue(sample.Prefab, out var row) && row != null)
            {
                var s = station ? row.Station : row.Boat;
                return s.Keep == BalanceSide.All ? s.Want : s.Keep;
            }
            return station ? StockTargets.Settings.StationKeep : BoatFloor(sample);
        }

        /// <summary>
        /// The row a kind of item belongs to (null: none; the first that fits): a module's crate, what the station's generators burn, a stock
        /// target of the sub, turret ammunition, guns and their rounds, the medic's kit, food, then what is made from or taken apart.
        /// </summary>
        private static BalanceRow RowFor(ItemPrefab p)
        {
            if (ItemBans.Banned(p)) { return null; }
            if (HomeNeeds.IsModuleCrate(p)) { return Row($"crate:{p.Identifier}", p.Name.Value, BalanceTier.Crates, StockKind.None, p, floor: true); }
            if (Refuel.StationBurns(p)) { return FuelRow(p); }
            foreach (var r in StockTargets.Rows)
            {
                if (r.Target.Side == HomeSide.Sub && StockTargets.PrefabMay(r.Target, p)) { return TargetRow(r.Target); }
            }
            // The players' own list has no oxygen row, or <HomeFixes stock> is off: the station's machines are supplied all the same.
            if (rowsByKey.TryGetValue(airKey, out var air) && StockTargets.PrefabMay(stationAir, p)) { return air; }
            if (ItemCatalog.Of(p)?.TurretAmmo == true)
            {
                foreach (var (loader, kind) in look.Loaders)
                {
                    if (kind.Sample.CanBeContained(p)) { return Row($"turret:{loader.Identifier}", p.Name.Value, BalanceTier.Arms, StockKind.TurretAmmo, loader); }
                }
                return null;
            }
            if (IsGun(p)) { return look.Guards > 0 && Storage.KindOf(p) == StoreKind.Weapon ? GunRow() : null; }
            if (look.Kit.ContainsKey(p.Identifier)) { return Row($"medicine:{p.Identifier}", p.Name.Value, BalanceTier.Food, StockKind.Medicine, p); }
            var stored = Storage.KindOf(p);
            if (stored == StoreKind.Ammo) { return look.Guards > 0 && GunsFor(p, station: true) > 0 ? Row($"rounds:{p.Identifier}", p.Name.Value, BalanceTier.Arms, StockKind.None, p) : null; }
            if (HomeNeeds.Feeds(p)) { return look.Residents > 0 ? FoodRow() : null; }
            if (stored is not (StoreKind.Material or StoreKind.Parts)) { return null; }
            bool used = look.BoatUses.Contains(p) || look.StationUses.Contains(p);
            return used || (stored == StoreKind.Material && IsRaw(p)) ? Row($"material:{p.Identifier}", p.Name.Value, BalanceTier.Making, StockKind.Material, p) : null;
        }

        /// <summary>Only good for taking apart: it comes apart into other materials and nobody makes it (an ore, scrap).</summary>
        private static bool IsRaw(ItemPrefab p) =>
            !p.DeconstructItems.IsDefaultOrEmpty && p.FabricationRecipes.Count == 0 &&
            p.DeconstructItems.Any(d => d.ItemIdentifier != p.Identifier && ItemPrefab.Prefabs.TryGet(d.ItemIdentifier, out var part) && Storage.KindOf(part) == StoreKind.Material);

        /// <summary>The row of a stock target of the sub.</summary>
        private static BalanceRow TargetRow(StockTarget t)
        {
            var tier = t.Variant.Length > 0 ? BalanceTier.Gear
                : t.Kind == StockKind.O2Tanks ? BalanceTier.Air
                : t.Kind is StockKind.FuelRods or StockKind.Cells ? BalanceTier.Energy : BalanceTier.Gear;
            string name = ItemPrefab.Prefabs.TryGet(t.MakeId.ToIdentifier(), out var made) ? made.Name.Value : t.Label;
            var row = Row(KeyOf(t), name, tier, t.Kind, null);
            row.Target = t;
            return row;
        }

        /// <summary>The row of what the station's generators burn (<paramref name="fuel"/> null: none seen yet).</summary>
        private static BalanceRow FuelRow(ItemPrefab fuel)
        {
            var row = Row("fuel:", null, BalanceTier.Energy, StockKind.ReactorFuel, null);
            if (fuel != null) { row.Name = fuel.Name.Value; }
            return row;
        }

        /// <summary>The key of the guards' guns.</summary>
        private const string GunKey = "guns:";

        /// <summary>The row of the guards' guns.</summary>
        private static BalanceRow GunRow() => Row(GunKey, null, BalanceTier.Arms, StockKind.None, null);

        /// <summary>The key of the residents' food.</summary>
        private const string FoodKey = "food:";

        /// <summary>The row of the residents' food.</summary>
        private static BalanceRow FoodRow() => Row(FoodKey, null, BalanceTier.Food, StockKind.None, null);

        /// <summary>The row with this key, made on first sight; <paramref name="name"/> null: the kind's own word.</summary>
        private static BalanceRow Row(string key, string name, BalanceTier tier, StockKind kind, ItemPrefab what, bool floor = false)
        {
            if (rowsByKey.TryGetValue(key, out var row)) { return row; }
            return rowsByKey[key] = new BalanceRow { Key = key, Name = name ?? KindWord(key), Tier = tier, Kind = kind, What = what, Floor = floor };
        }
    }
}
