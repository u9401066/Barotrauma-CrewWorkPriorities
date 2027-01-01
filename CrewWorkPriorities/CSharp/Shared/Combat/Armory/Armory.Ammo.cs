using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Ammunition: what fits, how much there is, what a weapon is worth with it.</summary>
    internal static partial class Armory
    {
        /// <summary>
        /// Rounds for the gun the bot fights with, up to its profile's &lt;Arm ammo&gt;. 2.26.2: a particular stack out of a cabinet it can
        /// open, the kind it has already first (vanilla's search by tag finds nothing on the boat from the station); how soon after the
        /// last trip and with what room is <see cref="GunRules.MayGoForRounds"/>'s.
        /// </summary>
        private static void EnsureAmmo(Character bot, ArmEntry arm, AIObjectiveManager manager, Item weapon, double now)
        {
            var info = Weapons.Get(weapon);
            if (info == null || info.Ammo.Length == 0) { return; }
            float units = SpareAmmo(bot, info);
            if (ammo.TryGetValue(bot, out var state) && state.Objective != null)
            {
                if (manager.Objectives.Contains(state.Objective)) { return; }
                bool noWay = state.Objective.Abandon && LeftBe(bot) == null, brought = units > state.UnitsAtStart;
                // Cut short (held, called off, no way there) says nothing about the pockets: a dry gun doesn't wait half a minute for it.
                state.Gained = brought || !state.Objective.IsCompleted;
                state.Objective = null;
                // 8C-12 (review combat-8): a sortie's top-up counts once rounds were really picked up.
                if (state.Sortie && brought) { SortieTopUps++; }
                state.Sortie = false;
                state.EndedAt = now;
                // Somebody else took them first: nobody's way is blocked.
                if (noWay && !brought && state.Rounds is { Removed: false } left && left.GetRootInventoryOwner() is not Character) { failed[(bot, state.Rounds.RootContainer ?? state.Rounds)] = now + FailCooldown; }
            }
            int want = Math.Max(arm.Ammo, IsLoaded(weapon, bot, info) ? 0 : 1);
            if (units >= want) { return; }
            bool dry = Dry(weapon, bot, info), room = Sidearm.RoomForAmmo(bot, info);
            // Dry, and no other gun on it that shoots: only then do the rounds come before everything.
            bool helpless = dry && !HasOtherGun(bot, weapon);
            // Vanilla would drop what it holds (this gun, or the pistol it fights with) to have a hand for the magazine.
            if (dry && !room && !helpless && bot.HeldItems.Any()) { return; }
            if (!GunRules.MayGoForRounds(state == null ? double.PositiveInfinity : now - state.EndedAt, state?.Gained == true, state != null && units <= state.UnitsAtStart, dry, room))
            {
                return;
            }
            // Nothing that fits and still shoots within reach: no point searching the cabinets mid-fight.
            if (AmmoSupply(info, bot) <= 0f) { return; }
            // 2.25.0: spare rounds are fetched by the heavy weapon's rule (Armory.Draw.cs): back before the enemy, by a clear way. A
            // dry gun is worth no more than none: its rounds are fetched whatever the clock says (2.26.2: not by a bot that has a loaded
            // pistol besides: it left the fight for them).
            bool hurry = Sidearm.Tiers && !helpless;
            if (hurry && WhyNoRounds(bot, info, now) is string stay)
            {
                NoteStay(bot, weapon, $"先不去拿備彈，{stay}");
                return;
            }

            float priority = ArmPriority(arm) - AmmoPriorityOffset;
            var active = Executor.Trips.Active(manager, out var activeInfo);
            if (active != null && activeInfo.Priority >= priority) { return; }
            if (BestRounds(bot, weapon, info, hurry, now) is not Item rounds) { return; }
            Executor.Trips.Prune(manager, below: priority);

            var objective = new AIObjectiveGetItem(bot, rounds, manager, equip: false)
            {
                MustBeSpecificItem = true,
                TakeWholeStack = true,
                AllowStealing = false,
                SpeakIfFails = false
            };
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Ammo, string.Join("/", info.Ammo), priority, DrawCond)
            {
                // 2.26.2: out of our station's stock they are the crew's own from then on (else the recall had it put them back). Asked of
                // the stack, not of where the bot stands: such a trip ends with the station's alarm, one to the sub's cabinet doesn't.
                FromStation = HomeScope.LyingPlace(rounds) == HomePlace.Station
            });
            if (state == null)
            {
                state = new AmmoState();
                ammo[bot] = state;
            }
            state.Objective = objective;
            state.Gun = weapon;
            state.Rounds = rounds;
            state.UnitsAtStart = units;
            supplyCache.Clear();
        }

        /// <summary>Ammunition for the weapon the bot may get: it still shoots, the sub's own, loose, in a cabinet it can open, and not just laid down by a player.</summary>
        internal static bool MayFetch(Item item, WeaponInfo info, Character bot) =>
            AvailableRound(item, info, bot) && !IsLocked(item, bot);

        /// <summary>Recheck a cached round's contents and ownership. Another trip may already have claimed it.</summary>
        private static bool AvailableRound(Item item, WeaponInfo info, Character bot)
        {
            if (!Weapons.IsUsableAmmoFor(item, info) || InsideWeapon(item) || !Loadout.IsRestockSource(item, bot) ||
                !PlayersLeaveIt(item, laidDown: false) || item.Container?.HasTag(DontTakeItems) == true) { return false; }
            if (rackTrip != null && !rackTrip.IsCompleted && !rackTrip.Abandon && SameStack(item, rackRounds)) { return false; }
            return FreeOfTrip(item, bot);
        }

        /// <summary>TakeWholeStack reserves the whole source slot until pickup, including its other entities.</summary>
        private static bool SameStack(Item item, Item target)
        {
            if (item == target) { return true; }
            if (target == null || target.Removed || item.ParentInventory is not Inventory inventory ||
                target.ParentInventory != inventory || target.Prefab != item.Prefab) { return false; }
            int slot = inventory.FindIndex(target);
            return slot >= 0 && inventory.FindIndex(item) == slot;
        }

        private static bool FreeOfTrip(Item item, Character bot = null)
        {
            foreach (var claim in ammo)
            {
                if (claim.Key != bot && claim.Value.Objective != null && SameStack(item, claim.Value.Rounds) && UnderWay(claim.Key, claim.Value)) { return false; }
            }
            return true;
        }

        /// <summary>Prefer a familiar load among similar choices. A nearly spent magazine should lose to a full compatible one nearby.</summary>
        private static Item BestRounds(Character bot, Item weapon, WeaponInfo info, bool hurry, double now)
        {
            var known = bot.Inventory.FindItem(i => Weapons.IsUsableAmmoFor(i, info) && (i.Container == weapon || !InsideWeapon(i)), recursive: true)?.Prefab;
            Item best = null;
            float bestFar = float.PositiveInfinity;
            foreach (var item in AmmoAboard(info, now))
            {
                if (item.Removed || item.GetRootInventoryOwner() is Character) { continue; }
                float distance = Math.Max(100f, Vector2.Distance(bot.WorldPosition, item.WorldPosition));
                float far = distance / MathHelper.Clamp(item.ConditionPercentage / 100f, 0.05f, 1f);
                if (item.Prefab == known) { far *= 0.8f; }
                if (far >= bestFar) { continue; }
                if (FailedLately(bot, item) || !MayFetch(item, info, bot) || (hurry && LateFor(bot, item, now) != null)) { continue; }
                best = item;
                bestFar = far;
            }
            return best;
        }

        /// <summary>The bot's trip for rounds is still on its list.</summary>
        private static bool UnderWay(Character bot, AmmoState state) => state.Objective != null && ManagerOf(bot)?.Objectives.Contains(state.Objective) == true;

        /// <summary>Not a round for it, in it or in the pockets.</summary>
        private static bool Dry(Item weapon, Character bot, WeaponInfo info) => info.Ammo.Length > 0 && !IsLoaded(weapon, bot, info) && SpareAmmo(bot, info) <= 0f;

        /// <summary>2.26.2: besides this one the bot has a gun that shoots, or rounds on it for one (a stunner or a tool doesn't count).</summary>
        private static bool HasOtherGun(Character bot, Item but) =>
            bot.Inventory.FindAllItems(i => i != but && Weapons.IsWeapon(i) && Weapons.Works(i), recursive: true)
                .Any(g => Weapons.Get(g) is { Ranged: true } info && info.Tier != WeaponTier.Special && !Dry(g, bot, info));

        /// <summary>2.25.0: why the bot doesn't go for spare rounds now: it is in the fight, or would be late from every cabinet that has some (null: it may go).</summary>
        private static string WhyNoRounds(Character bot, WeaponInfo info, double now)
        {
            if (wasBoarded && CombatRoles.Engaged(bot, out _)) { return "敵人就在旁邊"; }
            string late = null;
            foreach (var item in AmmoAboard(info, now))
            {
                if (item.Removed || item.GetRootInventoryOwner() is Character || !MayFetch(item, info, bot)) { continue; }
                if (LateFor(bot, item, now) is not string why) { return null; }
                late ??= why;
            }
            return late;
        }

        /// <summary>2.25.0: once a second in a boarding: a trip for spare rounds the enemy would beat after all is called off (not those of a dry gun that is all it has).</summary>
        private static void CallOffRounds()
        {
            foreach (var pair in ammo)
            {
                var bot = pair.Key;
                var state = pair.Value;
                if (state.Objective is not AIObjectiveGetItem trip || state.Gun == null || state.Gun.Removed || ManagerOf(bot) is not AIObjectiveManager m || !m.Objectives.Contains(trip)) { continue; }
                if (Weapons.Get(state.Gun) is not WeaponInfo info || (Dry(state.Gun, bot, info) && !HasOtherGun(bot, state.Gun))) { continue; }
                string why = trip.TargetItem is Item rounds ? WhyLate(bot, rounds) : Cleared ? "敵人清掉了" : CombatRoles.Engaged(bot, out _) ? "敵人到了" : null;
                if (why == null) { continue; }
                Executor.Trips.Drop(m, trip, Cleared ? TripEnd.Pruned : TripEnd.Preempted, why);
                if (Cleared) { continue; }
                calledOff++;
                NoteStay(bot, state.Gun, $"不去拿備彈了，{why}");
            }
        }

        /// <summary>
        /// Spare ammo that still shoots, in carried-stack units (a pocket stack of shells, two full magazines = 1),
        /// excluding what is loaded; a half-empty magazine counts half, a spent one not at all.
        /// </summary>
        public static float SpareAmmo(Character bot, WeaponInfo info)
        {
            float units = 0f;
            if (bot?.Inventory == null || info == null || info.Ammo.Length == 0) { return units; }
            foreach (var item in bot.Inventory.FindAllItems(i => Weapons.IsUsableAmmoFor(i, info), recursive: true))
            {
                if (InsideWeapon(item)) { continue; }
                units += Weapons.AmmoUnits(item);
            }
            return (float)Math.Round(units, 3);
        }

        /// <summary>
        /// Everything stored aboard that is a round of some hand weapon, read in one pass (2.26.2: each kind of gun went through every
        /// item aboard for its own rounds, and all of them in the same second: up to 67 ms).
        /// </summary>
        private static List<Item> roundsAboard => Mine.roundsAboard;
        private static ref double roundsAt => ref Mine.roundsAt;

        private static List<Item> RoundsAboard(double now)
        {
            if (now - roundsAt < AmmoListTime && now >= roundsAt) { return roundsAboard; }
            roundsAt = now;
            roundsAboard.Clear();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !(ItemCatalog.Of(item)?.AmmoFor.Count > 0) || item.GetRootInventoryOwner() is Character || InsideWeapon(item)) { continue; }
                if (item.Container?.HasTag(DontTakeItems) != true && PlayersLeaveIt(item, laidDown: false)) { roundsAboard.Add(item); }
            }
            return roundsAboard;
        }

        /// <summary>Cabinet rights and supply totals are shared only within a single plan tick.</summary>
        private static Dictionary<(Character, Item), bool> shut => Mine.shut;

        private static bool Shut(Item rounds, Character bot)
        {
            if (!rounds.IsInteractable(bot)) { return true; }
            if (rounds.Container == null) { return false; }
            if (!shut.TryGetValue((bot, rounds.Container), out bool locked)) { shut[(bot, rounds.Container)] = locked = IsLocked(rounds, bot); }
            return locked;
        }

        private const double AmmoListTime = 5.0;
        private static Dictionary<ItemPrefab, (double Time, List<Item> Items)> ammoLists => Mine.ammoLists;

        /// <summary>
        /// The stored ammunition for this kind of weapon, whoever asks, a few seconds old (2.20.3: each bot rating each
        /// kind of gun in the armory went through every item aboard for it, on every one of its scans; what one bot may
        /// take of it is still asked per bot).
        /// </summary>
        private static List<Item> AmmoAboard(WeaponInfo info, double now)
        {
            var stored = RoundsAboard(now);
            if (ammoLists.TryGetValue(info.Prefab, out var hit) && hit.Time == roundsAt) { return hit.Items; }
            var list = hit.Items ?? new List<Item>();
            list.Clear();
            foreach (var item in stored) { if (!item.Removed && Weapons.IsUsableAmmoFor(item, info)) { list.Add(item); } }
            if (ammoLists.Count > 128) { ammoLists.Clear(); }
            ammoLists[info.Prefab] = (roundsAt, list);
            return list;
        }

        private static Dictionary<(ItemPrefab, Character), float> supplyCache => Mine.supplyCache;

        /// <summary>
        /// Ammo for this kind of weapon the bot could go and get: still shoots, on our sub, not in someone's hands or
        /// another gun, not locked away from this bot (security cabinets need the right ID), not where it found no way a moment
        /// ago (2.26.2: a dry gun with such rounds counted as fed, and the bot got nothing else). In carried-stack units.
        /// </summary>
        public static float AmmoSupply(WeaponInfo info, Character bot)
        {
            if (info == null || info.Ammo.Length == 0) { return float.MaxValue; }
            double now = GameClock.Now;
            if (Mine.supplyAt != now)
            {
                Mine.supplyAt = now;
                supplyCache.Clear();
                shut.Clear();
            }
            if (supplyCache.TryGetValue((info.Prefab, bot), out float hit)) { return hit; }
            float units = 0f;
            foreach (var item in AmmoAboard(info, now))
            {
                if (item.Removed || item.GetRootInventoryOwner() is Character || !AvailableRound(item, info, bot) ||
                    Shut(item, bot) || FailedLately(bot, item)) { continue; }
                units += Weapons.AmmoUnits(item);
            }
            units = (float)Math.Round(units, 3);
            supplyCache[(info.Prefab, bot)] = units;
            return units;
        }

        /// <summary>What a load in the gun counts as when its rounds can't be measured (a charge, an internal magazine).</summary>
        private const float LoadGuess = 0.5f;
        /// <summary>A gun with a single load and nothing to follow keeps this share of its rank.</summary>
        private const float DryShare = 0.3f;

        /// <summary>The rounds in the gun now, in carried-stack units (a half-empty magazine counts half).</summary>
        public static float LoadedAmmo(Item weapon, WeaponInfo info)
        {
            if (info == null || info.Ammo.Length == 0 || weapon?.OwnInventory == null) { return 0f; }
            float units = 0f;
            foreach (var item in weapon.OwnInventory.AllItems)
            {
                if (Weapons.IsUsableAmmoFor(item, info)) { units += Weapons.AmmoUnits(item); }
            }
            return units;
        }

        /// <summary>
        /// The rounds the bot has for the gun: loaded, in its pockets and (<paramref name="canFetch"/>: aboard, before a
        /// fight or a trip) what it can still get from the cabinets. Carried-stack units.
        /// </summary>
        public static float Rounds(Item weapon, Character bot, WeaponInfo info, bool canFetch)
        {
            if (info == null || info.Ammo.Length == 0) { return float.MaxValue; }
            float loaded = LoadedAmmo(weapon, info);
            if (loaded <= 0f && IsLoaded(weapon, bot, info)) { loaded = LoadGuess; }
            return loaded + SpareAmmo(bot, info) + (canFetch ? AmmoSupply(info, bot) : 0f);
        }

        /// <summary>
        /// A weapon's worth for a fight that may last (boarding, an escort trip, the sidearm): its rank scaled by how well
        /// it is supplied: one load in it and <paramref name="want"/> spare stacks = full rank; a single magazine with
        /// nothing to follow = 30-40% of it. So a strong gun with no spare ammo loses to a weaker one with plenty (it used
        /// to be "rank + a few points for ammo", and the strongest gun always won). Null: empty, nothing to reload it.
        /// Melee and ammo-less weapons: their rank.
        /// </summary>
        public static float? WeaponValue(Item weapon, Character bot, WeaponInfo info, float rank, float want, bool canFetch)
        {
            if (info == null || !info.IsWeapon) { return null; }
            if (info.Ranged) { rank *= GunFit(weapon, bot); }
            if (info.Ammo.Length == 0) { return rank; }
            bool loaded = IsLoaded(weapon, bot, info);
            float inGun = LoadedAmmo(weapon, info);
            if (loaded && inGun <= 0f) { inGun = LoadGuess; }
            float carried = SpareAmmo(bot, info);
            float spare = carried + (canFetch ? AmmoSupply(info, bot) : 0f);
            if (!loaded && spare <= 0f) { return null; }
            float need = Math.Max(1f, want);
            float readiness = MathHelper.Clamp((inGun + Math.Min(spare, need)) / (need + LoadGuess), 0f, 1f);
            // With an intruder aboard, another trip for the first shot is costlier than a pocket reload.
            float firstShot = loaded ? 1f : carried > 0f ? 0.95f : wasBoarded ? 0.55f : 0.8f;
            return rank * (DryShare + (1f - DryShare) * readiness) * firstShot;
        }

        internal static bool InsideWeapon(Item item)
        {
            for (var parent = item.Container; parent != null; parent = parent.Container)
            {
                if (Weapons.IsWeapon(parent)) { return true; }
            }
            return false;
        }

        public static bool IsLoaded(Item weapon, Character user, WeaponInfo info)
        {
            foreach (var component in weapon.Components)
            {
                if ((component is RangedWeapon || component is MeleeWeapon) && !component.HasRequiredContainedItems(user, addMessage: false)) { return false; }
            }
            if (info == null || info.Ammo.Length == 0) { return true; }
            var inventory = weapon.OwnInventory;
            if (inventory == null) { return true; }
            if (info.Traits?.Rounds > 0 && weapon.GetComponent<RangedWeapon>() is RangedWeapon gun)
            {
                // HasRequiredContainedItems alone accepts some spent magazines. Ask the engine for the actual shot
                // without triggering OnUse, and check both the projectile and the magazine that feeds it.
                var shot = gun.FindProjectile()?.Item;
                if (shot == null || shot.Removed || shot.Condition <= 0f) { return false; }
                var feed = shot.Container == weapon ? shot : shot.Container;
                return feed != null && !feed.Removed && feed.Container == weapon && feed.Condition > 0f && Weapons.TaggedFor(feed.Prefab, info);
            }
            return inventory.AllItems.Any(i => Weapons.TaggedFor(i.Prefab, info) && i.Condition > 0f && (i.OwnInventory == null || i.OwnInventory.AllItems.Any()));
        }

        /// <summary>
        /// Postfix of vanilla combat's weapon ranking: vanilla only halves an empty gun's priority, so a bot with no
        /// rounds left keeps pulling the trigger on it (or wanders off mid-fight looking for ammo that isn't there).
        /// An empty gun the bot can't reload from its pockets is worth nothing when no ammo is within reach (out in
        /// the water nothing is): it fights with the next best weapon instead. 2.22.2 M3: the last part of
        /// <see cref="CloseCombat.WeaponChoicePostfix"/> (its Harmony order was Last).
        /// </summary>
        internal static void EmptyWeapon(AIObjectiveCombat __instance, ItemComponent weapon, ref float __result)
        {
            try
            {
                if (__result <= 0f || weapon is not RangedWeapon || !Config.Enabled || !Settings.Enabled || !Config.IsAuthority) { return; }
                var bot = __instance.character;
                if (bot == null || !Config.IsManagedBot(bot)) { return; }
                var info = Weapons.Get(weapon.Item);
                if (info == null || info.Ammo.Length == 0 || IsLoaded(weapon.Item, bot, info) || SpareAmmo(bot, info) > 0f) { return; }
                bool aboard = bot.CurrentHull != null && WorldState.IsCrewSub(bot.Submarine);
                if (aboard && AmmoSupply(info, bot) > 0f) { return; }
                __result = 0f;
            }
            catch (Exception e) { ModLog.Error("Armory.WeaponAmmo", e); }
        }
    }
}
