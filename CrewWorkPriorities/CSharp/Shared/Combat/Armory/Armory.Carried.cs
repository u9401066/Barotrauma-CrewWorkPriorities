// 2.26.2: the guns and rounds a bot has on it, read once for every rule about them (Domain/Gear/GunRules.cs): who may be given another
// gun, which rounds are fetched, what tidying leaves, what goes into the cabinet the bot stands at.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What a bot carries of guns and rounds, and what of it stays.</summary>
    internal static partial class Armory
    {
        /// <summary>The guns on one bot, and as <see cref="GunRules"/> sees them.</summary>
        private sealed class Belt
        {
            public readonly List<Item> Guns = new List<Item>();
            public readonly List<GunOnBot> Facts = new List<GunOnBot>();
        }

        /// <summary>Within this of the cabinet (pixels) a bot can still put something into it.</summary>
        private const float AtCabinet = 250f;

        /// <summary>The guns on the bot now.</summary>
        private static Belt BeltOf(Character bot, ArmEntry arm)
        {
            var belt = new Belt();
            if (bot?.Inventory == null || arm == null) { return belt; }
            var everyday = Sidearm.Everyday(bot);
            foreach (var gun in bot.Inventory.FindAllItems(Weapons.IsWeapon, recursive: true))
            {
                float score = Weapons.Works(gun) && Rated(arm, gun, bot, arm.Ammo, CanFetch(bot)) is float rated ? rated : 0f;
                bool own = Tidy.IsGiven(gun, bot) || Tidy.IsLoadout(bot, gun) || Escort.IsKit(gun, bot);
                belt.Guns.Add(gun);
                belt.Facts.Add(new GunOnBot(Weapons.Get(gun).Tier, score > UselessScore, gun == everyday, own, IsIssued(gun), score));
            }
            return belt;
        }

        /// <summary>Heavy weapons are out for a cause that still stands and is this bot's (an order to fight is only its own).</summary>
        private static bool HeavyTime(Character bot) => Drawing && !Cleared && (!Sidearm.Tiers || HeavyNow) && (cause != DrawCause.Order || CombatRoles.OrderedToFight(bot));

        /// <summary>
        /// The gun the rounds are fetched for: the heavy one it has, however low it runs, else its best. (By the best of the moment a
        /// rifle with half a magazine lost to the pistol, and the bot was sent for another rifle.)
        /// </summary>
        private static Item FightGun(Character bot, ArmEntry arm)
        {
            if (Sidearm.Tiers)
            {
                var belt = BeltOf(bot, arm);
                int heavy = GunRules.Heavy(belt.Facts);
                if (heavy >= 0) { return belt.Guns[heavy]; }
            }
            return BestHeld(bot, arm, out _);
        }

        /// <summary>
        /// What tidying leaves on the bot: the guns that stay (<see cref="GunRules.Stays"/>), and for each up to
        /// <see cref="GunRules.Keep"/> spare rounds, the fullest first. Rounds for no gun it keeps are nobody's.
        /// </summary>
        internal static void KeepGuns(Character bot, IReadOnlyCollection<Item> all, Dictionary<Item, string> kept)
        {
            if (Config.GetProfile(bot)?.Arm is not ArmEntry arm) { return; }
            var belt = BeltOf(bot, arm);
            bool heavyTime = HeavyTime(bot);
            for (int i = 0; i < belt.Guns.Count; i++)
            {
                if (!GunRules.Stays(belt.Facts, i, heavyTime)) { continue; }
                var gun = belt.Guns[i];
                var g = belt.Facts[i];
                if (g.Everyday) { kept.TryAdd(gun, "常備武器"); }
                else if (g.Tier == WeaponTier.Heavy && !g.Own) { kept.TryAdd(gun, "這場用的重火力"); }
                if (Weapons.Get(gun) is not { Ranged: true } info || info.Rounds.Count == 0) { continue; }
                float units = 0f, most = GunRules.Keep(Sidearm.Settings.Ammo, arm.Ammo);
                foreach (var rounds in all.Where(r => !kept.ContainsKey(r) && Weapons.IsUsableAmmoFor(r, info) && !InsideWeapon(r)).OrderByDescending(r => r.ConditionPercentage))
                {
                    if (units >= most) { break; }
                    kept.TryAdd(rounds, g.Everyday ? "常備武器的備彈" : $"{gun.Name} 的備彈");
                    units += Weapons.AmmoUnits(rounds);
                }
            }
        }

        /// <summary>The loose rounds on the bot that fit no gun of its but <paramref name="leaving"/>, one per stack (a player's gift stays).</summary>
        internal static List<Item> RoundsLeftOver(Character bot, Item leaving)
        {
            var left = new List<Item>();
            if (bot?.Inventory == null) { return left; }
            var guns = bot.Inventory.FindAllItems(i => i != leaving && Weapons.Get(i).WeaponLike, recursive: true);
            var carry = Config.GetProfile(bot) is Profile profile ? Loadout.CarryFor(bot, profile) : null;
            foreach (var unit in CarryLedger.Units(bot))
            {
                var item = unit.Item;
                // A round or a magazine, not steel for a scrap cannon; not a spear that is a weapon itself.
                if ((item.GetComponent<Projectile>() == null && item.OwnInventory == null) || Weapons.Get(item).WeaponLike || Tidy.IsGiven(item, bot)) { continue; }
                if (ItemCatalog.Of(item)?.AmmoFor.Any(p => Weapons.Get(p) is { IsWeapon: true, Ranged: true }) != true) { continue; }
                // What its profile has it carry would only be fetched again.
                if (carry?.Any(e => e.Matches(item)) == true) { continue; }
                // Nor what it brings somebody else (a claim still stands).
                if (!guns.Any(g => Weapons.IsAmmoFor(item, Weapons.Get(g))) && CarryLedger.LiveClaim(bot, item, GameClock.Now) == null) { left.Add(item); }
            }
            return left;
        }

        /// <summary>
        /// The bot stands at a cabinet it has just taken a gun from or put one into: the gun this one takes the place of goes in there, and
        /// so do the rounds that fit none of its guns any more. No walk for it, nothing on the floor; what the cabinet doesn't take
        /// stays for tidying in the calm. Never <paramref name="taken"/>, the one it has just come for: without an everyday gun (&lt;Sidearm
        /// maxrank&gt;, enabled="false"), or for one the profile names, the rule alone would send that one straight back.
        /// </summary>
        internal static void LeaveHere(Character bot, ItemContainer cabinet, Item taken)
        {
            if (cabinet?.Item == null || cabinet.Item.Removed || bot?.Inventory == null || Config.GetProfile(bot)?.Arm is not ArmEntry arm || LeftBe(bot) != null) { return; }
            if (!cabinet.Item.HasAccess(bot) || Vector2.DistanceSquared(bot.WorldPosition, cabinet.Item.WorldPosition) > AtCabinet * AtCabinet) { return; }
            var belt = BeltOf(bot, arm);
            bool heavyTime = HeavyTime(bot);
            bool Remains(int i) => belt.Guns[i] == taken || GunRules.Stays(belt.Facts, i, heavyTime);
            bool armed = Enumerable.Range(0, belt.Guns.Count).Any(i => belt.Facts[i].Feeds && Remains(i));
            for (int i = 0; i < belt.Guns.Count; i++)
            {
                var gun = belt.Guns[i];
                // Never the last thing it can fight with, nor what somebody else has a claim on (an escort's kit, vanilla's fight).
                if (!armed || Remains(i) || gun.ParentInventory is not CharacterInventory) { continue; }
                if (!IsIssued(gun) && CarryLedger.LiveClaim(bot, gun, GameClock.Now) != null) { continue; }
                if (PutIn(bot, gun, cabinet, null)) { issued.Remove(gun); }
            }
            foreach (var first in RoundsLeftOver(bot, null))
            {
                foreach (var one in (first.ParentInventory?.AllItems.Where(i => i.Prefab == first.Prefab) ?? Enumerable.Empty<Item>()).ToList())
                {
                    if (!Tidy.IsGiven(one, bot) && !PutIn(bot, one, cabinet, first)) { break; }
                }
            }
        }

        /// <summary>
        /// One thing into the cabinet the bot stands at, if it may be stored there and there is a place nobody else is bringing something for;
        /// rounds (<paramref name="like"/>) only where they belong: their home by the storage plan, or beside others of the kind.
        /// </summary>
        private static bool PutIn(Character bot, Item item, ItemContainer cabinet, Item like)
        {
            if (!HomeScope.MayStore(item, cabinet.Item) || !Storage.HasPlace(cabinet, item, bot)) { return false; }
            if (like != null && !cabinet.Inventory.AllItems.Any(i => i.Prefab == item.Prefab) && Storage.HomeFor(item, bot) != cabinet) { return false; }
            if (!cabinet.Inventory.TryPutItem(item, bot)) { return false; }
            Log.Detail(LogArea.Combat, $"[CWP 軍械] {bot.Name} 順手把 {item.Name} 放進 {cabinet.Item.Name}（身上用不到了）");
            return true;
        }

        /// <summary>
        /// Why the bot's guns and pockets are left alone now (null: they aren't): someone has hold of it or its things open (vanilla lets
        /// nobody walk then: on 12-24 every trip begun in that time ended as "no way there"), or a player changed its gear a moment
        /// ago. What he takes off is meant to be off: it was fetched again within a second. With intruders inside only the hold counts.
        /// <paramref name="since"/>: what he changed before then doesn't count (an order given after it asks for more).
        /// </summary>
        internal static string LeftBe(Character bot, double since = double.NegativeInfinity)
        {
            // Down: the gun it was on its way to is for somebody who can use it.
            if (bot.IsIncapacitated) { return "倒下了"; }
            if (PlayerWatch.HandsOn(bot) != null || (bot.SelectedBy is Character by && by != bot && !by.Removed && !by.IsDead && Sides.IsCrew(by))) { return "有人扶著他或正在看他身上"; }
            return !wasBoarded && Ownership.Dressed(bot, since) ? "玩家剛換過他的裝備" : null;
        }
    }
}
