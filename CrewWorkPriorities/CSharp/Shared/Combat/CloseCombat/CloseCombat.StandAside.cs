using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A-N (2.21.3): a non-fighter, or any tangled crewmate a shooter asks, steps out of the line: a latch per (bot, enemy)
    /// that a prefix on AIObjectiveCombat.Act enforces on every combat of that bot on that enemy (top-level or a fight
    /// loop's, now or created later: V9, V10) by setting Mode to Retreat and holding the cool-down so the objective doesn't
    /// end mid-latch. When a latch ends, a fight loop's combat it turned gets its first mode back (review fix 2: a loop's
    /// combat that ended by its cool-down removed the enemy from every bot's reported targets); any other retreat ends by
    /// itself within 2 s and vanilla makes a new combat if one is needed. SELF_DEFENCE: grabbed, hit hand to hand while
    /// aside with no way out, pursued for 4 s (1 s once hit) or cornered, or (review fix 2) hit or pursued up close while
    /// carrying a loaded gun, the bot fights back (Offensive, unless the casualty rule has it in retreat: IA10); only grabbed
    /// or with no way out may it swing at an armed boarder someone else shoots (pursued or shooting back: NO_MELEE stays,
    /// until it is cornered or knifed with no gun and no way out: "自衛升級"). A non-fighter that can shoot back (a loaded
    /// gun, not wrapped up, or the enemy on it) isn't latched by proximity (vanilla backs away firing; the helpers are in
    /// CloseCombat.SelfDefence.cs). This file and Casualty.cs are the only writers of AIObjectiveCombat.Mode (lint R15).
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>One stand-aside latch on (bot, enemy).</summary>
        private sealed class Latch
        {
            /// <summary>When it was latched, the earliest it may end, why.</summary>
            public double Since, MinUntil;
            /// <summary>Why it was latched ("近身", "S 要開槍", "居下風").</summary>
            public string Reason;
            /// <summary>A shooter asked (rather than proximity): the latch holds while someone else wants the lane.</summary>
            public bool Asked;
            /// <summary>In SELF_DEFENCE since <see cref="SelfSince"/>, and why.</summary>
            public bool Self;
            /// <summary>When self-defence began.</summary>
            public double SelfSince = double.NegativeInfinity;
            /// <summary>Its condition false since (ends after 3 s); the enemy close since (pursuit); no retreat room since (cornered).</summary>
            public double CondFalseSince = double.NegativeInfinity, NearSince = double.NegativeInfinity, CorneredSince = double.NegativeInfinity;
            /// <summary>The last hit by this enemy seen while latched, and whether it was melee.</summary>
            public double LastHitByEnemy = double.NegativeInfinity;
            public bool LastHitMelee;
            /// <summary>The hit a retreat was last sent round for (a shot from afar: another room, review fix).</summary>
            public double RerouteFor = double.NegativeInfinity;
            /// <summary>Why it defends itself ("被抓住", "退開中被打", "被追著打", "無處可退").</summary>
            public string SelfWhy;
            /// <summary>The stand-aside line was said for this latch.</summary>
            public bool Said;
            /// <summary>The combats the Act prefix turned to Retreat (a fight loop's get their first mode back at the end).</summary>
            public readonly List<AIObjectiveCombat> Turned = new List<AIObjectiveCombat>();
        }

        /// <summary>A non-fighter this close to an armed boarder (px) is latched aside.</summary>
        private const float AsideRange = 300f;
        /// <summary>A latch's condition holds within this distance (px; wider than the entry: no flapping).</summary>
        private const float AsideKeep = 400f;
        /// <summary>The condition false this long ends a latch (s).</summary>
        private const double AsideGrace = 3.0;
        /// <summary>SELF_DEFENCE: the enemy within this distance (px) for <see cref="ChasedFor"/> seconds is pursuit.</summary>
        private const float ChasedNear = 160f;
        /// <summary>SELF_DEFENCE: pursuit time (s).</summary>
        private const double ChasedFor = 4.0;
        /// <summary>SELF_DEFENCE: no retreat room with the enemy this close (px) for 2 s is cornered.</summary>
        private const float CorneredNear = 100f;
        /// <summary>SELF_DEFENCE ends after this long without a hit from the enemy (s), the enemy beyond <see cref="SelfClear"/>.</summary>
        private const double SelfQuiet = 8.0;
        /// <summary>SELF_DEFENCE ends only with the enemy this far (px).</summary>
        private const float SelfClear = 200f;
        /// <summary>No new latch on the same pair until this long after self-defence began (s).</summary>
        private const double ReLatchAfter = 10.0;

        private static readonly Dictionary<(Character N, Character E), Latch> aside = new Dictionary<(Character, Character), Latch>();
        private static readonly Dictionary<(Character, Character), double> reLatch = new Dictionary<(Character, Character), double>();

        /// <summary>Forgets the latches (round start).</summary>
        private static void ResetAside()
        {
            aside.Clear();
            reLatch.Clear();
        }

        /// <summary>The bot is in SELF_DEFENCE against <paramref name="enemy"/>.</summary>
        internal static bool InSelfDefence(Character bot, Character enemy) => aside.Count > 0 && aside.TryGetValue((bot, enemy), out var l) && l.Self;

        /// <summary>
        /// Self-defence lets the bot swing (2.21.3 review): grabbed, or no way to get away (hit hand to hand or cornered with no
        /// retreat). Pursued only, it fights back with what it may (a gun) and NO_MELEE stays while someone else shoots.
        /// </summary>
        internal static bool SelfMeleeAllowed(Character bot, Character enemy) =>
            EnemyAIController.IsLatchedTo(enemy, bot) || (aside.Count > 0 && aside.TryGetValue((bot, enemy), out var l) && l.Self && !GunOnly(l.SelfWhy));

        /// <summary>The self-defence reasons that keep NO_MELEE (and that a call-back may end).</summary>
        private const string Chased = "被追著打", ShootBack = "近身開槍還擊";

        /// <summary>The shooting-back self-defence's reason (the monitors leave it out of M-A5f: it starts at once by design).</summary>
        internal const string ShootBackWhy = ShootBack;

        /// <summary>A self-defence that keeps NO_MELEE: pursued, or shooting back up close (review fix 2).</summary>
        private static bool GunOnly(string why) => why == Chased || why == ShootBack;

        /// <summary>The bot stands aside from <paramref name="enemy"/> (latched, not defending itself).</summary>
        internal static bool StoodAside(Character bot, Character enemy) => aside.Count > 0 && aside.TryGetValue((bot, enemy), out var l) && !l.Self;

        /// <summary>Every latch: bot, enemy, since, in self-defence, since when and why (the monitors).</summary>
        internal static IEnumerable<(Character Bot, Character Enemy, double Since, bool Self, double SelfSince, string SelfWhy)> Latches() =>
            aside.Select(kv => (kv.Key.N, kv.Key.E, kv.Value.Since, kv.Value.Self, kv.Value.SelfSince, kv.Value.SelfWhy));

        /// <summary>
        /// NO_MELEE (IA2): a non-fighter inside, the enemy armed (or a husk), someone else shooting at it, not latched on the
        /// bot and the bot not defending itself hand to hand (<see cref="SelfMeleeAllowed"/>). &lt;CombatFixes standaside&gt;.
        /// </summary>
        internal static bool MeleeForbidden(Character n, Character e)
        {
            if (!Fixes.StandAside.On || e == null || !Config.IsManagedBot(n) || !CombatRoles.Inside(n)) { return false; }
            if (SelfMeleeAllowed(n, e)) { return false; }
            return CombatRoles.ArmedHostile(e) && CombatRoles.IsNonFighter(n) && CombatRoles.EngagerBesides(e, n) != null;
        }

        /// <summary>Latches may hold: &lt;CombatFixes standaside&gt; (proximity, asks) or &lt;CombatFixes callback&gt; (call-backs) is on.</summary>
        private static bool LatchesOn => Fixes.StandAside.On || Fixes.Callback.On;

        /// <summary>The casualty rule has this bot in retreat (IA10: self-defence never turns it to Offensive).</summary>
        private static bool CasualtyRetreating(Character c) => Casualty.Retreating(c);

        /// <summary>
        /// ASK_ASIDE: a shooter asks <paramref name="n"/> to step aside from <paramref name="e"/> for at least
        /// <paramref name="minSeconds"/> (a front-line bot too: the call-back). A bot in self-defence or just out of it isn't
        /// asked, unless <paramref name="overSelf"/> (the call-back of a losing one, review fix) and it is only pursued or
        /// shooting back with the enemy not on it (review fix 2: a retreat with the enemy at its back is no shot for anyone):
        /// it steps aside again (counted "自衛被叫退"). A helper assisting against the enemy ends its assist ("被叫退").
        /// </summary>
        private static void Ask(Character n, Character e, Character by, string why, double minSeconds, double now, bool overSelf = false)
        {
            if (!Config.IsManagedBot(n) || !CombatRoles.Inside(n) || e == null) { return; }
            if (aside.TryGetValue((n, e), out var l))
            {
                if (l.Self && overSelf && GunOnly(l.SelfWhy) && !EnemyAIController.IsLatchedTo(e, n) && !OnItsBack(e, n))
                {
                    EndAssistBy(n, e, "被叫退", now);
                    aside[(n, e)] = new Latch { Since = now, MinUntil = now + minSeconds, Reason = why, Asked = true };
                    Audit.Count(Coord, "自衛被叫退");
                    Coordinate(Rule.StandAside, n, $"{e.DisplayName}，{why}（原本在自衛）", at: now);
                    return;
                }
                if (l.Self) { return; }
                l.Asked = true;
                l.MinUntil = Math.Max(l.MinUntil, now + minSeconds);
                return;
            }
            if (reLatch.TryGetValue((n, e), out double after) && now < after) { return; }
            LatchOn(n, e, why, now + minSeconds, asked: true, now);
        }

        /// <summary>Latches (bot, enemy) aside: counted and logged; the line is said when the Act prefix first turns a combat round.</summary>
        private static void LatchOn(Character n, Character e, string reason, double minUntil, bool asked, double now)
        {
            if (aside.Count > 64) { foreach (var gone in aside.Keys.Where(k => k.N.Removed || k.E.Removed || k.N.IsDead || k.E.IsDead).ToList()) { aside.Remove(gone); } }
            // Review fix 2: a helper called back from its assist frees the slot at once, with its own exit and cool-down.
            EndAssistBy(n, e, "被叫退", now);
            aside[(n, e)] = new Latch { Since = now, MinUntil = minUntil, Reason = reason, Asked = asked };
            Coordinate(Rule.StandAside, n, $"{e.DisplayName}，{reason}", at: now);
        }

        /// <summary>
        /// Prefix of AIObjectiveCombat.Act: a combat of a latched bot on its enemy retreats (Mode = Retreat) and its cool-down
        /// is kept at 2 s or more while latched, whichever objective instance it is (IA11). Nothing while self-defending.
        /// </summary>
        public static void ActPrefix(AIObjectiveCombat __instance)
        {
            if (aside.Count == 0) { return; }
            try
            {
                var n = __instance.character;
                var e = __instance.Enemy;
                if (e == null || !aside.TryGetValue((n, e), out var l) || l.Self || !Active || !LatchesOn) { return; }
                if (__instance.Mode != AIObjectiveCombat.CombatMode.Retreat)
                {
                    __instance.Mode = AIObjectiveCombat.CombatMode.Retreat;
                    if (!l.Turned.Contains(__instance) && l.Turned.Count < 16) { l.Turned.Add(__instance); }
                    if (!l.Said)
                    {
                        l.Said = true;
                        SayLine(n, Talk.Alert, "combat.standaside", "我退開，你打！", 20f);
                    }
                }
                if (__instance.coolDownTimer < 2f) { __instance.coolDownTimer = 2f; }
            }
            catch (Exception ex) { ModLog.Error("CloseCombat.Act", ex); }
        }

        /// <summary>
        /// Once a second: non-fighters within 300 px of an armed boarder someone else shoots at are latched; each latch's
        /// self-defence entries (grabbed, hit by it, chased 4 s, cornered 2 s), its end (condition false 3 s after its minimum
        /// time) and the end of self-defence (8 s without a hit, the enemy beyond 2 m).
        /// </summary>
        private static void AsideTick(double now)
        {
            // Both switches off (or a legacy round) mid-round: no latch holds (the retreats end by themselves).
            if (!LatchesOn)
            {
                foreach (var kv in aside) { Release(kv.Key.N, kv.Value); }
                aside.Clear();
                return;
            }
            if (Fixes.StandAside.On)
            {
                foreach (var e in CombatRoles.FoughtEnemies())
                {
                    if (!CombatRoles.ArmedHostile(e)) { continue; }
                    foreach (var n in Character.CharacterList)
                    {
                        if (aside.ContainsKey((n, e)) || !Config.IsManagedBot(n) || n.IsIncapacitated) { continue; }
                        if (Vector2.DistanceSquared(n.WorldPosition, e.WorldPosition) > AsideRange * AsideRange) { continue; }
                        if (reLatch.TryGetValue((n, e), out double after) && now < after) { continue; }
                        if (MeleeForbidden(n, e) && !GunReady(n, e) && !ShootsBack(n, e, now)) { LatchOn(n, e, "近身", now, asked: false, now); }
                    }
                }
            }
            foreach (var kv in aside.ToList())
            {
                var (n, e) = kv.Key;
                var l = kv.Value;
                if (e.Removed || e.IsDead || n.Removed || n.IsDead || !Config.IsManagedBot(n) || !CombatRoles.Inside(e) || !CombatRoles.Inside(n))
                {
                    if (!n.Removed && !n.IsDead) { Release(n, l); }
                    aside.Remove(kv.Key);
                    continue;
                }
                // Per attacker: a crewmate's stray round right after the enemy's blow doesn't hide the blow (review fix).
                double hitAt = InjuryLog.LastHitFrom(n, e, out bool melee);
                if (hitAt >= l.Since && hitAt >= l.LastHitByEnemy)
                {
                    l.LastHitByEnemy = hitAt;
                    l.LastHitMelee = melee;
                }
                float d = Vector2.Distance(n.WorldPosition, e.WorldPosition);
                if (l.Self)
                {
                    // Review fix 2: pursued or shooting back is no lifelong verdict: cornered, or knifed with no gun and no way out, it may swing.
                    if (GunOnly(l.SelfWhy) && UpgradeWhy(n, e, l, d, now) is string up) { Upgrade(n, e, l, up, now); }
                    if (now - l.LastHitByEnemy >= SelfQuiet && now - l.SelfSince >= SelfQuiet && d > SelfClear)
                    {
                        Release(n, l);
                        aside.Remove(kv.Key);
                        reLatch[kv.Key] = Math.Max(now, l.SelfSince + ReLatchAfter);
                    }
                    continue;
                }
                string self = SelfDefenceWhy(n, e, l, d, now);
                if (self != null)
                {
                    EnterSelfDefence(n, e, l, self, now);
                    continue;
                }
                bool wanted = now < l.MinUntil || (d <= AsideKeep && (l.Asked ? CombatRoles.EngagerBesides(e, n) != null : MeleeForbidden(n, e) && !GunReady(n, e)));
                if (wanted)
                {
                    l.CondFalseSince = double.NegativeInfinity;
                    continue;
                }
                if (l.CondFalseSince == double.NegativeInfinity) { l.CondFalseSince = now; }
                if (now - l.CondFalseSince >= AsideGrace)
                {
                    Release(n, l);
                    aside.Remove(kv.Key);
                }
            }
        }

        /// <summary>
        /// A latch ends (review fix 2): a fight loop's combat it turned to Retreat gets its first mode back, so it doesn't run
        /// out its cool-down and complete (vanilla's AIObjectiveFightIntruders.OnObjectiveCompleted then removes the enemy from
        /// every bot's reported targets and every other loop drops its combat on it). Not while the casualty rule has the bot
        /// in retreat (IA10); a top-level combat ends as before. Counted "退開結束：迴圈戰鬥改回原模式".
        /// </summary>
        private static void Release(Character n, Latch l)
        {
            if (l.Turned.Count == 0 || CasualtyRetreating(n)) { return; }
            var loop = (n.AIController as HumanAIController)?.ObjectiveManager?.GetObjective<AIObjectiveFightIntruders>();
            foreach (var o in l.Turned)
            {
                if (loop == null || o.Abandon || o.IsCompleted || o.Mode != AIObjectiveCombat.CombatMode.Retreat || o.initialMode == AIObjectiveCombat.CombatMode.Retreat) { continue; }
                if (!loop.SubObjectives.Contains(o)) { continue; }
                o.Mode = o.initialMode;
                Audit.Count(Coord, "退開結束：迴圈戰鬥改回原模式");
            }
            l.Turned.Clear();
        }

        /// <summary>
        /// SELF_DEFENCE: the bot's retreating combats on the enemy go Offensive unless the casualty rule has it in retreat
        /// (IA10), a line, counted "自衛：why"; NO_MELEE is lifted for the pair only as <see cref="SelfMeleeAllowed"/> says.
        /// </summary>
        private static void EnterSelfDefence(Character n, Character e, Latch l, string why, double now)
        {
            // M-A5 (IA12): how long a stood-aside bot took to fight back after the enemy hit it.
            if (l.LastHitByEnemy > double.NegativeInfinity) { Audit.Sample(Coord, "退開中被打→自衛（秒）", now - l.LastHitByEnemy); }
            l.Self = true;
            l.SelfSince = now;
            l.SelfWhy = why;
            GoOffensive(n, e);
            SayLine(n, Talk.Alert, "combat.selfdefence", "被纏住了，我自己打！", 20f);
            Coordinate(Rule.SelfDefence, n, $"{e.DisplayName}{(CasualtyRetreating(n) ? "（傷兵撤退中，不改成進攻）" : "")}", why, now);
        }

        /// <summary>The bot's retreating combats on the enemy go Offensive, unless the casualty rule has it in retreat (IA10).</summary>
        private static void GoOffensive(Character n, Character e)
        {
            if (CasualtyRetreating(n)) { return; }
            foreach (var combat in CombatRoles.CurrentCombats(n).Where(o => o.Enemy == e && o.Mode == AIObjectiveCombat.CombatMode.Retreat).ToList())
            {
                combat.Mode = AIObjectiveCombat.CombatMode.Offensive;
            }
        }

        /// <summary>
        /// A pursued or shooting-back self-defence may swing now (review fix 2): the new reason, counted "自衛升級", logged, and
        /// a retreat vanilla fell back to (no usable gun) turned Offensive again so the melee weapon is chosen.
        /// </summary>
        private static void Upgrade(Character n, Character e, Latch l, string why, double now)
        {
            string was = l.SelfWhy;
            l.SelfWhy = why;
            Audit.Count(Coord, "自衛升級");
            GoOffensive(n, e);
            Coordinate(Rule.SelfDefence, n, $"{e.DisplayName}（{was} → 可以近身）", why, now);
        }
    }
}
