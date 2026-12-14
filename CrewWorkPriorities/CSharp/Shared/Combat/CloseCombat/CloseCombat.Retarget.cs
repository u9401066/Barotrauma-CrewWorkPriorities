using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// RETARGET (2.21.3): a shooter held by the shooter cap (or, review fix, by a tangle) on one intruder for 3 s, whose fight loop also has a combat on
    /// another intruder with a free shooter's slot within 15 s' walk, takes that one first: a postfix on
    /// AIObjectiveCombat.GetPriority (after every other) halves the held one's priority for 10 s (never to 0) and the loop's
    /// sort makes the other current (V14); after a tangle hold, only another intruder nobody is wrapped up with. Only a fight
    /// loop's sub-objectives are lowered, never a top-level combat (91+, self-defence and what it sees: then no retarget is
    /// started, counted "轉目標：上層戰鬥，不改"), never with a player order, never when the held one hit the shooter in the last 5 s.
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>The cap hold that starts a retarget (s).</summary>
        private const double RetargetAfter = 3.0;
        /// <summary>How long the held target's priority is halved (s).</summary>
        private const double RetargetFor = 10.0;
        /// <summary>The other intruder at most this far (walking seconds).</summary>
        private const float RetargetWalk = 15f;

        private static readonly Dictionary<Character, (Character Enemy, Character Other, double Until)> retarget = new Dictionary<Character, (Character, Character, double)>();

        /// <summary>Forgets the retargets (round start).</summary>
        private static void ResetRetarget()
        {
            retarget.Clear();
            noRetargetLog.Clear();
        }

        /// <summary>Every retarget now: shooter, the held target, the one taken first, until (the monitors and the scenario).</summary>
        internal static IEnumerable<(Character Shooter, Character Enemy, Character Other, double Until)> Retargets() =>
            retarget.Select(kv => (kv.Key, kv.Value.Enemy, kv.Value.Other, kv.Value.Until));

        /// <summary>Once a second: ends (time, the other gone, the held one on the shooter), then starts new ones.</summary>
        private static void RetargetTick(double now)
        {
            foreach (var kv in retarget.ToList())
            {
                var (e, other, until) = kv.Value;
                if (!Fixes.Retarget.On || now >= until || other.Removed || other.IsDead || e.Removed || e.IsDead || OnMe(kv.Key, e) || kv.Key.IsDead)
                {
                    retarget.Remove(kv.Key);
                }
            }
            if (!Fixes.Retarget.On) { return; }
            foreach (var kv in held.ToList())
            {
                var s = kv.Key;
                if (retarget.ContainsKey(s) || !Config.IsManagedBot(s)) { continue; }
                // The cap's hold, or (2.21.3 review) a tangle's: a shooter that can't fire past a crewmate takes another one.
                bool cap = CapHeldFor(s, now) >= RetargetAfter;
                bool tangled = !cap && TangleHeldFor(s, now) >= RetargetAfter;
                if (!cap && !tangled) { continue; }
                var e = kv.Value.Enemy;
                if (now - InjuryLog.LastHitFrom(s, e) < 5.0) { continue; }
                if (HasOrder(s)) { continue; }
                var m = (s.AIController as HumanAIController)?.ObjectiveManager;
                var loop = m?.GetObjective<AIObjectiveFightIntruders>();
                if (loop == null) { continue; }
                // Review fix: only a fight loop's combat can be lowered; a top-level one on the enemy (what hit it, what it
                // saw) or an order's keeps the shooter there, so no retarget is claimed.
                if (CombatRoles.CurrentCombats(s).Any(o => o.Enemy == e && (m.Objectives.Contains(o) || m.CurrentOrders.Any(x => x?.Objective == o))))
                {
                    NoRetarget(s, e, now);
                    continue;
                }
                var other = loop.SubObjectives.OfType<AIObjectiveCombat>()
                    .Select(o => o.Enemy)
                    .Where(o => o != null && o != e && !o.Removed && !o.IsDead && CombatRoles.Inside(o) && ShooterSlotFree(o, s, now) &&
                        (!tangled || CombatRoles.Tangle(o, s).Count == 0))
                    .Select(o => (Enemy: o, Walk: HullChart.Seconds(s, o.CurrentHull)))
                    .Where(o => o.Walk <= RetargetWalk)
                    .OrderBy(o => o.Walk)
                    .FirstOrDefault();
                if (other.Enemy == null) { continue; }
                retarget[s] = (e, other.Enemy, now + RetargetFor);
                if (s.AIController is HumanAIController ai) { ai.SortTimer = 0f; }
                string held0 = cap ? $"已有 {Settings.RoomShooters} 個射手" : "跟隊友纏鬥";
                Coordinate(Rule.Retarget, s, $"{e.DisplayName} {held0} → 先打 {other.Enemy.DisplayName}（走 {other.Walk:0} 秒）", cap ? null : "纏鬥中改打別隻", now);
            }
        }

        /// <summary>The last "top-level combat, no retarget" line per shooter.</summary>
        private static readonly Dictionary<Character, double> noRetargetLog = new Dictionary<Character, double>();

        /// <summary>A retarget skipped: the shooter's combat on the held target is top-level (counted, a line every 10 s).</summary>
        private static void NoRetarget(Character s, Character e, double now)
        {
            Audit.Count(Coord, "轉目標：上層戰鬥，不改");
            if (noRetargetLog.TryGetValue(s, out double last) && now - last < LogRepeat) { return; }
            if (noRetargetLog.Count > 64) { noRetargetLog.Clear(); }
            noRetargetLog[s] = now;
            DebugConsole.NewMessage($"[CWP 協同] {s.Name} 不轉目標：對 {e.DisplayName} 是上層戰鬥（被打或看到的），降不了（規則：{WordOf(Rule.Retarget)}）", Microsoft.Xna.Framework.Color.Khaki);
        }

        /// <summary>
        /// Postfix of AIObjectiveCombat.GetPriority (Patcher.Last): a retargeted shooter's fight-loop combat on the held
        /// target gets half its priority (never 0) while the retarget lasts; Priority is set too (the loop sorts by it).
        /// </summary>
        public static void CombatPriorityPostfix(AIObjectiveCombat __instance, ref float __result)
        {
            if (retarget.Count == 0 || __result <= 0f) { return; }
            try
            {
                if (!retarget.TryGetValue(__instance.character, out var r) || r.Enemy != __instance.Enemy || Timing.TotalTime >= r.Until) { return; }
                // A fight loop's sub-objective only (the loop adds them without a source): never a top-level combat or an order's.
                var m = __instance.objectiveManager;
                if (m == null || m.Objectives.Contains(__instance) || m.CurrentOrders.Any(o => o?.Objective == __instance)) { return; }
                __result = Math.Max(__result * 0.5f, 0.01f);
                __instance.Priority = __result;
            }
            catch (Exception e) { ModLog.Error("CloseCombat.GetPriority", e); }
        }
    }
}
