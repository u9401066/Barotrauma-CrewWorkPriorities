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
            /// <summary>What the fabricators of a side work with.</summary>
            public readonly HashSet<ItemPrefab> BoatUses = new HashSet<ItemPrefab>(), StationUses = new HashSet<ItemPrefab>();
            /// <summary>A side takes things apart.</summary>
            public bool BoatBreaks, StationBreaks;
            /// <summary>The crew's people at home, the station's, its guards, and the guards with a gun.</summary>
            public int Crew, Residents, Guards, Armed;
            /// <summary>Workstations of the station that ask for a diving suit.</summary>
            public int Divers;
            /// <summary>World steps the station is taken to be alone next time.</summary>
            public int Steps = BalanceRules.UsualSteps;
            /// <summary>The medic's kit: how many of each are wanted aboard.</summary>
            public readonly Dictionary<Identifier, int> Kit = new Dictionary<Identifier, int>();
        }

        /// <summary>The last look, and when the next is due.</summary>
        private static ref HomeLook look => ref Mine.look;
        private static ref double nextLook => ref Mine.nextLook;

        /// <summary>World steps to provide fuel and food for (<see cref="BalanceRules.Steps"/>).</summary>
        private static int StepsAlone => look.Steps;

        /// <summary>Workstations of the station that ask for a diving suit: as many suits (and tanks) stay there.</summary>
        internal static int DivingPosts => HomeScope.Joined ? look.Divers : 0;

        /// <summary>What the look asks for: guns, turrets and the workstations that want a diving suit.</summary>
        private static readonly Func<ItemPrefab, bool> lookedAt = p =>
            IsGun(p) || p.ConfigElement?.GetChildElement("Turret") != null || HomeNeeds.AsksFor(p, Tags.HeavyDivingGear);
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
                else if (station && HomeNeeds.AsksFor(item.Prefab, Tags.HeavyDivingGear)) { l.Divers++; }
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
                var uses = HomeScope.PlaceOf(item.Submarine) == HomePlace.Station ? l.StationUses : l.BoatUses;
                foreach (var recipe in fab.fabricationRecipes.Values) { foreach (var need in recipe.RequiredItems) { uses.UnionWith(need.ItemPrefabs); } }
            }
            foreach (var c in Character.CharacterList)
            {
                if (HomeScope.IsDweller(c))
                {
                    l.Residents++;
                    if (!IsGuard(c)) { continue; }
                    l.Guards++;
                    if (c.Inventory?.FindItem(IsGun, recursive: true) != null) { l.Armed++; }
                }
                else if (!c.Removed && !c.IsDead && c.IsHuman && Sides.IsCrew(c)) { l.Crew++; }
            }
            foreach (var kit in MedicalKnowledge.Kit()) { l.Kit[kit.Item] = kit.Need; }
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
        /// The wants of both sides from the counts. A stock target: the sub's own target, and what the station's machines, workstations and
        /// row in force want (<see cref="StockTargets.Row.Reserve"/> is what it keeps). Everything else by its kind.
        /// </summary>
        private static void SetSides(BalanceRow row)
        {
            var prefab = row.What;
            int margin = (int)Math.Round(Fixes.SurplusMargin.Value);
            if (row.Target is StockTarget t)
            {
                var sub = StockTargets.RowOf(t.Key);
                int want = sub?.Gap.Want ?? 0, keep = (sub != null ? KeepOf(sub.Gap) : 0) + margin, stays = sub?.Reserve ?? 0;
                int wanted = StockTargets.StationWant(t);
                if (t.Kind == StockKind.O2Tanks && t.Variant.Length == 0)
                {
                    row.Machines = Refuel.StationMachines(true);
                    if (row.BoatItems.Count > 0) { keep = Math.Max(keep, Upkeep.SubKeepOf(row.BoatItems[0])); }
                    wanted = DivingPosts + (row.Machines > 0 ? SparesTarget(true, row.Machines, HomeScope.Settings.ReserveOxygen, UsedThisStay(true)) : 0);
                }
                else if (t.Kind == StockKind.Suits) { wanted = Math.Max(wanted, DivingPosts); }
                row.Boat = new BalanceSide(row.BoatHave + (sub?.Making ?? 0), want, keep);
                row.Station = new BalanceSide(row.StationHave, wanted, stays);
                row.Cap = keep + wanted;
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
                        keep = Math.Max(keep, Math.Max(Upkeep.SubKeepOf(sample), SubStockWant(sample)));
                    }
                    row.Machines = Refuel.StationMachines(false);
                    row.Boat = new BalanceSide(row.BoatHave, keep, keep);
                    row.Station = new BalanceSide(row.StationHave, SparesTarget(false, row.Machines, HomeScope.Settings.ReserveFuel, UsedThisStay(false)), 0);
                    return;
                }
                case BalanceTier.Arms when row.Kind == StockKind.TurretAmmo:
                {
                    var (_, boat, station) = look.Loaders.TryGetValue(prefab, out var l) ? l : default;
                    int aboard = (int)Math.Ceiling(boat * (1f + AmmoStock.Settings.Reserve));
                    row.Boat = new BalanceSide(row.BoatHave, aboard, aboard + margin);
                    row.Station = new BalanceSide(row.StationHave, station * StationBoxes, station * StationBoxes);
                    return;
                }
                case BalanceTier.Arms when row.Key == GunKey:
                    row.Boat = new BalanceSide(row.BoatHave, 0, look.Crew + margin);
                    row.Station = new BalanceSide(row.StationHave, look.Guards - look.Armed, BalanceSide.All);
                    return;
                case BalanceTier.Arms:
                {
                    int rounds = Math.Max(LeastRounds, Math.Min(MostRounds, prefab.GetMaxStackSize(null)));
                    int guns = Math.Min(look.Guards, GunsFor(prefab, station: true));
                    row.Boat = new BalanceSide(row.BoatHave, 0, GunsFor(prefab, station: false) * rounds * 2);
                    row.Station = new BalanceSide(row.StationHave, guns * rounds, BalanceSide.All);
                    row.Cap = row.Boat.Keep;
                    return;
                }
                case BalanceTier.Food when row.Kind == StockKind.Medicine:
                {
                    int need = look.Kit.GetValueOrDefault(prefab.Identifier);
                    row.Boat = new BalanceSide(row.BoatHave, need, BalanceSide.All);
                    row.Station = new BalanceSide(row.StationHave, 0, Math.Max(StockTargets.Settings.StationKeep, look.Residents));
                    return;
                }
                case BalanceTier.Food:
                    row.Boat = new BalanceSide(row.BoatHave, 0, look.Crew + margin);
                    row.Station = new BalanceSide(row.StationHave, BalanceRules.Food(look.Residents, StepsAlone), BalanceSide.All);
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
        /// A material goes to where it is worked with, an ore to where it is taken apart (both sides: a share each). The crew's crafts take
        /// from the sub's stock alone, at the station's fabricator too (Fabrication.Usable), so the sub counts as a maker with either one.
        /// </summary>
        private static void SetMaking(BalanceRow row, ItemPrefab prefab)
        {
            bool station = look.StationUses.Contains(prefab), boat = station || look.BoatUses.Contains(prefab);
            if (!boat && !station)
            {
                (row.Boat, row.Station) = BalanceRules.Raw(row.BoatHave, row.StationHave, look.BoatBreaks, look.StationBreaks);
                return;
            }
            int stack = Math.Max(1, prefab.GetMaxStackSize(null));
            (row.Boat, row.Station) = BalanceRules.Material(row.BoatHave, row.StationHave, stack, boat, station);
            row.Batch = BalanceRules.Batch(Math.Max(row.Boat.Want, row.Station.Want));
            row.Cap = stack;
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
