// 2.26.2 (docs/design/2.23-STATION.md §7): what each side needs, read from what stands and who lives there, never from a list of
// names: the machines that burn it, the guns that fire it, the people who eat it, the workstations that ask for it, and the machines
// that make or take things apart. Looked at once a minute; the counting is Harbor.Count.cs.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The wants and keeps of the balance's rows.</summary>
    internal static partial class Harbor
    {
        /// <summary>The machines and people are looked at this often (game seconds).</summary>
        private const double LookEvery = 60.0;
        /// <summary>Boxes per loader slot the station's guns want (one loaded, one spare).</summary>
        private const int StationBoxes = 2;
        /// <summary>A gun's rounds: what fits a pocket's slot, between these (a magazine doesn't stack).</summary>
        private const int LeastRounds = 2, MostRounds = 12;
        /// <summary>An autonomous fight against intruders with at least this much weight makes a resident a guard (Home &amp; Harbor: 1; every resident has 0.33).</summary>
        private const float GuardWeight = 0.9f;
        /// <summary>Vanilla's order to fight intruders, and the diving suits' tag.</summary>
        private static readonly Identifier FightOrder = "fightintruders".ToIdentifier();

        /// <summary>What stands on both sides and who lives in the station, as of the last look.</summary>
        private sealed class HomeLook
        {
            /// <summary>Loader slots per kind of loader (its prefab), and one of them, per side.</summary>
            public readonly Dictionary<ItemPrefab, (ItemContainer Sample, int Boat, int Station)> Loaders = new Dictionary<ItemPrefab, (ItemContainer, int, int)>();
            /// <summary>The loaders themselves: what lies in them isn't given away.</summary>
            public readonly HashSet<Item> LoaderItems = new HashSet<Item>();
            /// <summary>Guns per kind and side, those people carry included.</summary>
            public readonly Dictionary<ItemPrefab, (int Boat, int Station)> Guns = new Dictionary<ItemPrefab, (int, int)>();
            /// <summary>What our fabricators on either side work with (the crafts take from the sub's stock at both).</summary>
            public readonly HashSet<ItemPrefab> Used = new HashSet<ItemPrefab>();
            /// <summary>A side takes things apart.</summary>
            public bool BoatBreaks, StationBreaks;
            /// <summary>The crew's people at home, the station's, and its guards.</summary>
            public int Crew, Residents, Guards;
            /// <summary>What the station's workstations ask for (identifier or tag), and one that does.</summary>
            public readonly Dictionary<Identifier, Item> Asked = new Dictionary<Identifier, Item>();
            /// <summary>Of these, one that nothing in the station answers.</summary>
            public Identifier Unmet;
            /// <summary>Reactors of the station, the rods a world step takes from them and those in them.</summary>
            public int Reactors;
            public float RodsAlone, RodsHeld;
            /// <summary>A device of the station runs on a cell.</summary>
            public bool TakesCells;
            /// <summary>The station's machines that burn something, known to the upkeep or not.</summary>
            public readonly List<Item> Burners = new List<Item>();
            /// <summary>World steps the station is taken to be alone next time.</summary>
            public int Steps = BalanceRules.UsualSteps;
            /// <summary>The medic's kit: how many of each are wanted aboard.</summary>
            public readonly Dictionary<Identifier, int> Kit = new Dictionary<Identifier, int>();
            /// <summary>Of the kit, the plainest that stops bleeding and that treats injuries (the readiness list's lines), and all that would do.</summary>
            public readonly Dictionary<Identifier, HashSet<Identifier>> Care = new Dictionary<Identifier, HashSet<Identifier>>();
        }

        /// <summary>The last look, and when the next is due.</summary>
        private static ref HomeLook look => ref Mine.look;
        private static ref double nextLook => ref Mine.nextLook;

        /// <summary>Cells the station wants when a device there takes one.</summary>
        private const int StationCells = 2;
        /// <summary>Of medicine for a hurt the station wants at least this many (APPROX A-27.11: nothing measured).</summary>
        private const int LeastCare = 2;
        /// <summary>The tag of a cell a device takes.</summary>
        private static readonly Identifier CellTag = "mobilebattery".ToIdentifier();

        /// <summary>What the look asks for: guns, turrets and the workstations that want something lying there.</summary>
        private static readonly Func<ItemPrefab, bool> lookedAt = p =>
            IsGun(p) || p.ConfigElement?.GetChildElement("Turret") != null || HomeNeeds.AsksFor(p).Any();
        /// <summary>The items of a look or a count (each empties it first).</summary>
        private static List<Item> scan => Mine.scan;

        /// <summary>Looks at both sides again when it is due.</summary>
        private static void LookAround(double now)
        {
            if (!Cadence.Due(ref nextLook, now, LookEvery)) { return; }
            var l = new HomeLook { Steps = BalanceRules.Steps(HomeNeeds.StepsAlone()) };
            ItemScan.Candidates(lookedAt, scan);
            foreach (var item in scan)
            {
                if (item.Removed || !HomeScope.IsHome(item.Submarine)) { continue; }
                bool station = HomeScope.PlaceOf(item.Submarine) == HomePlace.Station;
                if (IsGun(item))
                {
                    l.Guns.TryGetValue(item.Prefab, out var g);
                    l.Guns[item.Prefab] = station ? (g.Boat, g.Station + 1) : (g.Boat + 1, g.Station);
                }
                else if (item.GetComponent<Turret>() != null) { AddLoaders(l, item, station); }
                else if (station) { foreach (var asked in HomeNeeds.AsksFor(item.Prefab)) { l.Asked.TryAdd(asked, item); } }
            }
            foreach (var asked in l.Asked.Keys)
            {
                if (!l.Unmet.IsEmpty) { break; }
                ItemScan.Candidates(p => p.Identifier == asked || p.Tags.Contains(asked), scan);
                if (!scan.Exists(i => !i.Removed && HomeScope.LyingPlace(i) == HomePlace.Station && (i.Prefab.Identifier == asked || i.HasTag(asked)))) { l.Unmet = asked; }
            }
            foreach (var item in ItemScan.Of(ScanBucket.Reactor))
            {
                if (item.Removed || HomeScope.PlaceOf(item.Submarine) != HomePlace.Station) { continue; }
                l.Reactors++;
                l.RodsAlone += HomeNeeds.UsesAlone(item.Prefab);
                l.RodsHeld += item.OwnInventory?.AllItems.Sum(rod => rod.ConditionPercentage / 100f) ?? 0f;
            }
            foreach (var item in ItemScan.Of(ScanBucket.FixedContainer))
            {
                if (item.Removed || HomeScope.PlaceOf(item.Submarine) != HomePlace.Station) { continue; }
                if (Refuel.Refuelable(item)) { l.Burners.Add(item); }
                // By name in its rules, and not to store or charge it.
                l.TakesCells |= !Storage.IsStorageLike(item) && !Storage.IsRefillerKind(item, battery: true) &&
                    item.GetComponents<ItemContainer>().Any(c => c.ContainableItems?.Any(r => r.Identifiers.Contains(CellTag)) == true);
            }
            // A machine that is broken or without power is still where things are made: it is repaired, and what left the sub for it wouldn't come back this stay.
            foreach (var item in ItemScan.Of(ScanBucket.Deconstructor))
            {
                if (item.Removed || !HomeScope.IsHome(item.Submarine) || HomeScope.IsHarborMachine(item)) { continue; }
                if (HomeScope.PlaceOf(item.Submarine) == HomePlace.Station) { l.StationBreaks = true; } else { l.BoatBreaks = true; }
            }
            foreach (var item in ItemScan.Of(ScanBucket.Fabricator))
            {
                if (item.Removed || !HomeScope.IsHome(item.Submarine) || HomeScope.IsHarborMachine(item) || item.GetComponent<Fabricator>() is not Fabricator fab) { continue; }
                foreach (var recipe in fab.fabricationRecipes.Values) { foreach (var need in recipe.RequiredItems) { l.Used.UnionWith(need.ItemPrefabs); } }
            }
            foreach (var c in Character.CharacterList)
            {
                if (HomeScope.IsDweller(c))
                {
                    l.Residents++;
                    if (IsGuard(c)) { l.Guards++; }
                }
                else if (!c.Removed && !c.IsDead && c.IsHuman && Sides.IsCrew(c)) { l.Crew++; }
            }
            foreach (var kit in MedicalKnowledge.Kit()) { l.Kit[kit.Item] = kit.Need; }
            foreach (var kind in Readiness.CareKinds())
            {
                var plain = l.Kit.Keys.Where(kind.Contains).OrderBy(id => ItemPrefab.Prefabs.TryGet(id, out var p) ? p.DefaultPrice?.Price ?? 0 : int.MaxValue).ThenBy(id => id.Value).FirstOrDefault();
                if (!plain.IsEmpty) { l.Care[plain] = kind; }
            }
            look = l;
        }

        /// <summary>A turret's loaders by their kind.</summary>
        private static void AddLoaders(HomeLook l, Item turret, bool station)
        {
            foreach (var loader in TurretAmmo.Loaders(turret))
            {
                if (!l.LoaderItems.Add(loader.Item)) { continue; }
                l.Loaders.TryGetValue(loader.Item.Prefab, out var kind);
                l.Loaders[loader.Item.Prefab] = (loader, kind.Boat + (station ? 0 : loader.Capacity), kind.Station + (station ? loader.Capacity : 0));
            }
        }

        /// <summary>A resident whose job is the fight: his job's own objectives say so (read from the definition).</summary>
        private static bool IsGuard(Character c)
        {
            var job = c.Info?.Job?.Prefab;
            if (job == null) { return false; }
            foreach (var o in job.AutonomousObjectives) { if (o.Identifier == FightOrder && o.PriorityModifier >= GuardWeight) { return true; } }
            return false;
        }

        /// <summary>A gun (a weapon that fires something).</summary>
        private static bool IsGun(Item item) => IsGun(item.Prefab);

        /// <summary>A prefab that is a gun.</summary>
        private static bool IsGun(ItemPrefab prefab) => Weapons.Get(prefab) is WeaponInfo w && w.IsWeapon && w.Ranged && w.Ammo.Length > 0;

        /// <summary>The key of a stock target's row.</summary>
        private static string KeyOf(StockTarget t) => $"{t.Kind}:{t.Variant}";

        /// <summary>
        /// The wants of both sides from the counts, and what each keeps. A stock target: the sub's own, and what the station uses up of it
        /// (<see cref="StationWant"/>). Everything else by its kind.
        /// </summary>
        private static void SetSides(BalanceRow row)
        {
            var prefab = row.What;
            int kept = StockTargets.Settings.StationKeep;
            if (row.Target is StockTarget t)
            {
                var sub = StockTargets.RowOf(t.Key);
                if (t.Kind == StockKind.O2Tanks && t.Variant.Length == 0) { row.Machines = Refuel.StationMachines(true); }
                row.Boat = new BalanceSide(row.BoatHave + (sub?.Making ?? 0), sub?.Gap.Want ?? 0, row.BoatItems.Count > 0 ? BoatFloor(row.BoatItems[0]) : 0);
                row.Station = new BalanceSide(row.StationHave, StationWant(t), StationFloor(t));
                return;
            }
            switch (row.Tier)
            {
                case BalanceTier.Energy: // the station's generators
                {
                    // More than one kind may burn there: the sub keeps the most any of them asks for (the medic's share).
                    int keep = 0;
                    ItemPrefab asked = null;
                    foreach (var sample in row.BoatItems.Concat(row.StationItems).OrderBy(i => i.Prefab.UintIdentifier))
                    {
                        if (sample.Prefab == asked) { continue; }
                        asked = sample.Prefab;
                        keep = Math.Max(keep, BoatFloor(sample));
                    }
                    row.Machines = Refuel.StationMachines(false);
                    row.Boat = new BalanceSide(row.BoatHave, keep, keep);
                    row.Station = new BalanceSide(row.StationHave, StationWant(stationFuel), 0);
                    return;
                }
                case BalanceTier.Arms when row.Kind == StockKind.TurretAmmo:
                {
                    var (_, boat, station) = look.Loaders.TryGetValue(prefab, out var l) ? l : default;
                    int aboard = (int)Math.Ceiling(boat * (1f + AmmoStock.Settings.Reserve));
                    row.Boat = new BalanceSide(row.BoatHave, aboard, aboard);
                    row.Station = new BalanceSide(row.StationHave, station * StationBoxes, station * StationBoxes);
                    return;
                }
                case BalanceTier.Arms:
                {
                    int rounds = Math.Max(LeastRounds, Math.Min(MostRounds, prefab.GetMaxStackSize(null)));
                    int guns = Math.Min(look.Guards, GunsFor(prefab, station: true));
                    row.Boat = new BalanceSide(row.BoatHave, 0, GunsFor(prefab, station: false) * rounds * 2);
                    row.Station = new BalanceSide(row.StationHave, guns * rounds, kept);
                    return;
                }
                case BalanceTier.Food when row.Kind == StockKind.Medicine:
                {
                    int need = look.Kit.GetValueOrDefault(prefab.Identifier);
                    row.Boat = new BalanceSide(row.BoatHave, need, row.BoatItems.Count > 0 ? BoatFloor(row.BoatItems[0]) : 0);
                    row.Station = new BalanceSide(row.StationHave, CareWant(prefab.Identifier), Math.Max(kept, look.Residents));
                    return;
                }
                case BalanceTier.Food:
                    row.Boat = new BalanceSide(row.BoatHave, 0, look.Crew);
                    row.Station = new BalanceSide(row.StationHave, BalanceRules.Food(look.Residents, look.Steps), kept);
                    return;
                case BalanceTier.Crates:
                    (row.Boat, row.Station) = BalanceRules.Crate(row.BoatHave, row.StationHave);
                    return;
                default:
                    SetMaking(row, prefab);
                    return;
            }
        }

        /// <summary>
        /// The station's medicine for a hurt: of what stops bleeding and what treats injuries enough for a third of its people, counted over
        /// all that would do, wanted of the plainest.
        /// </summary>
        private static int CareWant(Identifier medicine)
        {
            if (look.Residents == 0 || !look.Care.TryGetValue(medicine, out var same)) { return 0; }
            int others = 0;
            foreach (var r in rowsByKey.Values) { if (r.Kind == StockKind.Medicine && r.What.Identifier != medicine && same.Contains(r.What.Identifier)) { others += r.StationHave; } }
            return Math.Max(LeastCare, (look.Residents + 2) / 3) - others;
        }

        /// <summary>A material up to a stack aboard, where something is made of it; an ore to where it is taken apart.</summary>
        private static void SetMaking(BalanceRow row, ItemPrefab prefab)
        {
            if (!look.Used.Contains(prefab))
            {
                (row.Boat, row.Station) = BalanceRules.Raw(row.BoatHave, row.StationHave, look.BoatBreaks, look.StationBreaks);
                return;
            }
            int stack = Math.Max(1, prefab.GetMaxStackSize(null));
            (row.Boat, row.Station) = BalanceRules.Material(row.BoatHave, row.StationHave, stack, out row.Batch);
        }

        /// <summary>Guns on that side that fire this kind of round.</summary>
        private static int GunsFor(ItemPrefab round, bool station)
        {
            int n = 0;
            foreach (var (gun, count) in look.Guns) { if (Weapons.Get(gun)?.Rounds.Contains(round) == true) { n += station ? count.Station : count.Boat; } }
            return n;
        }
    }
}
