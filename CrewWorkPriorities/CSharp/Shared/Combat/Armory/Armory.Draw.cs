// 2.25.0 (W1): when the heavy weapons leave the armory, and who may go for one. With <Sidearm peace="best"> nothing here
// applies: weapons are handed out in a boarding only, any kind, to anyone (2.23.0).
//
// Why this doesn't leave the crew weaker when boarded: everyone wears a loaded pistol, so nobody is ever unarmed on the way;
// a bot goes for a heavy weapon only while the walk there (HullChart, CombatGear.Eta) plus ArmMargin ends before the nearest
// known intruder could reach it or the cabinet (CombatGear.IntruderContact), by a way clear of every intruder's room; one
// that is being fought never goes; during a boarding at most half of the fighters are away at a time; and a trip is called
// off the second its time runs out. A hostile craft, and an attack on the station still outside, open the armory early.
//
// Nobody carries heavy weapons from a locked cabinet to those who can't open it: the ones with the key (security, the captain)
// are the ones at the guns and the helm when an enemy comes, and the best shots; they arm themselves. Only a bot with nothing
// usable is brought something (Armory.Quartermaster.cs), never by one at a post. A cabinet half of the crew can't open is
// named in the calm (Storage.Reach.cs), so the player can set another one for weapons.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What the heavy weapons are drawn for now, who stays with its pistol, and the wait before they go back.</summary>
    internal static partial class Armory
    {
        /// <summary>Why the armory is open.</summary>
        private enum DrawCause : byte { None, Boarding, Station, Enemy, Order }

        private static ref DrawCause cause => ref Mine.cause;
        /// <summary>Game seconds the armory was last open, was last open for an enemy (not an order), and the last issued weapon went back.</summary>
        private static ref double lastDraw => ref Mine.lastDraw;
        private static ref double lastAlarm => ref Mine.lastAlarm;
        private static ref double lastReturn => ref Mine.lastReturn;
        /// <summary>It was opened again soon after the weapons went back: they stay out longer this time.</summary>
        private static ref bool flapped => ref Mine.flapped;
        /// <summary>Heavy weapons sent for, trips called off for the enemy, and bots that stayed with what they had, this round.</summary>
        private static ref int drawn => ref Mine.drawn;
        private static ref int calledOff => ref Mine.calledOff;
        private static ref int stayed => ref Mine.stayed;
        /// <summary>The bots told this alarm why they fight with what they have.</summary>
        private static HashSet<Character> staySaid => Mine.staySaid;

        /// <summary>Seconds a fetch must beat the enemy by: turning round with the weapon in hand (APPROX A-25.1).</summary>
        private const float ArmMargin = 4f;
        /// <summary>The longest walk to a heavy weapon while enemies are inside, and an unordered sortie's (s) (APPROX A-25.1).</summary>
        private const float ArmMaxTrip = 30f, SortieMaxTrip = 12f;

        /// <summary>Weapons are being handed out. (What the ship was at this plan is <see cref="wasBoarded"/>.)</summary>
        private static bool Drawing => cause != DrawCause.None;

        /// <summary>
        /// B9 (2.26.0): the intruders the crew knew of are dealt with, though the ship still counts as boarded for some seconds. Nobody goes for
        /// a better weapon or more rounds any more, and who is on the way turns round; whoever has nothing at all is still armed. On 12-23
        /// two rifles were handed out half a second after the last intruder's death, and one was back 78 s later. Not for the
        /// station's alarm: it ends by itself, and a moment without a known intruder isn't its end. Each is asked again: the situation is
        /// worked out once a second, and those two rifles were handed out while the dead one still stood in its list. Nor while a hostile
        /// craft lies alongside or closes in: the first of its boarders is no end, and the armory would open again ten seconds later.
        /// </summary>
        private static bool Cleared => cause == DrawCause.Boarding && !WorldState.Intruders.Any(HomeScope.HostileHere) && !(CombatGear.MoreToCome && Sidearm.HeavyFor("enemy"));

        /// <summary>A trip's condition: in a boarding the engine drops it when that is over; else the armory does (<see cref="NoteCause"/>).</summary>
        private static Cond DrawCond => cause is DrawCause.Boarding or DrawCause.Station && wasBoarded ? Cond.Boarded : Cond.None;

        /// <summary>The wait after the alarm before the weapons go back: &lt;Armory returnafter&gt;, longer after a flap.</summary>
        private static double ReturnWait => flapped ? Math.Max(Settings.ReturnAfter, Fixes.GearFlapQuiet.Value) : Settings.ReturnAfter;

        /// <summary>
        /// Why weapons are handed out now: intruders inside (always; whether heavy ones is <see cref="HeavyNow"/>'s), the
        /// station's alarm, a hostile craft closing or docked, a bot ordered to fight.
        /// </summary>
        private static DrawCause CauseNow(bool boarded)
        {
            if (!Sidearm.Tiers) { return boarded ? DrawCause.Boarding : DrawCause.None; }
            if (boarded) { return StationAlarm.On && !WorldState.Intruders.Any(i => i != null && !HomeScope.InStation(i)) ? DrawCause.Station : DrawCause.Boarding; }
            if (StationAlarm.On && Sidearm.HeavyFor("station")) { return DrawCause.Station; }
            if (CombatGear.Approach && Sidearm.HeavyFor("enemy")) { return DrawCause.Enemy; }
            foreach (var c in Character.CharacterList)
            {
                if (CombatRoles.OrderedToFight(c) && Config.IsManagedBot(c) && !c.IsDead && HomeScope.IsHome(c.Submarine)) { return DrawCause.Order; }
            }
            return DrawCause.None;
        }

        /// <summary>Heavy weapons may be drawn for the present cause.</summary>
        private static bool HeavyNow => cause switch
        {
            DrawCause.Boarding => Sidearm.HeavyFor("boarding"),
            DrawCause.Station => Sidearm.HeavyFor("station"),
            DrawCause.None => false,
            _ => true,
        };

        private static string CauseWord(DrawCause c) => c switch
        {
            DrawCause.Boarding => "敵人登艦",
            DrawCause.Station => "哨站遭襲",
            DrawCause.Enemy => "敵船接近",
            DrawCause.Order => "玩家命令迎戰",
            _ => "解除"
        };

        /// <summary>The cause changed: said once; an end takes the trips under way that no condition would end.</summary>
        private static void NoteCause(DrawCause next, double now)
        {
            var old = cause;
            cause = next;
            if (next != DrawCause.None) { lastDraw = now; }
            if (next is not (DrawCause.None or DrawCause.Order)) { lastAlarm = now; }
            if (next == old || !Sidearm.Tiers) { return; }
            if (old == DrawCause.None)
            {
                staySaid.Clear();
                flapped = now - lastReturn < Fixes.GearFlapQuiet.Value;
            }
            if (next != DrawCause.None)
            {
                Log.Key(LogArea.Combat, $"[CWP 軍械] {CauseWord(next)} → {(HeavyNow ? "開軍械庫：來得及的人去拿重火力，來不及的先用手槍" : "只發手槍（<Sidearm heavyfor> 沒有這一項）")}（架上 {RackText()}）", Color.LightBlue);
                return;
            }
            foreach (var pair in pending)
            {
                if (ManagerOf(pair.Key) is AIObjectiveManager m && m.Objectives.Contains(pair.Value.Objective)) { Executor.Trips.Drop(m, pair.Value.Objective, TripEnd.Pruned, "警報解除"); }
            }
            Log.Key(LogArea.Combat, $"[CWP 軍械] 警報解除：{ReturnWait:0} 秒沒有新狀況就把重火力和彈藥收回軍械庫（{issued.Count} 把）{(flapped ? "；剛收回又開過，這次多等" : "")}", Color.LightGreen);
        }

        /// <summary>
        /// The weapon may be handed to this bot now: never a special one its profile doesn't name; a heavy one when the cause
        /// allows it, or to a bot with nothing; to a bot that has a pistol, only a heavy one.
        /// </summary>
        private static bool MayIssue(Character bot, ArmEntry arm, Item item, Item held)
        {
            if (!Sidearm.Tiers || Sidearm.Named(arm, item)) { return true; }
            return Weapons.Get(item)?.Tier switch
            {
                WeaponTier.Special => false,
                WeaponTier.Heavy => held == null || HeavyNow,
                _ => held == null || Weapons.Get(held)?.Tier == WeaponTier.Melee
            };
        }

        /// <summary>
        /// Why a bot that has a weapon doesn't go for a better one (null: it may; "": nothing to say, it has a heavy one): it
        /// is in the fight, holds a gun post, a medical or a damage-control duty; or half of the fighters are already away.
        /// </summary>
        private static string WhyStay(Character bot, ArmEntry arm, Item held)
        {
            if (!Sidearm.Tiers) { return null; }
            if (Weapons.Get(held)?.Tier == WeaponTier.Heavy) { return ""; }
            if (Tied(bot) is string tied) { return tied; }
            if (!wasBoarded) { return null; }
            if (bot.IsMedic) { return "醫官留著救人"; }
            int fighters = 0, away = 0;
            foreach (var c in Character.CharacterList)
            {
                if (Config.IsManagedBot(c) && !c.IsIncapacitated && !c.IsMedic && HomeScope.IsHome(c.Submarine)) { fighters++; }
            }
            foreach (var p in pending.Values) { if (p.Upgrade) { away++; } }
            return away >= Math.Max(1, fighters / 2) ? "已經有一半的人去拿" : null;
        }

        /// <summary>
        /// What keeps a bot where it is while weapons are handed out, for itself or for a crewmate: the enemy beside it, a gun, the
        /// helm or another post (a Station lease, a tether), damage control, a fire team. Null: nothing.
        /// </summary>
        private static string Tied(Character bot)
        {
            if (CombatRoles.Engaged(bot, out _)) { return "敵人就在旁邊"; }
            if (Gunnery.HoldsPost(bot)) { return "在砲位上"; }
            if (Leases.Of(bot)?.Class == WorkClass.Station || Leases.TetherOf(bot) != null) { return "在崗位上"; }
            return Dispatch.HasDuty(bot) || FireFighting.IsAssigned(bot) ? "有損管工作" : null;
        }

        /// <summary>Why the bot would be back too late with this weapon (null: in time): the armour planner's clock and route rule.</summary>
        private static string LateFor(Character bot, Item weapon, double now)
        {
            var place = weapon.RootContainer ?? weapon;
            if (lateCache.TryGetValue((bot, place), out var hit) && now - hit.At < PlanInterval * 0.5) { return hit.Why; }
            float eta = CombatGear.Eta(bot, weapon);
            string why;
            if (wasBoarded)
            {
                why = ContactClock.WhyNot(eta, ArmMargin, ArmMaxTrip, CombatGear.IntruderContact(bot, weapon), CombatGear.RouteClear(bot, weapon));
            }
            else { why = ContactClock.WhyNot(eta, ArmMargin, Fixes.GearMaxTrip.Value * 2f, CombatGear.Approach ? CombatGear.ContactFor(bot, weapon) : float.PositiveInfinity, true); }
            if (lateCache.Count > 256) { lateCache.Clear(); }
            lateCache[(bot, place)] = (now, why);
            return why;
        }

        /// <summary><see cref="LateFor"/>'s answers of this plan, by cabinet.</summary>
        private static Dictionary<(Character, Item), (double At, string Why)> lateCache => Mine.lateCache;

        /// <summary>Once a second: a trip for a better weapon the enemy would beat after all is called off (the bot fights with what it has), and every one once the enemy is gone.</summary>
        private static void CallOffLate(double now)
        {
            if (!Sidearm.Tiers || !wasBoarded) { return; }
            CallOffRounds();
            foreach (var pair in pending)
            {
                var bot = pair.Key;
                var p = pair.Value;
                if (!p.Upgrade || p.Weapon.Removed || ManagerOf(bot) is not AIObjectiveManager m || !m.Objectives.Contains(p.Objective)) { continue; }
                if (WhyLate(bot, p.Weapon) is not string why) { continue; }
                Executor.Trips.Drop(m, p.Objective, Cleared ? TripEnd.Pruned : TripEnd.Preempted, why);
                if (Cleared) { continue; }
                calledOff++;
                NoteStay(bot, null, $"不去拿 {p.Weapon.Name} 了，{why}");
            }
        }

        /// <summary>Why the bot, on its way to the thing, should turn round now (null: it goes on, or has it already).</summary>
        private static string WhyLate(Character bot, Item item) =>
            item.Removed || item.GetRootInventoryOwner() == bot ? null :
            Cleared ? "敵人清掉了" :
            CombatRoles.Engaged(bot, out _) ? "敵人到了" :
            !ContactClock.StillInTime(CombatGear.Eta(bot, item), ArmMargin, CombatGear.IntruderContact(bot, item)) ? "敵人會先到" :
            !CombatGear.RouteClear(bot, item) ? "路上有敵人" : null;

        /// <summary>A bot fights with what it has: once per bot and alarm.</summary>
        private static void NoteStay(Character bot, Item held, string why)
        {
            if (!Sidearm.Tiers || !staySaid.Add(bot)) { return; }
            stayed++;
            Log.Detail(LogArea.Combat, $"[CWP 軍械] {bot.Name} 先用{(held == null ? "身上的武器" : $" {held.Name}")}：{why}");
        }

        /// <summary>
        /// An escort's or a sortie's choice of weapon by tier: <paramref name="score"/> as it is with &lt;Sidearm peace="best"&gt;;
        /// 0 for a special weapon, and for a heavy one with "escort" not in &lt;Sidearm heavyfor&gt;; a heavy weapon for a bot
        /// with none is worth the detour at any gain (<paramref name="gain"/>, the margin a swap must beat), for one sent out
        /// at once only when it is near.
        /// </summary>
        internal static float DrawScore(Character bot, Item item, Item held, float score, float gain, bool rush)
        {
            if (!Sidearm.Tiers || score <= UselessScore) { return score; }
            var tier = Weapons.Get(item)?.Tier;
            if (Config.GetProfile(bot)?.Arm is ArmEntry arm && Sidearm.Named(arm, item)) { return score; }
            if (tier == WeaponTier.Special) { return 0f; }
            if (tier != WeaponTier.Heavy) { return score; }
            if (!Sidearm.HeavyFor("escort")) { return 0f; }
            if (held == null || Weapons.Get(held)?.Tier == WeaponTier.Heavy || (rush && CombatGear.Eta(bot, item) > SortieMaxTrip)) { return score; }
            return score + gain;
        }

        /// <summary>The bot's pistol stays on it beside the heavy weapon it takes along (else it went back and was fetched again after the trip).</summary>
        internal static bool KeepsBeside(Character bot, Item old, Item taken) =>
            Sidearm.Tiers && Sidearm.LockOf(bot) == old && Weapons.Get(old)?.Tier == WeaponTier.Sidearm && Weapons.Get(taken)?.Tier == WeaponTier.Heavy;

        /// <summary>The rounds of the weapons the armory issued stay with them until they go back (tidying's list).</summary>
        internal static void KeepIssuedAmmo(Character bot, ArmEntry arm, IReadOnlyCollection<Item> all, Dictionary<Item, string> kept)
        {
            if (!Sidearm.Tiers || issued.Count == 0) { return; }
            foreach (var weapon in all)
            {
                if (!IsIssued(weapon) || Weapons.Get(weapon) is not WeaponInfo info || info.Ammo.Length == 0) { continue; }
                float units = 0f;
                foreach (var ammo in all)
                {
                    if (units >= Math.Max(1, arm.Ammo) || !Weapons.IsUsableAmmoFor(ammo, info) || InsideWeapon(ammo)) { continue; }
                    kept.TryAdd(ammo, "登艦配發的彈藥");
                    units += Weapons.AmmoUnits(ammo);
                }
            }
        }

        /// <summary>For the status line: why the armory is open and what it did.</summary>
        private static string DrawSummary() => !Sidearm.Tiers ? "" :
            $"｜軍械庫 {(Drawing ? $"開著（{CauseWord(cause)}）" : "關著")}：架上 {RackText()}、去拿重火力 {drawn} 次、敵人先到而作罷 {calledOff}、用身上的先打 {stayed} 人";
    }
}
