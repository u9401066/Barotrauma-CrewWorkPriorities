using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>On-demand, read-only issue estimate for a boarding party. No crew inventory or station stock.</summary>
    internal static partial class Armory
    {
        /// <summary>Physical units in the public armory, loaded and spare together. A magazine never contributes rounds as well.</summary>
        internal readonly struct AssaultInventory
        {
            public readonly int Guns, Ready, Rounds, Magazines, Unknown, Fighters, Equipped;
            private readonly bool surveyed;
            public bool Enough => surveyed && Fighters > 0 && Equipped >= Fighters;

            internal AssaultInventory(int fighters, int guns, int ready, int rounds, int magazines, int unknown, int equipped, bool surveyed)
            {
                Fighters = Math.Max(0, fighters);
                Guns = guns;
                Ready = ready;
                Rounds = rounds;
                Magazines = magazines;
                Unknown = unknown;
                Equipped = equipped;
                this.surveyed = surveyed;
            }

            public string Detail => !surveyed ? "暫時無法盤點" :
                $"可再配 {Equipped} 人，槍 {Guns} 把（已裝 {Ready}），彈藥含已裝 {Rounds} 發、{Magazines} 匣，未判明 {Unknown} 件";

            public string Advice
            {
                get
                {
                    if (!surveyed) { return "請由艇上的我方人員確認公庫"; }
                    if (Fighters == 0) { return "先確認出擊人數"; }
                    if (Enough) { return $"可供 {Fighters} 人各一把已裝槍及至少一發或一匣相容備彈，出發前確認餘量"; }
                    var steps = new List<string>();
                    if (Guns < Fighters) { steps.Add($"補槍 {Fighters - Guns} 把"); }
                    int load = Math.Min(Fighters, Guns) - Ready;
                    if (load > 0) { steps.Add($"裝填 {load} 把"); }
                    int spare = Math.Min(Fighters, Ready) - Equipped;
                    if (spare > 0) { steps.Add($"為已裝槍補 {spare} 份相容備彈"); }
                    return $"出擊 {Fighters} 人尚缺 {Fighters - Equipped} 套，{string.Join("、", steps)}。每槍另備至少一發或一匣";
                }
            }
        }

        /// <summary>One physical item that feeds a gun. Opaque mod resources are never translated from condition into shots.</summary>
        internal enum AssaultFeed { Empty, Round, Magazine, Unknown }

        /// <summary>
        /// A local count by entity, independent of inventory order. One loaded gun and one different, compatible
        /// spare make a kit. Reassign a flexible gun's spare when another gun needs that particular one.
        /// </summary>
        internal sealed class AssaultTally
        {
            private readonly HashSet<int> guns = new HashSet<int>();
            private readonly HashSet<int> counted = new HashSet<int>();
            private readonly HashSet<int> loaded = new HashSet<int>();
            private readonly Dictionary<int, List<int>> ready = new Dictionary<int, List<int>>();
            private int rounds, magazines, unknown;

            internal void Gun(int id, bool usable)
            {
                if (guns.Add(id) && usable) { ready.Add(id, new List<int>()); }
            }

            private void Count(int id, AssaultFeed unit)
            {
                if (unit == AssaultFeed.Empty || !counted.Add(id)) { return; }
                if (unit == AssaultFeed.Round) { rounds++; }
                else if (unit == AssaultFeed.Magazine) { magazines++; }
                else { unknown++; }
            }

            internal void InGun(int id, AssaultFeed unit)
            {
                loaded.Add(id);
                Count(id, unit);
            }

            internal void Spare(int gun, int id, AssaultFeed unit)
            {
                if (!guns.Contains(gun) || loaded.Contains(id)) { return; }
                Count(id, unit);
                if ((unit is AssaultFeed.Round or AssaultFeed.Magazine) && ready.TryGetValue(gun, out var fits)) { fits.Add(id); }
            }

            // Follow compatible alternatives without recursing through a modded armory of arbitrary size.
            private void Pair(int start, Dictionary<int, int> owner, Dictionary<int, (int Gun, int Spare)> via, Queue<int> search)
            {
                via.Clear();
                search.Clear();
                search.Enqueue(start);
                while (search.Count > 0)
                {
                    int gun = search.Dequeue();
                    foreach (int spare in ready[gun])
                    {
                        if (loaded.Contains(spare)) { continue; }
                        if (owner.TryGetValue(spare, out int usingIt))
                        {
                            if (via.TryAdd(usingIt, (gun, spare))) { search.Enqueue(usingIt); }
                            continue;
                        }
                        owner[spare] = gun;
                        while (gun != start)
                        {
                            var back = via[gun];
                            owner[back.Spare] = back.Gun;
                            gun = back.Gun;
                        }
                        return;
                    }
                }
            }

            internal AssaultInventory Report(int fighters)
            {
                var owner = new Dictionary<int, int>();
                var via = new Dictionary<int, (int Gun, int Spare)>();
                var search = new Queue<int>();
                foreach (int gun in ready.Keys) { Pair(gun, owner, via, search); }
                return new AssaultInventory(fighters, guns.Count, ready.Count, rounds, magazines, unknown, owner.Count, surveyed: true);
            }
        }

        /// <summary>Check the holder itself before reading its first slot. IsLocked checks its enclosing chain.</summary>
        private static bool AssaultOpen(Item holder, Character officer)
        {
            if (holder.OwnInventory == null || holder.OwnInventory.Locked || TakeGate.Keeps(holder) ||
                holder.HasTag(Tags.DontTakeItems) || holder.HasTag(Tags.DontTakeItemsUnlessEmergency) ||
                Storage.IsSalePile(holder) || DeconBins.IsBin(holder) || IsLocked(holder, officer)) { return false; }
            foreach (var container in holder.GetComponents<ItemContainer>())
            {
                if (!container.HasRequiredItems(officer, addMessage: false)) { return false; }
            }
            return true;
        }

        /// <summary>Own, unclaimed stock only. Avoid TakeGate.May, whose refusals are journalled as attempted pickups.</summary>
        private static bool AssaultFree(Item item, Character officer) =>
            Weapons.Works(item) && !item.HiddenInGame &&
            item.GetRootInventoryOwner() is not Character && WorldState.IsCrewSub(item.Submarine ?? item.RootContainer?.Submarine) &&
            !TakeGate.Keeps(item) && !Storage.InSalePile(item) && !Storage.RoomPromised(item) &&
            !item.HasTag(Tags.DontTakeItems) && !item.HasTag(Tags.DontTakeItemsUnlessEmergency) &&
            Loadout.IsRestockSource(item, officer, evenBanned: false) && HomeScope.SalvageOrigin(item) == HomePlace.Sub &&
            !IsLocked(item, officer) && PlayersLeaveIt(item, laidDown: false);

        /// <summary>
        /// Count a direct projectile once. A magazine may keep just one projectile as a template and track the
        /// rest by condition. A live projectile vouches for the magazine, never for a number of rounds in it.
        /// </summary>
        private static AssaultFeed AssaultUnit(Item item, Character officer)
        {
            if (item.GetComponent<Projectile>() != null) { return AssaultFeed.Round; }
            if (item.OwnInventory == null) { return AssaultFeed.Unknown; }
            // The feed itself was accessible. A sealed inner inventory proves neither a shot nor an empty magazine.
            if (!AssaultOpen(item, officer)) { return AssaultFeed.Unknown; }
            bool opaque = false;
            foreach (var child in item.OwnInventory.AllItems)
            {
                if (child == null || child.Removed || child.Condition <= 0f || child.Container != item || HomeScope.NotOurs(child)) { continue; }
                if (child.GetComponent<Projectile>() != null) { return AssaultFeed.Magazine; }
                opaque = true;
            }
            return opaque ? AssaultFeed.Unknown : AssaultFeed.Empty;
        }

        /// <summary>Only a recognised load and the gun's own component requirements together establish readiness.</summary>
        private static bool AssaultLoaded(Item gun, Character officer, WeaponInfo info, AssaultTally tally)
        {
            if (!AssaultOpen(gun, officer)) { return false; }
            bool live = false, visible = true;
            foreach (var feed in gun.OwnInventory.AllItems)
            {
                if (feed?.Container != gun || feed.Removed || feed.Condition <= 0f || !Weapons.TaggedFor(feed.Prefab, info)) { continue; }
                // IsLoaded may inspect any tagged insert's contents. Do not call it across an inaccessible insert.
                if (!AssaultFree(feed, officer)) { visible = false; continue; }
                if (feed.OwnInventory != null && !AssaultOpen(feed, officer)) { visible = false; continue; }
                if (!Weapons.IsUsableAmmoFor(feed, info)) { continue; }
                var unit = AssaultUnit(feed, officer);
                tally.InGun(feed.ID, unit);
                if (unit is AssaultFeed.Round or AssaultFeed.Magazine) { live = true; }
            }
            return live && visible && IsLoaded(gun, officer, info);
        }

        /// <summary>Shared fixed storage or an accessible crate on its shelf, checked before reading its inventory.</summary>
        internal static bool AssaultCabinet(Item box, Character officer) =>
            box != null && officer != null && Storage.IsStorage(box) && Storage.MayTakeFrom(box) && AssaultOpen(box, officer) &&
            HomeScope.SalvageOrigin(box) == HomePlace.Sub && PlayersLeaveIt(box, laidDown: false);

        /// <summary>
        /// Start at the crew's indexed fixed cabinets, never at a character, loose bag, station, or the world item list.
        /// A crate on an accessible shelf is itself checked before looking inside it.
        /// </summary>
        internal static AssaultInventory AssaultStock(Character officer, int fighters)
        {
            if (!Config.IsAuthority || officer == null || officer.Removed || officer.IsDead || !officer.IsHuman ||
                !Sides.IsCrew(officer) || HomeScope.IsDweller(officer) || !WorldState.IsCrewSub(officer.Submarine))
            {
                return new AssaultInventory(fighters, 0, 0, 0, 0, 0, 0, surveyed: false);
            }
            var tally = new AssaultTally();
            var guns = new List<Item>();
            var supplies = new List<Item>();
            ReadArmory(officer, guns, supplies, tally);
            foreach (var spare in supplies)
            {
                if (!FreeOfTrip(spare)) { continue; }
                AssaultFeed? unit = null;
                foreach (var gun in guns)
                {
                    if (!Weapons.IsAmmoFor(spare, Weapons.Get(gun))) { continue; }
                    unit ??= AssaultUnit(spare, officer);
                    if (unit != AssaultFeed.Unknown && !Weapons.IsUsableAmmoFor(spare, Weapons.Get(gun))) { continue; }
                    tally.Spare(gun.ID, spare.ID, unit.Value);
                }
            }
            return tally.Report(fighters);
        }

        /// <summary>Use the same accessible fixed cabinets for the assault tally and for an officer's production request.</summary>
        private static void ReadArmory(Character officer, List<Item> guns, List<Item> supplies, AssaultTally tally)
        {
            bool loading = rackWeapon != null && (rackTrip != null || RackTime);
            var visited = new HashSet<Item>();
            void ReadCabinet(Item box)
            {
                if (!AssaultCabinet(box, officer)) { return; }
                foreach (var item in box.OwnInventory.AllItems)
                {
                    if (item?.Container != box || item.Removed || !visited.Add(item)) { continue; }
                    if (Storage.ShelfOf(item) == box)
                    {
                        if (AssaultFree(item, officer)) { ReadCabinet(item); }
                        continue;
                    }
                    if (Weapons.Get(item) is { IsWeapon: true, Ranged: true, Tier: WeaponTier.Heavy or WeaponTier.Sidearm } info)
                    {
                        if (!AssaultFree(item, officer) || !IsLoose(item) || Promised(item) || Sidearm.Reserved(item) || (loading && item == rackWeapon) ||
                            item.GetComponent<RangedWeapon>() == null) { continue; }
                        guns.Add(item);
                        tally?.Gun(item.ID, AssaultLoaded(item, officer, info, tally));
                    }
                    else if ((!loading || !SameStack(item, rackRounds)) && ItemCatalog.Of(item)?.AmmoFor.Count > 0 && AssaultFree(item, officer)) { supplies.Add(item); }
                }
            }
            foreach (var box in ItemScan.Of(ScanBucket.FixedContainer))
            {
                if (box != null && !box.Removed && box.ParentInventory == null && WorldState.IsCrewSub(box.Submarine)) { ReadCabinet(box); }
            }
        }

        /// <summary>Read a single officer's supplies and public stores only. A carried gun must never be counted as public stock.</summary>
        internal static bool InspectOrders(Character officer, out bool anyHeavy, out Item gun, out int spare, out HashSet<ItemPrefab> freeAmmo)
        {
            anyHeavy = false;
            gun = null;
            spare = 0;
            freeAmmo = new HashSet<ItemPrefab>();
            if (officer == null || !Config.IsAuthority || !Config.IsManagedBot(officer) || officer.IsIncapacitated || officer.Inventory == null ||
                HomeScope.IsDweller(officer) || !WorldState.IsCrewSub(officer.Submarine)) { return false; }
            var guns = new List<Item>();
            var supplies = new List<Item>();
            ReadArmory(officer, guns, supplies, null);
            foreach (var item in officer.Inventory.FindAllItems(recursive: true))
            {
                if (!Weapons.Works(item) || !Pockets.Accessible(officer, item) || item.Illegitimate || item.OrderedToBeIgnored ||
                    item.HiddenInGame || item.IsSalvageMissionItem || InsideWeapon(item) || SupplySource.Claimed(item, out _) ||
                    CarryLedger.LiveClaim(officer, item, GameClock.Now) != null) { continue; }
                if (Weapons.Get(item) is { IsWeapon: true, Ranged: true, Tier: WeaponTier.Heavy or WeaponTier.Sidearm } &&
                    item.GetComponent<RangedWeapon>() != null) { guns.Add(item); }
                else if (ItemCatalog.Of(item)?.AmmoFor.Count > 0) { supplies.Add(item); }
            }
            foreach (var ammoItem in supplies)
            {
                if (!FreeOfTrip(ammoItem) || SupplySource.Claimed(ammoItem, out _) ||
                    AssaultUnit(ammoItem, officer) is not (AssaultFeed.Round or AssaultFeed.Magazine)) { continue; }
                foreach (var prefab in ItemCatalog.Of(ammoItem).AmmoFor)
                {
                    if (Weapons.IsUsableAmmoFor(ammoItem, Weapons.Get(prefab))) { freeAmmo.Add(ammoItem.Prefab); break; }
                }
            }
            foreach (var item in guns)
            {
                if (Weapons.Get(item).Tier == WeaponTier.Heavy) { anyHeavy = true; break; }
            }
            foreach (var item in guns)
            {
                var info = Weapons.Get(item);
                if ((anyHeavy ? info.Tier != WeaponTier.Heavy : item.GetRootInventoryOwner() != officer) ||
                    info.Ammo.Length == 0 || info.Rounds.Count == 0 || !AssaultOpen(item, officer) ||
                    SupplySource.Claimed(item, out _) || freeAmmo.Overlaps(info.Rounds)) { continue; }
                // A sealed or mod-specific insert is not proof of an empty gun.
                if (UnknownInsert(item, officer, info)) { continue; }
                bool loaded = IsLoaded(item, officer, info);
                if (gun == null || !loaded) { gun = item; }
                if (!loaded) { break; }
            }
            return true;
        }

        private static bool UnknownInsert(Item gun, Character officer, WeaponInfo info)
        {
            foreach (var item in gun.OwnInventory.AllItems)
            {
                if (item != null && item.Condition > 0f && Weapons.TaggedFor(item.Prefab, info) &&
                    AssaultUnit(item, officer) == AssaultFeed.Unknown) { return true; }
            }
            return false;
        }
    }
}
