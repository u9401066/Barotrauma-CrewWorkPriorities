using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The one weapon arbiter (2.20.7). Before, the sidearm was whatever weapon rated best at the moment, by its ammo
    /// aboard: one magazine more or less and another gun became "the" sidearm, tidying put the first one back, the bot
    /// went for a new one, and vanilla's fights brought more (2.20.5: a mechanic with four guns, a knife put away and back on
    /// the escort half an hour later). Now one weapon is locked per bot and stays until it is lost, broken or has no usable
    /// ammo aboard, or another weapon it carries rates &lt;Sidearm margin&gt;% better at two reviews in a row (10 s apart).
    /// The lock is claimed on the carry ledger; tidying keeps it and puts the others back. &lt;Sidearm lock="false"&gt;:
    /// 2.20.6's best of the moment.
    /// </summary>
    internal static partial class Sidearm
    {
        private sealed class Locked
        {
            public Item Weapon;
            public double Since;
            /// <summary>The weapon that rated better at the last review, and how many reviews in a row.</summary>
            public Item Challenger;
            public int Streak;
        }

        private const double ReviewInterval = 10.0;
        private const int StreakNeeded = 2;
        private static Dictionary<Character, Locked> locks => Mine.locks;
        private static Dictionary<Character, double> nextReview => Mine.nextReview;
        private static ref int switches => ref Mine.switches;

        /// <summary>The bot's locked sidearm (null: none, or &lt;Sidearm lock="false"&gt;).</summary>
        internal static Item LockOf(Character bot) => bot != null && locks.TryGetValue(bot, out var l) ? l.Weapon : null;

        /// <summary>
        /// The weapon's rating for this bot if it can serve as its sidearm: on it, not broken, and a melee weapon or one with
        /// ammo in it, on the bot or aboard. Away from the sub (nothing to fetch) an empty gun still serves until it is back.
        /// </summary>
        private static float? Usable(Character bot, ArmEntry arm, Item weapon)
        {
            if (!Weapons.Works(weapon) || weapon.GetRootInventoryOwner() != bot) { return null; }
            bool fetch = Armory.CanFetch(bot);
            if (Armory.Rated(arm, weapon, bot, arm.Ammo, fetch) is float rated && rated > Useless) { return rated; }
            return fetch ? null : Useless;
        }

        /// <summary>
        /// The bot's sidearm: the locked one while it serves; else (none yet, or lost, broken, out of ammo) the best usable
        /// weapon it carries is locked now; null if it carries none. 2.25.0: a pistol before anything heavier, so a heavy
        /// weapon locked for want of one gives way as soon as the bot has a pistol.
        /// </summary>
        private static Item Held(Character bot, ArmEntry arm)
        {
            if (!Settings.Lock)
            {
                var best = BestWorn(bot, arm, out float rated);
                return best != null && rated > Useless ? best : null;
            }
            locks.TryGetValue(bot, out var locked);
            bool serves = locked != null && Usable(bot, arm, locked.Weapon) != null;
            // 2.26.2: a pistol a player gave it is the one it wears; the crew's own goes back (it kept both). Not in place of a guard's heavy
            // gun (<Sidearm guards>): the gift stays beside that.
            if (serves && Weapons.Get(locked.Weapon).Tier != WeaponTier.Heavy && !Tidy.IsGiven(locked.Weapon, bot) && Armory.BestHeld(bot, arm, out float liked, i => Weapons.Get(i).Tier == WeaponTier.Sidearm && Tidy.IsGiven(i, bot)) is Item gift && liked > Useless)
            {
                SetLock(bot, gift, "玩家給的");
                return gift;
            }
            if (serves && Wears(bot, arm, locked.Weapon)) { return locked.Weapon; }
            var weapon = BestWorn(bot, arm, out float score);
            if (serves && (weapon == null || score <= Useless || !Wears(bot, arm, weapon))) { return locked.Weapon; }
            if (weapon == null || score <= Useless)
            {
                if (locked != null)
                {
                    locks.Remove(bot);
                    Log.Line($"[CWP 常備] {bot.Name} 的常備武器 {locked.Weapon?.Name} {LostWhy(bot, locked.Weapon)}，身上也沒有別把能用", Color.Orange);
                }
                return null;
            }
            SetLock(bot, weapon, locked == null ? "身上能用的最好一把" : serves ? "平時帶手槍" : $"{locked.Weapon?.Name} {LostWhy(bot, locked.Weapon)}");
            return weapon;
        }

        private static string LostWhy(Character bot, Item weapon) =>
            weapon == null || weapon.Removed ? "不見了" :
            weapon.GetRootInventoryOwner() != bot ? "不在身上了" :
            !Weapons.Works(weapon) ? "壞了" : "船上沒有能用的彈藥";

        /// <summary>Locks <paramref name="weapon"/> as the bot's sidearm and claims it on the carry ledger.</summary>
        private static void SetLock(Character bot, Item weapon, string why)
        {
            var old = LockOf(bot);
            // Never for itself: that counted as a change and let go of the weapon's own claim on the carry ledger.
            if (old == weapon) { return; }
            locks[bot] = new Locked { Weapon = weapon, Since = GameClock.Now };
            if (old != null) { switches++; }
            CarryLedger.Claim(bot, weapon, "常備武器", "鎖定的常備武器", () => LockOf(bot) == weapon && weapon.GetRootInventoryOwner() == bot);
            if (old != null) { CarryLedger.Release(bot, old, "常備武器"); }
            Log.Line(old == null
                ? $"[CWP 常備] {bot.Name} 的常備武器：{weapon.Name}（{why}，{AmmoText(weapon, bot)}）"
                : $"[CWP 常備] {bot.Name} 換常備武器：{old.Name} → {weapon.Name}（{why}）{(old.GetRootInventoryOwner() == bot ? $"；{old.Name} 之後收回櫃子" : "")}", Color.LightBlue);
        }

        /// <summary>
        /// Per bot every 10 s (from the module's hook): locks a weapon if it has none, replaces a lost one, and lets a better
        /// one in only when it rates &lt;Sidearm margin&gt;% better at two reviews in a row.
        /// </summary>
        private static void Review(Character bot)
        {
            if (!Settings.Lock || !Config.IsAuthority || bot == null || bot.IsDead || bot.Removed) { return; }
            double now = GameClock.Now;
            if (nextReview.TryGetValue(bot, out double due) && now < due) { return; }
            if (nextReview.Count > 256) { nextReview.Clear(); }
            nextReview[bot] = now + ReviewInterval;
            var arm = ArmOf(bot);
            if (arm == null)
            {
                locks.Remove(bot);
                return;
            }
            if (!locks.TryGetValue(bot, out var locked) || Usable(bot, arm, locked.Weapon) is not float lockedScore)
            {
                Held(bot, arm);
                return;
            }
            // Away from the sub the ratings only count what it carries: no change of weapon out there.
            if (!Armory.CanFetch(bot) || Tidy.IsGiven(locked.Weapon, bot)) { return; }
            var best = BestWorn(bot, arm, out float score);
            if (best == null || best == locked.Weapon || score < lockedScore * (1f + Settings.Margin / 100f))
            {
                locked.Challenger = null;
                locked.Streak = 0;
                return;
            }
            if (locked.Challenger == best) { locked.Streak++; }
            else
            {
                locked.Challenger = best;
                locked.Streak = 1;
            }
            if (locked.Streak < StreakNeeded) { return; }
            SetLock(bot, best, $"評分 {lockedScore:0.#} → {score:0.#}，連續 {StreakNeeded} 次高出 {Settings.Margin:0}% 以上");
        }

        private static string LockSummary() => Settings.Lock ? $"｜鎖定後換過 {switches} 次" : "｜不鎖定（lock=false）";
    }
}
