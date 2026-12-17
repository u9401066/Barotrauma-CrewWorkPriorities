using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 近身協同's outcome monitors (2.21.3), once a second: what the enforcers let through, each counter with an outcome twin
    /// that doesn't go through the enforcer (the injury log's hits, the fight's own objectives). Read-only; every line names
    /// the mechanism (近身協同). 2.22.2 M1 keeps M-A1 (a round into a tangle) and the stand-aside monitors (M-A2 NO_MELEE's
    /// twin, M-A5 the latches, M-A5n, M-A5t); M-A3, M-A3r, M-A4 and M-A6 watched the deleted moves.
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>The mechanism the monitors report under (Audit.Mechanism.CloseCoord after the P0 contracts).</summary>
        private const string CoordMechanism = CloseCombat.Coord;
        /// <summary>A crewmate this close to the shooter's enemy is wrapped up with it (px, the same as CombatRoles).</summary>
        private const float CoordTangle = CombatRoles.TangledWith;

        private static double coordLast = double.NegativeInfinity;
        private static bool friendlyHooked;
        /// <summary>The level the monitors' memory belongs to.</summary>
        private static Level coordLevel;
        /// <summary>Friendly hits since the last tick: shooter, victim, the victim's distance to the shooter's enemy then (px; ∞: no enemy).</summary>
        private static readonly List<(Character Shooter, Character Victim, Character Enemy, float ToEnemy)> friendlyHits = new List<(Character, Character, Character, float)>();
        /// <summary>M-A5 (IA11): per latch, since when a combat on the enemy isn't retreating.</summary>
        private static readonly Dictionary<(Character, Character), double> unretreated = new Dictionary<(Character, Character), double>();
        /// <summary>M-A5n (review fix 2): per latch, since when its bot is being hit by the enemy while nobody of ours fires at it.</summary>
        private static readonly Dictionary<(Character, Character), double> unanswered = new Dictionary<(Character, Character), double>();
        /// <summary>M-A5t (review fix 2): the intruders some bot's fight loop had among its reported targets last second.</summary>
        private static readonly HashSet<Character> reportedLast = new HashSet<Character>();

        /// <summary>Round start: forgets the monitors' memory (not the injury log's hook).</summary>
        private static void ResetCloseCombat()
        {
            coordLast = double.NegativeInfinity;
            friendlyHits.Clear();
            unretreated.Clear();
            unanswered.Clear();
            reportedLast.Clear();
            // 2.22.2 (§19.3): the enemy vessels and the incident report's numbers (EnemyVessel has no module of its own).
            EnemyVessel.Reset();
        }

        /// <summary>The injury log's friendly hit, in its own frame: the victim's distance to what the shooter fights now (M-A1's twin).</summary>
        private static void OnFriendlyHit(Character shooter, Character victim, string weapon)
        {
            if (shooter == null || victim == null || friendlyHits.Count >= 64) { return; }
            var enemy = CombatRoles.CurrentCombats(shooter).Select(o => o.Enemy).FirstOrDefault();
            float d = enemy == null ? float.PositiveInfinity : Vector2.Distance(victim.WorldPosition, enemy.WorldPosition);
            friendlyHits.Add((shooter, victim, enemy, d));
        }

        /// <summary>The monitors M-A1, M-A2, M-A5 and M-A5t (Outcomes.Tick: Guard("近身協同", ...)).</summary>
        internal static void WatchCloseCombat(double now)
        {
            // A new round: forget the last one's (Reset does it too).
            if (coordLevel != Level.Loaded)
            {
                coordLevel = Level.Loaded;
                ResetCloseCombat();
            }
            if (!friendlyHooked)
            {
                friendlyHooked = true;
                InjuryLog.FriendlyHit += OnFriendlyHit;
            }
            double since = coordLast == double.NegativeInfinity ? now - 1.0 : coordLast;
            coordLast = now;
            WatchTangledShots(since);
            WatchNonFighterMelee(since);
            WatchLatches(now, since);
            WatchReported();
        }

        /// <summary>
        /// M-A5t (review fix 2): an intruder alive inside that every bot's fight loop dropped from its reported targets at once
        /// (vanilla's RemoveTargets when a loop's combat completes: a stand-aside latch's retreat ran out its cool-down).
        /// </summary>
        private static void WatchReported()
        {
            var current = new HashSet<Character>();
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c)) { continue; }
                var loop = (c.AIController as HumanAIController)?.ObjectiveManager?.GetObjective<AIObjectiveFightIntruders>();
                if (loop == null) { continue; }
                foreach (var t in loop.ReportedTargets) { if (t != null) { current.Add(t); } }
            }
            Audit.Watched(CoordMechanism, "M-A5t 回報目標", reportedLast.Count);
            foreach (var e in reportedLast)
            {
                if (current.Contains(e) || e.Removed || e.IsDead || e.IsIncapacitated || !CombatRoles.Inside(e) || !HomeScope.HostileHere(e)) { continue; }
                Audit.Note("協同", CoordMechanism, $"A5t|{e.ID}", $"{e.DisplayName} 還活著在船內，卻從每個 bot 的迎戰目標裡消失（迴圈戰鬥結束時原版清掉）");
            }
            reportedLast.Clear();
            reportedLast.UnionWith(current);
        }

        /// <summary>M-A1 (IA1): a round let go while a crewmate was wrapped up with its target; twin: a friendly hit whose victim was within 160 px of the shooter's enemy.</summary>
        private static void WatchTangledShots(double since)
        {
            var shots = CloseCombat.ShotsSince(since).ToList();
            Audit.Watched(CoordMechanism, "M-A1 擊發", shots.Count);
            foreach (var s in shots.Where(s => s.Tangled != null))
            {
                Audit.Note("誤傷", CoordMechanism, $"A1|{s.Shooter.ID}|{s.Enemy.ID}", $"{s.Shooter.Name} 在 {s.Tangled.Name} 跟 {s.Enemy.DisplayName} 纏鬥時開火");
            }
            Audit.Watched(CoordMechanism, "M-A1 誤傷", friendlyHits.Count);
            foreach (var h in friendlyHits.Where(h => h.Enemy != null && h.ToEnemy <= CoordTangle))
            {
                Audit.Note("誤傷", CoordMechanism, $"A1h|{h.Shooter.ID}|{h.Enemy.ID}", $"{h.Shooter.Name} 在 {h.Victim.Name} 跟 {h.Enemy.DisplayName} 纏鬥時開火（受傷紀錄：誤傷時他離敵人 {h.ToEnemy / 100f:0.#} 公尺）");
            }
            friendlyHits.Clear();
        }

        /// <summary>
        /// M-A2 (IA2): the injury log's melee hits by a non-fighter on an armed boarder someone else shoots at, unless it may
        /// swing (grabbed, or self-defence with no way out). Review fix 1: the leak list from the swing itself asked what
        /// NO_MELEE had just answered and could never fire; only this independent twin is kept.
        /// </summary>
        private static void WatchNonFighterMelee(double since)
        {
            var hits = InjuryLog.CrewHitsSince(since).Where(h => h.Melee).ToList();
            Audit.Watched(CoordMechanism, "M-A2 近戰命中", hits.Count);
            if (!Fixes.StandAside.On) { return; }
            foreach (var h in hits)
            {
                if (!Config.IsManagedBot(h.By) || !CombatRoles.IsNonFighter(h.By) || !CombatRoles.ArmedHostile(h.Victim)) { continue; }
                if (CloseCombat.SelfMeleeAllowed(h.By, h.Victim)) { continue; }
                var g = CombatRoles.EngagerBesides(h.Victim, h.By);
                if (g == null) { continue; }
                Audit.Note("協同", CoordMechanism, $"A2h|{h.By.ID}|{h.Victim.ID}", $"{h.By.Name} 跟有武器的 {h.Victim.DisplayName} 近身（{g.Name} 在開槍；受傷紀錄）");
            }
        }

        /// <summary>
        /// M-A5: a latched bot's acting combat on its enemy not retreating for over 1 s (IA11); hit hand to hand by that enemy
        /// while aside and still not defending itself 2 s later with nowhere to go (IA12); an Offensive combat on the enemy
        /// while the casualty rule has the bot in retreat, whoever wrote it (IA10, sampled: review fix 1, the old check read
        /// back its own write); a latch that turned to self-defence within 2 s without being grabbed or shooting back (the 12-10
        /// row; review fix 2: the rule itself allows 2 s); M-A5n: how long a latched bot was hit while nobody of ours fired at the enemy.
        /// </summary>
        private static void WatchLatches(double now, double since)
        {
            var latches = CloseCombat.Latches().ToList();
            Audit.Watched(CoordMechanism, "M-A5 退開", latches.Count);
            var live = new HashSet<(Character, Character)>();
            foreach (var (n, e, from, self, selfSince, selfWhy) in latches)
            {
                if (n.IsIncapacitated) { continue; }
                if (Casualty.Retreating(n) && CombatRoles.CurrentCombats(n).Any(o => o.Enemy == e && o.Mode == AIObjectiveCombat.CombatMode.Offensive))
                {
                    Audit.Note("協同", CoordMechanism, $"A5c|{n.ID}|{e.ID}", $"蓋掉傷兵撤退：{n.Name} 撤退中，對 {e.DisplayName} 卻是進攻");
                }
                if (self && selfWhy != "被抓住" && selfWhy != CloseCombat.ShootBackWhy && selfSince - from < 2.0 && now - selfSince < 1.5)
                {
                    Audit.Note("協同", CoordMechanism, $"A5f|{n.ID}|{e.ID}", $"退開 {selfSince - from:0.#} 秒就轉自衛：{n.Name} 對 {e.DisplayName}（{selfWhy}）");
                }
                // A bot that is down doesn't act on its objectives: nothing to retreat (review fix: no false 退開失效).
                if (self) { continue; }
                live.Add((n, e));
                WatchUnanswered(n, e, now);
                bool fighting = CombatRoles.CurrentCombats(n).Any(o => o.Enemy == e && o.Mode != AIObjectiveCombat.CombatMode.Retreat);
                if (!fighting) { unretreated.Remove((n, e)); }
                else
                {
                    if (!unretreated.TryGetValue((n, e), out double t)) { unretreated[(n, e)] = t = now; }
                    if (now - t > 1.0) { Audit.Note("協同", CoordMechanism, $"A5r|{n.ID}|{e.ID}", $"退開失效：{n.Name} 對 {e.DisplayName} 還在打（不是撤退）"); }
                }
                // Review fix 1: only a blow by hand with nowhere to retreat calls for self-defence; a shot from afar doesn't.
                double at = InjuryLog.LastHitFrom(n, e, out bool melee);
                bool stuck = !CombatRoles.CurrentCombats(n).Any(o => o.Enemy == e && o.retreatTarget != null && o.retreatTarget != n.CurrentHull);
                if (at >= from + 2.0 && melee && stuck && now - at > 2.0 && now - at < 4.0)
                {
                    Audit.Note("協同", CoordMechanism, $"A5h|{n.ID}|{e.ID}", $"退開中被打：{n.Name} 被 {e.DisplayName} 近身打了 {now - at:0} 秒、無處可退，還沒自衛");
                }
            }
            foreach (var gone in unretreated.Keys.Where(k => !live.Contains(k)).ToList()) { unretreated.Remove(gone); }
            foreach (var gone in unanswered.Keys.Where(k => !live.Contains(k)).ToList())
            {
                Audit.Sample(CoordMechanism, "退開中挨打沒人開火（秒）", now - unanswered[gone]);
                unanswered.Remove(gone);
            }
        }

        /// <summary>
        /// M-A5n (review fix 2, the 12-10 shape: the assistant knifed in the back while the guard was held by him): a latched
        /// bot hit by its enemy in the last 2 s while no bot of ours fired at the enemy in that time; sampled when it ends,
        /// noted past 4 s.
        /// </summary>
        private static void WatchUnanswered(Character n, Character e, double now)
        {
            bool hit = now - InjuryLog.LastHitFrom(n, e) <= 2.0;
            bool fired = hit && CloseCombat.ShotsSince(now - 2.0).Any(s => s.Enemy == e);
            if (!hit || fired)
            {
                if (unanswered.TryGetValue((n, e), out double from))
                {
                    Audit.Sample(CoordMechanism, "退開中挨打沒人開火（秒）", now - from);
                    unanswered.Remove((n, e));
                }
                return;
            }
            if (!unanswered.TryGetValue((n, e), out double since)) { unanswered[(n, e)] = since = now; }
            if (now - since > 4.0) { Audit.Note("協同", CoordMechanism, $"A5n|{n.ID}|{e.ID}", $"退開中挨打沒人開火：{n.Name} 被 {e.DisplayName} 打了 {now - since:0} 秒，沒有人對它開火"); }
        }
    }
}
