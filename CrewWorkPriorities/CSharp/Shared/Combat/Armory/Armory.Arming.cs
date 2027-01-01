using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Boarded: who gets which weapon.</summary>
    internal static partial class Armory
    {
        private static void Distribute(double now)
        {
            var bots = new List<(Character bot, ArmEntry arm, AIObjectiveManager manager)>();
            sortieAmmo.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.Inventory == null) { continue; }
                // 2.21: the common part through the roster (orders are told apart below, with their own shortfall line).
                var need = new FreeNeed(WorkKind.Errand, WorkClass.Support, float.NaN, null, FreeFlags.MainSub | FreeFlags.AllowOrdered, FreeClaims.None);
                // 2.22.8 K5 (ROADMAP W4, <BoardFixes jobswave2>): the old verdict (it decides while the board is off or in
                // shadow) reads the bot's state too (Down blocks; a player's order is allowed and told apart below).
                if (!RosterSweep.Free(c, need, "Armory.Distribute") || !HomeScope.IsHome(c.Submarine)) { continue; }
                // 2.26.2: held, or a player is changing its gear: nothing is sent for now.
                if (LeftBe(c) != null) { continue; }
                var arm = Config.GetProfile(c)?.Arm;
                var manager = ManagerOf(c);
                if (arm == null || manager == null) { continue; }
                // 2.25.0: an order to fight is a reason to be armed; and with nothing but such orders, only those bots.
                bool ordered = Sidearm.Tiers && CombatRoles.OrderedToFight(c) && !Escort.HasOrdersBesidesFight(manager);
                if (cause == DrawCause.Order && !ordered) { continue; }
                if (!ordered && Escort.HasActiveOrders(manager))
                {
                    // 2.22.6.1 H7: the crew's own sortie is named as such (12-18 S11439: 「執行玩家指令中」 with no order given).
                    bool own = !Escort.HasPlayerOrders(manager);
                    // 2.22.8 K5 (FIXPLAN-1218 8C-12, <CombatFixes armoryammo>): the crew's own sortie gets at most an ammo top-up
                    // for the gun it holds (no weapon fetch: that would race the escort's own kit run).
                    bool topUp = own && Fixes.CombatArmoryAmmo.On;
                    shortfalls[c] = !own ? "執行玩家指令中，不自動配發"
                        : topUp ? "自行出艙陪同中（船員自己派的），由護衛自己帶裝備；只補手上武器的彈藥"
                        : "自行出艙陪同中（船員自己派的），由護衛自己帶裝備，不自動配發";
                    if (topUp) { sortieAmmo.Add((c, arm, manager)); }
                    continue;
                }
                bots.Add((c, arm, manager));
            }
            bots.Sort((a, b) => a.arm.Rank != b.arm.Rank
                ? a.arm.Rank.CompareTo(b.arm.Rank)
                : b.bot.GetSkillLevel(WeaponsSkill).CompareTo(a.bot.GetSkillLevel(WeaponsSkill)));

            var reserved = new HashSet<Item>(pending.Values.Select(p => p.Weapon).Concat(handovers.Values.Select(h => h.Weapon)));
            var pool = LooseWeapons(now).Where(i => !reserved.Contains(i) && IsLoose(i)).ToList();
            var locked = new HashSet<Item>();

            // Pass 0 arms everyone who has nothing; pass 1 hands out upgrades with what is left (none once the enemy is gone).
            for (int pass = 0; pass < (Cleared ? 1 : 2); pass++)
            {
                foreach (var (bot, arm, manager) in bots)
                {
                    if (pending.ContainsKey(bot)) { continue; }
                    // 2.25.0: a dry gun with no round aboard for it is no weapon: that bot is armed first, and none of the reasons to stay is its.
                    var held = BestUsable(bot, arm, out float heldScore);
                    var belt = BeltOf(bot, arm);
                    if ((pass == 0) != (held == null)) { continue; }
                    // A more urgent CWP errand (e.g. a medic restocking) finishes first; retried next plan.
                    if (Executor.Trips.Active(manager, out var busy) != null && busy.Kind != GearKind.Ammo && busy.Kind != GearKind.Arm && Executor.Trips.PriorityFor(busy) >= ArmPriority(arm)) { continue; }
                    if (handovers.ContainsKey(bot) || handovers.Values.Any(h => h.Keyholder == bot)) { continue; }
                    if (held != null && WhyStay(bot, belt) is string stay)
                    {
                        if (stay.Length > 0) { NoteStay(bot, held, stay); }
                        continue;
                    }
                    var pick = Pick(bot, arm, pool, belt, held, heldScore, locked, now, out bool sawLocked, out bool sawFailed, out string skipped);
                    // 2.26.2: nothing else to be had and the enemy inside: the one a player has just laid down after all.
                    if (pick == null && held == null && wasBoarded)
                    {
                        pick = Pick(bot, arm, LooseWeapons(now).Where(i => !reserved.Contains(i) && !IsLoose(i) && IsLoose(i, laidDown: true)).ToList(), belt, null, heldScore, locked, now, out _, out _, out _);
                        if (pick != null) { reserved.Add(pick); }
                    }
                    if (pick != null)
                    {
                        Give(bot, arm, manager, pick, upgrade: held != null);
                        pool.Remove(pick);
                        shortfalls.Remove(bot);
                    }
                    else if (held == null)
                    {
                        // Only locked ones left: a crewmate who can open the cabinet brings one over.
                        if (sawLocked && Quartermaster(bot, arm, belt, locked, pool, now)) { shortfalls.Remove(bot); continue; }
                        shortfalls[bot] = sawLocked ? "武器不足（剩下的都上鎖/無權限）"
                            : sawFailed ? "武器不足（剩下的拿不到，可能門禁或路線不通）"
                            : $"武器不足（船上沒有可用的武器{skipped}）";
                    }
                    // A better one behind a lock is not brought to a bot that can fight with what it has (Armory.Draw.cs says why).
                    else { shortfalls.Remove(bot); }
                }
            }

            foreach (var (bot, arm, manager) in bots)
            {
                if (Cleared || pending.ContainsKey(bot)) { continue; }
                var held = FightGun(bot, arm);
                if (held != null) { EnsureAmmo(bot, arm, manager, held, now); }
            }
            SortieTopUp(now);

            SpareWeapons = pool.Count(i => !locked.Contains(i));
            LockedWeapons = locked.Count(pool.Contains);
            foreach (var pair in shortfalls)
            {
                if (reported.Add(pair.Key)) { Log.Line($"[CWP] {pair.Key.Name}：{pair.Value}", Color.Orange); }
            }
            AnnounceLocked(locked.Where(pool.Contains).ToList());
        }

        /// <summary>8C-12: the crew's own sortie this plan, for the ammo-only top-up (reused).</summary>
        private static List<(Character bot, ArmEntry arm, AIObjectiveManager manager)> sortieAmmo => Mine.sortieAmmo;
        /// <summary>
        /// 8C-12: the crew's own sorties' ammo top-ups that brought rounds this round (review combat-8: counted when picked up,
        /// not when queued; the trip ranks below the escort, so it runs once the escort has nothing to do). The defence line reads it.
        /// </summary>
        internal static int SortieTopUps { get => Mine.SortieTopUps; private set => Mine.SortieTopUps = value; }

        /// <summary>
        /// 8C-12: the crew's own sortie, aboard: rounds for the gun it already holds, never a weapon, and only while its
        /// escort isn't fetching kit itself (the escort's own run comes first; both at once fetched the same stack). The trip
        /// ranks below the escort (ArmPriority − 0.25 &lt; Escort.ReinforcePriority), so it runs only once the escort has nothing
        /// to do; during the sortie the escort's own ammo kit need is what fetches rounds (review combat-8).
        /// </summary>
        private static void SortieTopUp(double now)
        {
            // B9: the enemy is gone, so no more rounds are fetched (CallOffRounds would turn the bot round again).
            if (Cleared) { sortieAmmo.Clear(); }
            foreach (var (bot, arm, manager) in sortieAmmo)
            {
                var escort = Escort.AutoOf(bot);
                if (pending.ContainsKey(bot) || escort == null || escort.FetchingKit) { continue; }
                var held = FightGun(bot, arm);
                if (held == null) { continue; }
                bool had = ammo.TryGetValue(bot, out var before) && before.Objective != null;
                EnsureAmmo(bot, arm, manager, held, now);
                if (!had && ammo.TryGetValue(bot, out var after) && after.Objective != null) { after.Sortie = true; }
            }
            sortieAmmo.Clear();
        }

        private static ref bool lockedAnnounced => ref Mine.lockedAnnounced;

        /// <summary>
        /// Crew left unarmed while weapons sit in cabinets nobody aboard can open: say so over the radio (once per
        /// boarding), so a player (the captain's ID opens them) can hand them out.
        /// </summary>
        private static void AnnounceLocked(List<Item> lockedWeapons)
        {
            if (lockedAnnounced || lockedWeapons.Count == 0) { return; }
            var unarmed = shortfalls.Where(p => p.Value.Contains("上鎖")).Select(p => p.Key).Where(c => !c.Removed && !c.IsDead).ToList();
            if (unarmed.Count == 0) { return; }
            lockedAnnounced = true;
            var places = lockedWeapons.Select(i => i.Container?.Name ?? i.CurrentHull?.DisplayName?.Value ?? "?").Distinct().Take(3);
            string text = $"{string.Join("、", unarmed.Select(c => c.Name))} 沒有槍！{string.Join("、", places)} 裡還有 {lockedWeapons.Count} 把" +
                $"（{string.Join("、", lockedWeapons.Select(i => i.Name).Distinct().Take(4))}），但我們沒有權限打開，有權限的人（艦長、保安）請拿出來發！";
            var speaker = unarmed.FirstOrDefault(c => c.IsBot && !c.IsIncapacitated);
            if (speaker != null) { Speech.Say(speaker, Talk.Help, Topic.Armory, text, "cwplockedweapons", 120f); }
            Log.Line($"[CWP] 配槍：{text}", Color.Orange);
        }

        private static float BaseScore(ArmEntry arm, Item item)
        {
            var info = Weapons.Get(item);
            if (info == null || !info.IsWeapon) { return 0f; }
            if (arm.Items.Length > 0)
            {
                int index = arm.IndexOf(item);
                if (index < 0) { return 0f; }
                if (arm.PreferList) { return (arm.Items.Length - index) * 1000f + info.Score; }
            }
            return Math.Max(1f, info.Score);
        }

        /// <summary>Limit the effect of a mod's extreme quality bonuses on the declared combat rank.</summary>
        private const float MaxRankBonus = 0.25f;

        /// <summary>
        /// The shooter's fit for a gun. Use RangedWeapon.Use's skill-dependent reload and the extra spread for
        /// this shooter. Ignore transient dual-wield penalties and the gun's own condition. Only quality modifiers
        /// used by the gun itself improve the rank. Cap the adjustment so explicit profile order still wins.
        /// </summary>
        private static float GunFit(Item weapon, Character bot)
        {
            if (weapon?.GetComponent<RangedWeapon>() is not RangedWeapon gun || bot == null) { return 1f; }
            float speed = 1f;
            if (gun.ReloadSkillRequirement > 0f && gun.ReloadNoSkill > gun.Reload && gun.Reload > 0f)
            {
                float skill = MathHelper.Clamp(bot.GetSkillLevel(WeaponsSkill) / gun.ReloadSkillRequirement, 0f, 1f);
                speed = gun.Reload / MathHelper.Lerp(gun.ReloadNoSkill, gun.Reload, skill);
            }
            float miss = MathHelper.Clamp(1f - gun.DegreeOfSuccess(bot), 0f, 1f);
            float extra = Math.Max(0f, gun.UnskilledSpread - gun.Spread) * miss * miss;
            // Half the value is independent of rate of fire. Ten extra degrees cost at most a fifth.
            float accuracy = 1f - Math.Min(0.2f, extra / 50f);
            float power = 1f + weapon.GetQualityModifier(Quality.StatType.FirepowerMultiplier);
            float rate = 1f + weapon.GetQualityModifier(Quality.StatType.FiringRateMultiplier);
            return MathHelper.Clamp(power * (0.5f + 0.5f * speed * rate) * accuracy, 0.5f, 1f + MaxRankBonus);
        }

        /// <summary>
        /// The profile's ranking of a weapon (its list position, if any, plus the combat value) with the combat value
        /// scaled by how well it is supplied (<see cref="WeaponValue"/>); null = an empty gun with nothing to reload it.
        /// </summary>
        internal static float? Rated(ArmEntry arm, Item item, Character bot, float want, bool canFetch)
        {
            float score = BaseScore(arm, item);
            if (score <= 0f) { return 0f; }
            var info = Weapons.Get(item);
            float rank = Math.Max(1f, info.Score);
            return WeaponValue(item, bot, info, rank, want, canFetch) is float value ? score - rank + value : null;
        }

        /// <summary>
        /// Ammo aboard is within this bot's reach: it is at home, on the crew sub or in our station joined to it. (2.26.2: the station
        /// counts again. A gun on a bot there was rated without the rounds aboard and the same gun in a cabinet with them, so an empty
        /// one on it was worth nothing and it was sent for a second; the armory's trips go for a particular stack, which vanilla finds.)
        /// </summary>
        internal static bool CanFetch(Character bot) => bot.CurrentHull != null && HomeScope.IsHome(bot.Submarine);

        /// <summary>
        /// The bot's best weapon by this profile's ranking and its ammo (in the gun, in its pockets, within reach
        /// aboard). An empty gun with nothing to reload it scores next to nothing, so a usable weapon replaces it.
        /// <paramref name="pick"/>: only these weapons (null: all).
        /// </summary>
        public static Item BestHeld(Character bot, ArmEntry arm, out float score, Func<Item, bool> pick = null)
        {
            Item best = null;
            score = 0f;
            if (bot.Inventory == null) { return null; }
            bool fetch = CanFetch(bot);
            foreach (var item in bot.Inventory.FindAllItems(Weapons.IsWeapon, recursive: true))
            {
                if (!Weapons.Works(item) || (pick != null && !pick(item))) { continue; }
                if (Rated(arm, item, bot, arm.Ammo, fetch) is not float rated) { rated = UselessScore; }
                else if (rated <= 0f) { continue; }
                if (rated > score)
                {
                    score = rated;
                    best = item;
                }
            }
            return best;
        }

        /// <summary><see cref="BestHeld"/>, but null when all it has is a gun that can't shoot and for which there is nothing.</summary>
        internal static Item BestUsable(Character bot, ArmEntry arm, out float score)
        {
            var held = BestHeld(bot, arm, out score);
            return score > UselessScore ? held : null;
        }

        private static Item Pick(Character bot, ArmEntry arm, List<Item> pool, Belt belt, Item held, float heldScore, HashSet<Item> locked, double now,
            out bool sawLocked, out bool sawFailed, out string skipped)
        {
            sawLocked = false;
            sawFailed = false;
            int noAmmo = 0, noRoom = 0;
            Item best = null;
            float bestScore = heldScore;
            string late = null;
            foreach (var item in pool)
            {
                // The upper bound includes the best possible quality gain. List priority remains separate.
                float full = BaseScore(arm, item);
                if (full <= 0f || !MayIssue(arm, item, belt)) { continue; }
                if (held != null && full + Math.Max(1f, Weapons.Get(item).Score) * MaxRankBonus <= bestScore) { continue; }
                // Empty with nothing that fits within reach (spent magazines don't count): not worth fetching.
                if (Rated(arm, item, bot, arm.Ammo, canFetch: true) is not float score) { noAmmo++; continue; }
                if (score <= bestScore) { continue; }
                if (FailedLately(bot, item)) { sawFailed = true; continue; }
                if (!CanStow(bot, item)) { noRoom++; continue; }
                if (IsLocked(item, bot))
                {
                    sawLocked = true;
                    locked.Add(item);
                    continue;
                }
                // 2.25.0: whoever would come back after the enemy fights with what it has.
                if (Sidearm.Tiers && held != null && LateFor(bot, item, now) is string why)
                {
                    late ??= $"{item.Name}：{why}";
                    continue;
                }
                best = item;
                bestScore = score;
            }
            if (best == null && held != null && (late != null || sawLocked)) { NoteStay(bot, held, late ?? "更好的武器在打不開的櫃子裡"); }
            skipped = (noAmmo > 0 ? $"；{noAmmo} 把沒彈藥" : "") + (noRoom > 0 ? $"；{noRoom} 把身上放不下（手上/背包滿）" : "");
            return best;
        }

        private static void Give(Character bot, ArmEntry arm, AIObjectiveManager manager, Item weapon, bool upgrade)
        {
            float priority = ArmPriority(arm);
            Executor.Trips.Prune(manager, below: priority);
            var objective = new AIObjectiveGetItem(bot, weapon, manager, equip: false)
            {
                MustBeSpecificItem = true,
                AllowStealing = false,
                SpeakIfFails = false
            };
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Arm, weapon.Name, priority, DrawCond));
            pending[bot] = new Pending
            {
                Objective = objective,
                Weapon = weapon,
                Origin = (weapon.ParentInventory as ItemInventory)?.Container,
                Keep = arm.Keep,
                Upgrade = upgrade && Sidearm.Tiers
            };
            if (Weapons.Get(weapon)?.Tier == WeaponTier.Heavy) { drawn++; }
            string where = weapon.Container != null ? weapon.Container.Name : weapon.CurrentHull?.DisplayName?.Value ?? "地上";
            Log.Line($"[CWP] 配槍：{bot.Name}（順位{arm.Rank}）→ {weapon.Name} [{weapon.Prefab.Identifier}]，位於 {where}{(Sidearm.Tiers ? $"（{CauseWord(cause)}）" : "")}", Color.LightGreen);
            Speech.Say(bot, Talk.Report, Topic.Armory, Lines.Get("combat.arm.fetch", "我去[where]拿[item]！", ("where", where), ("item", weapon.Name)), "cwparm", 60f, fresh: true);
        }
    }
}
