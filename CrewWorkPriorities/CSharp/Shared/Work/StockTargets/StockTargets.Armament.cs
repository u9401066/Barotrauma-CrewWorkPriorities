using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A security officer can ask for one known feed or one long gun. Every batch requires a fresh decision.</summary>
    internal static partial class StockTargets
    {
        private const string PrepClaim = "ArmoryOrder";

        // Newly collected magazines have a carry claim, so a public-stock survey correctly ignores them.
        // Keep one exact receipt for the same officer. This never authorizes making the gun.
        private static void PrepareLongGun(Production p, Batch batch, double now)
        {
            ReleasePreparation(p);
            var officer = batch.Owner;
            var item = batch.Received.FirstOrDefault(i => !i.Removed && i.GetRootInventoryOwner() == officer &&
                Weapons.IsUsableAmmoFor(i, batch.Armament) && !Armory.InsideWeapon(i));
            if (item == null) { return; }
            p.Prepared = (officer, item, batch.Armament, Config.Version, now + 300);
            CarryLedger.Claim(officer, item, PrepClaim, "等候長槍請示", () => p.Prepared.Ammo == item &&
                GameClock.Now < p.Prepared.Until && p.Prepared.Version == Config.Version && !item.Removed &&
                !officer.Removed && !officer.IsDead && item.GetRootInventoryOwner() == officer && !Armory.InsideWeapon(item));
        }

        private static void ReleasePreparation(Production p)
        {
            var held = p.Prepared;
            p.Prepared = default;
            if (held.Ammo != null && !held.Ammo.Removed) { CarryLedger.Release(held.Officer, held.Ammo, PrepClaim); }
        }

        internal static bool PreparationMatches(bool holder, bool usable, bool unassigned, bool current) =>
            holder && usable && unassigned && current;

        private static bool PreparedFor(Production p, Character officer, WeaponInfo gun, double now)
        {
            var held = p.Prepared;
            var item = held.Ammo;
            if (item == null || item.Removed || held.Officer != officer || officer.Removed || officer.IsDead || held.Gun != gun) { return false; }
            return PreparationMatches(item.GetRootInventoryOwner() == officer && Pockets.Accessible(officer, item),
                !Armory.InsideWeapon(item) && Weapons.IsUsableAmmoFor(item, gun) && PlainFeed(gun, item.Prefab),
                !item.OrderedToBeIgnored && !item.IsSalvageMissionItem && !item.Illegitimate && !SupplySource.Claimed(item, out _),
                held.Version == Config.Version && now < held.Until);
        }

        private static bool ArmsOfficer(Character bot) => GearOn && Armory.Settings.Enabled && Aboard(bot) &&
            CombatRoles.IsSecurityJob(bot) && Config.GetProfile(bot)?.Arm is ArmEntry arm && arm.Priority > 0 &&
            Armory.WouldIssueTo(bot) && !Armory.Arming(bot);

        /// <summary>No private inventory, dedicated stock, assigned gear or ammunition as a source of parts.</summary>
        private static bool ArmoryPart(Item item, Character bot) =>
            item.GetRootInventoryOwner() is not Character && !item.IsSalvageMissionItem && !item.OrderedToBeIgnored &&
            !Precious.IsPrecious(item) && !SupplySource.Claimed(item, out _) && !Storage.InSalePile(item) &&
            !Storage.RoomPromised(item) && !Item.DeconstructItems.Contains(item) && !TakeGate.Keeps(item) &&
            Armory.AssaultCabinet(item.RootContainer, bot) && ItemCatalog.Of(item) is ItemFacts f &&
            !f.IsMedicine && !f.Emits && !f.Poisonous && PlainMetalOrNonAmmo(f) && !f.TurretAmmo && f.Weapon?.IsWeapon != true;

        // Vanilla iron and steel double as scrap cannon feed. Only loose metal from public stock qualifies.
        internal static bool PlainMetalOrNonAmmo(ItemFacts facts) =>
            facts.AmmoFor.Count == 0 || (facts.Prefab.Identifier.Value is "iron" or "steel" &&
            facts.Prefab.Tags.Contains("scrapcannonammo".ToIdentifier()) && facts.AmmoFor.All(g => g.Identifier == "scrapcannon"));

        private static bool EligibleGun(WeaponInfo info, ArmEntry arm)
        {
            if (info == null || arm == null || !info.IsWeapon || !info.Ranged || info.Score <= 0f ||
                info.Tier is not (WeaponTier.Sidearm or WeaponTier.Heavy) || info.Rounds.Count == 0 ||
                Precious.IsProtectedType(info.Prefab) || ItemBans.Banned(info.Prefab)) { return false; }
            var t = info.Traits;
            return t != null && t.Known && t.Ranged && t.Stows && !t.Tool && !t.Throwable && !t.Burns &&
                t.Blast <= 0f && t.Wall < WeaponTierRules.BigWall && t.Rounds > 0 &&
                (arm.Items.Length == 0 || arm.Items.Any(id => info.Prefab.Identifier == id || info.Prefab.Tags.Contains(id)));
        }

        /// <summary>Require a directly identified projectile. A container or an ammo tag alone proves nothing about the payload.</summary>
        internal static bool PlainFeed(WeaponInfo gun, ItemPrefab ammo)
        {
            if (gun == null || ammo == null || !gun.Rounds.Contains(ammo) || !Weapons.TaggedFor(ammo, gun) ||
                !PlainSupply(ammo) || ammo.ConfigElement?.Element is not XElement root ||
                gun.Prefab?.ConfigElement?.Element is not XElement weapon) { return false; }
            bool Matches(string id) => ammo.Identifier == id.ToIdentifier() || ammo.Tags.Contains(id.ToIdentifier());
            bool Accepts(XElement rule) => WeaponReader.RelatedIds(rule).Any(Matches) && !WeaponReader.ExcludedIds(rule).Any(Matches);
            if (!WeaponReader.Children(weapon, "RangedWeapon").SelectMany(WeaponReader.Contained).Any(Accepts) ||
                !WeaponReader.Children(weapon, "ItemContainer").SelectMany(c => c.Descendants())
                    .Any(e => WeaponReader.Is(e, "Containable") && Accepts(e))) { return false; }
            var round = ammo;
            if (gun.Magazines.Contains(ammo))
            {
                var insert = WeaponReader.Children(root, "ItemContainer").FirstOrDefault();
                string id = WeaponReader.Attr(insert, "spawnwithid");
                if (string.IsNullOrWhiteSpace(id) || !ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out round) ||
                    !PlainSupply(round) || root.Descendants().Any(e => WeaponReader.Is(e, "SpawnItem") &&
                    !string.Equals(WeaponReader.Attr(e, "identifiers"), id, StringComparison.OrdinalIgnoreCase))) { return false; }
            }
            if (round.ConfigElement?.Element is not XElement shot || !WeaponReader.Children(shot, "Projectile").Any() ||
                WeaponReader.Children(shot, "ItemContainer").Any() || shot.Descendants().Any(e => WeaponReader.Is(e, "SpawnItem"))) { return false; }
            var damage = Weapons.Shot(round);
            return damage.Hit > 0f && damage.Blast <= 0f;
        }

        private static bool PlainSupply(ItemPrefab item)
        {
            if (ItemBans.Banned(item) || Precious.IsProtectedType(item) ||
                ItemCatalog.Of(item) is not ItemFacts facts || facts.Emits || facts.IsMedicine || facts.Poisonous ||
                facts.TurretAmmo || item.ConfigElement?.Element is not XElement root) { return false; }
            foreach (var e in root.Descendants())
            {
                if (WeaponReader.Is(e, "Fire") || WeaponReader.Is(e, "Explosion") || WeaponReader.Is(e, "Throwable") ||
                    WeaponReader.Is(e, "MeleeWeapon") || WeaponReader.Is(e, "RangedWeapon")) { return false; }
                if (WeaponReader.Is(e, "Affliction") && WeaponReader.Attr(e, "identifier")?.ToLowerInvariant() is not
                    ("gunshotwound" or "bleeding" or "stun" or "lacerations" or "blunttrauma" or "internaldamage")) { return false; }
            }
            return true;
        }

        /// <summary>Re-read the officer's observation at approval, before fetching and again before spending anything.</summary>
        private static bool StillNeedsArms(Batch q)
        {
            if (!ArmsOfficer(q.Owner) || !EligibleGun(q.Armament, Config.GetProfile(q.Owner)?.Arm) || !PlainFeed(q.Armament, q.Feed) ||
                !Armory.InspectOrders(q.Owner, out bool heavy, out var gun, out int spare, out var stock)) { return false; }
            if (!q.Ammunition)
            {
                return !heavy && q.Product == q.Armament.Prefab && (q.PreparedAmmo == null ? stock.Contains(q.Feed) :
                    Mine.production.Prepared.Ammo == q.PreparedAmmo && PreparedFor(Mine.production, q.Owner, q.Armament, GameClock.Now));
            }
            if (Config.GetProfile(q.Owner).Arm.Ammo <= 0 || stock.Overlaps(q.Armament.Rounds)) { return false; }
            return q.Gun != null ? q.Gun == gun && spare == 0 : !heavy && q.Armament.Tier == WeaponTier.Heavy;
        }

        /// <summary>Before proposing a feed for a gun we lack, check one feasible follow-up on that same machine.
        /// These future materials are neither pledged nor authorised. The second order must pass all checks afresh.</summary>
        private static bool CanFollowWithGun(Batch first, List<Item> parts, IEnumerable<Character> crew)
        {
            if (!first.Ammunition || first.Gun != null) { return true; }
            var next = new Batch { Owner = first.Owner, Armament = first.Armament, Feed = first.Feed, Fab = first.Fab };
            foreach (var recipe in first.Armament.Prefab.FabricationRecipes.Values)
            {
                if (recipe.Amount != 1 || recipe.OutCondition <= 0 || recipe.RequiredMoney != 0 || recipe.HideForNonTraitors ||
                    !first.Fab.fabricationRecipes.ContainsKey(recipe.RecipeHash)) { continue; }
                next.Recipe = recipe;
                if (crew.Any(c => Eligible(next, c) && PartsFor(next, c, null, parts) != null)) { return true; }
            }
            return false;
        }

        /// <summary>One scan per review. A ready compatible pairing takes precedence over a new ammunition proposal.</summary>
        internal static Batch ArmoryOrder(List<Character> crew, double now)
        {
            var p = Mine.production;
            if (!MayRequest || p.Active.Any(a => a.Armament != null)) { return null; }
            if (p.Prepared.Ammo != null && !PreparedFor(p, p.Prepared.Officer, p.Prepared.Gun, now)) { ReleasePreparation(p); }
            var owner = p.Prepared.Officer ?? crew.FirstOrDefault(c => ArmsOfficer(c) && !Occupied(c));
            if (owner != null && (!crew.Contains(owner) || !ArmsOfficer(owner) || Occupied(owner))) { return null; }
            if (owner == null || !Armory.InspectOrders(owner, out bool heavy, out var gun, out int spare, out var stock)) { return null; }
            var arm = Config.GetProfile(owner).Arm;
            if (heavy && (gun == null || arm.Ammo <= 0)) { return null; }
            var fabs = OurFabs();
            var free = FreeMachines(fabs);
            if (free.Count == 0) { return null; }
            Batch Offer(WeaponInfo info, Item target, ItemPrefab feed, bool rounds, Item held = null)
            {
                var product = rounds ? feed : info.Prefab;
                foreach (var recipe in product.FabricationRecipes.Values)
                {
                    if (recipe.Amount < 1 || (!rounds && recipe.Amount != 1)) { continue; }
                    var q = new Batch { Owner = owner, Armament = info, Gun = target, Feed = feed, Recipe = recipe, PreparedAmmo = held };
                    if (p.Later.GetValueOrDefault(q.Key) > now || !IndependentRuns(q, fabs)) { continue; }
                    if (Quote(q, free, crew, null)) { return q; }
                }
                return null;
            }
            if (heavy && p.Prepared.Ammo != null) { ReleasePreparation(p); }
            if (!heavy && p.Later.GetValueOrDefault("armory/longgun") <= now)
            {
                if (p.Prepared.Ammo != null && EligibleGun(p.Prepared.Gun, arm))
                {
                    return Offer(p.Prepared.Gun, null, p.Prepared.Ammo.Prefab, false, p.Prepared.Ammo);
                }
                var choices = ItemCatalog.All.Select(f => f.Weapon).Where(w => w?.Tier == WeaponTier.Heavy &&
                    w.Prefab.FabricationRecipes.Count > 0 && EligibleGun(w, arm)).OrderByDescending(w => w.Score).ToList();
                foreach (var info in choices)
                {
                    var feed = stock.FirstOrDefault(a => PlainFeed(info, a));
                    if (feed != null && Offer(info, null, feed, false) is Batch order) { return order; }
                }
                if (arm.Ammo > 0 && p.Later.GetValueOrDefault("armory/preparation") <= now)
                {
                    foreach (var info in choices)
                    {
                        if (stock.Overlaps(info.Rounds)) { continue; }
                        foreach (var feed in info.Rounds.Where(a => PlainFeed(info, a)))
                        {
                            if (Offer(info, null, feed, true) is Batch order) { return order; }
                        }
                    }
                    if (now >= p.NextArmsReport)
                    {
                        p.NextArmsReport = now + 300;
                        Report(owner, Lines.Get("order.armblocked", "目前沒有可調用的長槍。還缺合適的彈藥或材料，請先檢查軍械庫。"));
                    }
                }
            }
            if (gun == null || spare > 0 || arm.Ammo <= 0 || !EligibleGun(Weapons.Get(gun), arm)) { return null; }
            var held = Weapons.Get(gun);
            foreach (var feed in held.Rounds.Where(a => PlainFeed(held, a)))
            {
                if (Offer(held, gun, feed, true) is Batch order) { return order; }
            }
            return null;
        }
    }
}
