using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.2 M3 gate cache (SPEC-2.22.2 §4 M3, switch &lt;CombatFixes gatecache&gt;): vanilla calls AIObjectiveCombat.UseWeapon
    /// every frame while a bot aims, and the lane and blast tests (limb capsules of every crewmate near the line) ran in
    /// each of those frames. Their answer is kept per (bot, enemy, weapon) for <see cref="GateMemo"/> seconds. A round
    /// that actually leaves the barrel on a kept answer is tested again right then (RangedUsePrefix), so the cache only
    /// spares the frames in which nothing is fired; a friendly hit by the bot (InjuryLog) drops its answer at once.
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>How long a lane verdict is kept (s).</summary>
        private const double GateMemo = 0.1;

        private struct LaneMemo
        {
            public Character Enemy;
            public Item Weapon;
            public double At;
            public Character Blocker;
            public string Reason;
            public bool Duck;
        }

        private static readonly Dictionary<Character, LaneMemo> laneMemo = new Dictionary<Character, LaneMemo>();
        /// <summary>The checked UseWeapon of this frame took its lane verdict from the cache (the round is tested again).</summary>
        private static bool firingFromMemo;

        /// <summary>Kept lane verdicts in use (the 敵我、補丁與敵船 group reads it).</summary>
        internal static int GateMemos => laneMemo.Count;

        /// <summary>
        /// The crewmate in the lane or the blast of this shot (null: clear), with the reason text; from the cache when it is
        /// younger than <see cref="GateMemo"/> for the same enemy and weapon (<paramref name="cached"/> true).
        /// </summary>
        private static Character LaneVerdict(Character bot, Character enemy, Item weapon, ItemComponent component, double now,
            out string reason, out bool duck, out bool cached)
        {
            if (Fixes.GateCache.On && laneMemo.TryGetValue(bot, out var m) && m.Enemy == enemy && m.Weapon == weapon && now - m.At < GateMemo)
            {
                reason = m.Reason;
                duck = m.Duck;
                cached = true;
                return m.Blocker;
            }
            reason = Crowded(bot, enemy) ? "在射線上（房間裡人多，從嚴）" : "在射線上";
            var blocker = LaneBlocked(bot, enemy, weapon, component, 0f, out duck);
            if (blocker == null && component is RangedWeapon ranged)
            {
                blocker = InBlast(bot, enemy, BlastRadius(ranged));
                reason = "在爆炸範圍內";
            }
            cached = false;
            if (Fixes.GateCache.On)
            {
                if (laneMemo.Count > 64) { laneMemo.Clear(); }
                laneMemo[bot] = new LaneMemo { Enemy = enemy, Weapon = weapon, At = now, Blocker = blocker, Reason = reason, Duck = duck };
            }
            return blocker;
        }

        /// <summary>
        /// A round about to leave on a cached "clear": tested again now (lane and blast). True: someone of ours stepped in, the
        /// round is held and the kept verdict dropped.
        /// </summary>
        private static bool StaleClear(Character bot, Character enemy, RangedWeapon gun)
        {
            if (!firingFromMemo || enemy == null || gun?.Item == null) { return false; }
            var blocker = LaneBlocked(bot, enemy, gun.Item, gun, 0f, out _) ?? InBlast(bot, enemy, BlastRadius(gun));
            if (blocker == null) { return false; }
            laneMemo.Remove(bot);
            Count("快取過期擋下");
            return true;
        }

        /// <summary>InjuryLog: the bot just hit one of ours. Its kept lane verdict goes at once.</summary>
        internal static void ForgetGate(Character bot)
        {
            if (bot != null) { laneMemo.Remove(bot); }
        }

        /// <summary>Round start.</summary>
        private static void ResetGate()
        {
            laneMemo.Clear();
            firingFromMemo = false;
        }
    }
}
