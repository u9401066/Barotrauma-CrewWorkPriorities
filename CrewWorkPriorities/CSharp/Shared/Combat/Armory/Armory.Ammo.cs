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
        private static void EnsureAmmo(Character bot, ArmEntry arm, AIObjectiveManager manager, Item weapon, double now)
        {
            var info = Weapons.Get(weapon);
            if (info == null || info.Ammo.Length == 0) { return; }
            float units = SpareAmmo(bot, info);
            if (ammo.TryGetValue(bot, out var state) && state.Objective != null)
            {
                if (manager.Objectives.Contains(state.Objective)) { return; }
                state.Objective = null;
                // 8C-12 (review combat-8): a sortie's top-up counts once rounds were really picked up.
                if (state.Sortie && units > state.UnitsAtStart) { SortieTopUps++; }
                state.Sortie = false;
                if (units <= state.UnitsAtStart) { state.NextTry = now + AmmoRetry; }
            }
            int want = Math.Max(arm.Ammo, IsLoaded(weapon, bot, info) ? 0 : 1);
            if (units >= want) { return; }
            if (state != null && now < state.NextTry) { return; }
            // Nothing that fits and still shoots within reach: no point searching the cabinets mid-fight.
            if (AmmoSupply(info, bot) <= 0f) { return; }
            // 2.25.0: spare rounds are fetched by the heavy weapon's rule (Armory.Draw.cs): back before the enemy, by a clear way. A
            // dry gun is worth no more than none: its rounds are fetched whatever the clock says.
            bool hurry = Sidearm.Tiers && !Dry(weapon, bot, info);
            if (hurry && WhyNoRounds(bot, info, now) is string stay)
            {
                NoteStay(bot, weapon, $"先不去拿備彈，{stay}");
                return;
            }

            float priority = ArmPriority(arm) - AmmoPriorityOffset;
            var active = Executor.Trips.Active(manager, out var activeInfo);
            if (active != null && activeInfo.Priority >= priority) { return; }
            Executor.Trips.Prune(manager, below: priority);

            var objective = new AIObjectiveGetItem(bot, info.Ammo, manager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                TakeWholeStack = true,
                AllowStealing = false,
                SpeakIfFails = false,
                // A spent magazine keeps the ammo tag: only ones that still shoot.
                ItemFilter = i => MayFetch(i, info, bot) && (!hurry || LateFor(bot, i, Timing.TotalTime) == null)
            };
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Ammo, string.Join("/", info.Ammo), priority, DrawCond));
            if (state == null)
            {
                state = new AmmoState();
                ammo[bot] = state;
            }
            state.Objective = objective;
            state.Gun = weapon;
            state.UnitsAtStart = units;
        }

        /// <summary>Ammunition for the weapon the bot may get: it still shoots, the sub's own, loose, in a cabinet it can open.</summary>
        private static bool MayFetch(Item item, WeaponInfo info, Character bot) =>
            Weapons.IsUsableAmmoFor(item, info) && Loadout.IsRestockSource(item, bot) && !InsideWeapon(item) && !IsLocked(item, bot);

        /// <summary>Not a round for it, in it or in the pockets.</summary>
        private static bool Dry(Item weapon, Character bot, WeaponInfo info) => info.Ammo.Length > 0 && !IsLoaded(weapon, bot, info) && SpareAmmo(bot, info) <= 0f;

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

        /// <summary>2.25.0: once a second in a boarding: a trip for spare rounds the enemy would beat after all is called off (not a dry gun's).</summary>
        private static void CallOffRounds()
        {
            foreach (var pair in ammo)
            {
                var bot = pair.Key;
                var state = pair.Value;
                if (state.Objective is not AIObjectiveGetItem trip || state.Gun == null || state.Gun.Removed || ManagerOf(bot) is not AIObjectiveManager m || !m.Objectives.Contains(trip)) { continue; }
                if (Weapons.Get(state.Gun) is not WeaponInfo info || Dry(state.Gun, bot, info)) { continue; }
                string why = trip.TargetItem is Item rounds ? WhyLate(bot, rounds) : CombatRoles.Engaged(bot, out _) ? "敵人到了" : null;
                if (why == null) { continue; }
                calledOff++;
                Executor.Trips.Drop(m, trip, TripEnd.Preempted, why);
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

        private const double AmmoListTime = 5.0;
        private static readonly Dictionary<ItemPrefab, (double Time, List<Item> Items)> ammoLists = new Dictionary<ItemPrefab, (double, List<Item>)>();

        /// <summary>
        /// The stored ammunition for this kind of weapon, whoever asks, a few seconds old (2.20.3: each bot rating each
        /// kind of gun in the armory went through every item aboard for it, on every one of its scans; what one bot may
        /// take of it is still asked per bot).
        /// </summary>
        private static List<Item> AmmoAboard(WeaponInfo info, double now)
        {
            if (ammoLists.TryGetValue(info.Prefab, out var hit) && now - hit.Time < AmmoListTime && now >= hit.Time) { return hit.Items; }
            var list = hit.Items ?? new List<Item>();
            list.Clear();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !Weapons.IsUsableAmmoFor(item, info) || InsideWeapon(item)) { continue; }
                if (item.GetRootInventoryOwner() is Character || item.Container?.HasTag(DontTakeItems) == true) { continue; }
                list.Add(item);
            }
            if (ammoLists.Count > 128) { ammoLists.Clear(); }
            ammoLists[info.Prefab] = (now, list);
            return list;
        }

        private const double SupplyCacheTime = 2.0;
        private static readonly Dictionary<(ItemPrefab, Character), (double Time, float Units)> supplyCache = new Dictionary<(ItemPrefab, Character), (double, float)>();

        /// <summary>
        /// Ammo for this kind of weapon the bot could go and get: still shoots, on our sub, not in someone's hands or
        /// another gun, not locked away from this bot (security cabinets need the right ID). In carried-stack units.
        /// </summary>
        public static float AmmoSupply(WeaponInfo info, Character bot)
        {
            if (info == null || info.Ammo.Length == 0) { return float.MaxValue; }
            double now = Timing.TotalTime;
            if (supplyCache.TryGetValue((info.Prefab, bot), out var hit) && now - hit.Time < SupplyCacheTime) { return hit.Units; }
            float units = 0f;
            foreach (var item in AmmoAboard(info, now))
            {
                if (item.Removed || item.Condition <= 0f) { continue; }
                if (item.GetRootInventoryOwner() is Character || !Loadout.IsRestockSource(item, bot) || IsLocked(item, bot)) { continue; }
                units += Weapons.AmmoUnits(item);
            }
            units = (float)Math.Round(units, 3);
            supplyCache[(info.Prefab, bot)] = (now, units);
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
            if (info.Ammo.Length == 0) { return rank; }
            bool loaded = IsLoaded(weapon, bot, info);
            float inGun = LoadedAmmo(weapon, info);
            if (loaded && inGun <= 0f) { inGun = LoadGuess; }
            float spare = SpareAmmo(bot, info) + (canFetch ? AmmoSupply(info, bot) : 0f);
            if (!loaded && spare <= 0f) { return null; }
            float need = Math.Max(1f, want);
            float readiness = MathHelper.Clamp((inGun + Math.Min(spare, need)) / (need + LoadGuess), 0f, 1f);
            return rank * (DryShare + (1f - DryShare) * readiness);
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
            return inventory.AllItems.Any(i => Weapons.IsAmmoFor(i, info) && i.Condition > 0f && (i.OwnInventory == null || i.OwnInventory.AllItems.Any()));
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
                if (__result <= 0f || weapon is not RangedWeapon || !Config.Enabled || !Config.IsAuthority) { return; }
                var bot = __instance.character;
                if (bot == null || !Config.IsManagedBot(bot) || !weapon.IsEmpty(bot)) { return; }
                var info = Weapons.Get(weapon.Item);
                if (info == null || info.Ammo.Length == 0 || SpareAmmo(bot, info) > 0f) { return; }
                bool aboard = bot.CurrentHull != null && WorldState.IsCrewSub(bot.Submarine);
                if (aboard && AmmoSupply(info, bot) > 0f) { return; }
                __result = 0f;
            }
            catch (Exception e) { ModLog.Error("Armory.WeaponAmmo", e); }
        }
    }
}
