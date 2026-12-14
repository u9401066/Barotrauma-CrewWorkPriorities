using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 近身協同's outcome monitors (2.21.3, M-A1..M-A6, M-A3r), once a second: what the coordination's enforcers let through,
    /// each counter with an outcome twin that doesn't go through the enforcer (the injury log's hits, the bearings of the
    /// rounds that left, the distances, the fight's own objectives). Read-only; every line names the mechanism (近身協同).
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
        /// <summary>M-A3: per enemy, since when a tangle has held a shooter (and who).</summary>
        private static readonly Dictionary<Character, (double Since, Character Shooter, Character Mate)> stuck = new Dictionary<Character, (double, Character, Character)>();
        /// <summary>M-A4: per pair of held shooters, since when they stand together.</summary>
        private static readonly Dictionary<(Character, Character), double> piled = new Dictionary<(Character, Character), double>();
        /// <summary>M-A5 (IA11): per latch, since when a combat on the enemy isn't retreating.</summary>
        private static readonly Dictionary<(Character, Character), double> unretreated = new Dictionary<(Character, Character), double>();
        /// <summary>M-A6: per held shooter, since when it stands closer than the standoff range with room behind.</summary>
        private static readonly Dictionary<Character, double> tooClose = new Dictionary<Character, double>();
        /// <summary>M-A3r: per tangle-held shooter, since when another intruder inside has nobody on it.</summary>
        private static readonly Dictionary<Character, double> idleOther = new Dictionary<Character, double>();
        /// <summary>M-A5n (review fix 2): per latch, since when its bot is being hit by the enemy while nobody of ours fires at it.</summary>
        private static readonly Dictionary<(Character, Character), double> unanswered = new Dictionary<(Character, Character), double>();
        /// <summary>M-A5t (review fix 2): the intruders some bot's fight loop had among its reported targets last second.</summary>
        private static readonly HashSet<Character> reportedLast = new HashSet<Character>();

        /// <summary>Round start: forgets the monitors' memory (not the injury log's hook).</summary>
        private static void ResetCloseCombat()
        {
            coordLast = double.NegativeInfinity;
            friendlyHits.Clear();
            stuck.Clear();
            piled.Clear();
            unretreated.Clear();
            tooClose.Clear();
            idleOther.Clear();
            unanswered.Clear();
            reportedLast.Clear();
        }

        /// <summary>The injury log's friendly hit, in its own frame: the victim's distance to what the shooter fights now (M-A1's twin).</summary>
        private static void OnFriendlyHit(Character shooter, Character victim, string weapon)
        {
            if (shooter == null || victim == null || friendlyHits.Count >= 64) { return; }
            var enemy = CombatRoles.CurrentCombats(shooter).Select(o => o.Enemy).FirstOrDefault();
            float d = enemy == null ? float.PositiveInfinity : Vector2.Distance(victim.WorldPosition, enemy.WorldPosition);
            friendlyHits.Add((shooter, victim, enemy, d));
        }

        /// <summary>The monitors M-A1..M-A6 (Outcomes.Tick: Guard("近身協同", ...)).</summary>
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
            WatchStalemates(now);
            WatchCrossFire(now, since);
            WatchLatches(now, since);
            WatchAssists(now);
            WatchIdleIntruders(now);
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

        /// <summary>
        /// M-A3r (review fix 1): a shooter held by a tangle while another intruder inside has nobody shooting at it and nobody
        /// wrapped up with it, for over 10 s (RETARGET's tangle entry should have sent it there).
        /// </summary>
        private static void WatchIdleIntruders(double now)
        {
            var enemies = CombatRoles.FoughtEnemies();
            var live = new HashSet<Character>();
            foreach (var s in Character.CharacterList)
            {
                if (!Config.IsManagedBot(s) || !CloseCombat.HeldRecently(s, now, 1.0, out var e, out var kind, out _) || kind != CloseCombat.HoldKind.Tangled) { continue; }
                var other = enemies.FirstOrDefault(o => o != e && CombatRoles.Engagers(o).Count == 0 && CombatRoles.Tangle(o, null).Count == 0);
                if (other == null) { continue; }
                live.Add(s);
                if (!idleOther.TryGetValue(s, out double from)) { idleOther[s] = from = now; }
                if (now - from > 10.0 && Fixes.Retarget.On)
                {
                    Audit.Note("僵持", CoordMechanism, $"A3r|{s.ID}|{other.ID}", $"{s.Name} 被 {e.DisplayName} 的纏鬥擋住，{other.DisplayName} 沒人打已 {now - from:0} 秒");
                }
            }
            foreach (var gone in idleOther.Keys.Where(k => !live.Contains(k)).ToList()) { idleOther.Remove(gone); }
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

        /// <summary>M-A3: a tangle holding a shooter 20 s, whatever rule acted; M-A3b: more melee fighters on one enemy than the slots + 1.</summary>
        private static void WatchStalemates(double now)
        {
            var enemies = CombatRoles.FoughtEnemies();
            Audit.Watched(CoordMechanism, "M-A3 纏鬥", enemies.Count);
            foreach (var e in enemies)
            {
                int fighters = CloseCombat.MeleeFighters(e, now);
                if (fighters > CloseCombat.Settings.MeleeSlots + 1 && CloseCombat.Settings.MeleeSlots > 0)
                {
                    Audit.Note("協同", CoordMechanism, $"A3b|{e.ID}", $"近身人數超過：{e.DisplayName} {fighters} 人（上限 {CloseCombat.Settings.MeleeSlots} + 1 個幫手）");
                }
                var mate = CombatRoles.Tangle(e, null).FirstOrDefault();
                var shooter = mate == null ? null : Character.CharacterList.FirstOrDefault(s => s != mate && CloseCombat.HeldRecently(s, now, 1.0, out var on, out var kind, out _) && on == e && kind == CloseCombat.HoldKind.Tangled);
                if (shooter == null)
                {
                    if (stuck.TryGetValue(e, out var ended)) { Audit.Sample(CoordMechanism, "僵持秒數", now - ended.Since); }
                    stuck.Remove(e);
                    continue;
                }
                if (!stuck.TryGetValue(e, out var s)) { stuck[e] = s = (now, shooter, mate); }
                if (now - s.Since < 20.0) { continue; }
                var last = CloseCombat.LastRuleOf(shooter);
                string acted = last == null ? "沒有" : CloseCombat.WordOf(last.Value.Rule);
                // Scenario gaps (row 29): a grabbed crewmate is told apart (shooters skip the ask; assist or standoff should act).
                string grabbed = EnemyAIController.IsLatchedTo(e, mate) ? "，被抓住" : "";
                Audit.Note("僵持", CoordMechanism, $"A3|{e.ID}", $"{e.DisplayName}：{mate.Name} 纏鬥{grabbed}、{shooter.Name} 停火 20 秒（最後動作：{acted}）");
            }
        }

        /// <summary>M-A4: two bots firing at one target within 2 s from bearings over 150° apart; two held shooters within 120 px for 10 s; a flank or a retarget under an order.</summary>
        private static void WatchCrossFire(double now, double since)
        {
            var recent = CloseCombat.ShotsSince(now - 2.0).ToList();
            Audit.Watched(CoordMechanism, "M-A4 方位", recent.Count);
            foreach (var group in recent.GroupBy(s => s.Enemy))
            {
                var e = group.Key;
                if (e == null || e.Removed) { continue; }
                var firsts = group.GroupBy(s => s.Shooter).Select(g => g.Last()).ToList();
                for (int i = 0; i < firsts.Count; i++)
                {
                    for (int j = i + 1; j < firsts.Count; j++)
                    {
                        float angle = CloseCombat.Bearing(firsts[i].From - e.WorldPosition, firsts[j].From - e.WorldPosition);
                        Audit.Sample(CoordMechanism, "射手方位差（度）", angle);
                        if (angle <= 150f) { continue; }
                        Audit.Note("交叉火線", CoordMechanism, $"A4|{firsts[i].Shooter.ID}|{firsts[j].Shooter.ID}|{e.ID}",
                            $"{firsts[i].Shooter.Name} 和 {firsts[j].Shooter.Name} 從兩側打 {e.DisplayName}（{angle:0}°）");
                    }
                }
            }
            // Pairs: a held shooter with another held one, or (review fix 1) with one that fired at the same target lately
            // (the usual doorway: one firing, one held behind it).
            var heldNow = new Dictionary<Character, Character>();
            // Review fix 2: a firing partner counts only for a cone hold (PileUp's own rule: a cap or tangle hold isn't sent round for it).
            var coneHeld = new HashSet<Character>();
            foreach (var c in Character.CharacterList)
            {
                if (Config.IsManagedBot(c) && CloseCombat.HeldRecently(c, now, 1.0, out var on, out var kind, out _))
                {
                    heldNow[c] = on;
                    if (kind == CloseCombat.HoldKind.Cone) { coneHeld.Add(c); }
                }
            }
            var firing = recent.Where(r => !r.Shooter.Removed).GroupBy(r => r.Shooter).ToDictionary(g => g.Key, g => g.Last().Enemy);
            var seen = new HashSet<(Character, Character)>();
            foreach (var (a, ea) in heldNow)
            {
                foreach (var b in heldNow.Keys.Concat(firing.Keys).Distinct())
                {
                    var eb = heldNow.TryGetValue(b, out var hb) ? hb : firing[b];
                    if (a == b || eb != ea || (heldNow.ContainsKey(b) && a.ID >= b.ID) || Vector2.DistanceSquared(a.WorldPosition, b.WorldPosition) > 120f * 120f) { continue; }
                    if (!heldNow.ContainsKey(b) && !coneHeld.Contains(a)) { continue; }
                    seen.Add((a, b));
                    if (!piled.TryGetValue((a, b), out double from)) { piled[(a, b)] = from = now; }
                    if (now - from > 10.0 && Fixes.Flank.On)
                    {
                        Audit.Note("擠在門口", CoordMechanism, $"A4p|{a.ID}|{b.ID}", $"{a.Name} 停火，跟{(heldNow.ContainsKey(b) ? "也停火的" : "在開槍的")} {b.Name} 擠在一起超過 10 秒（{Storage.HullName(a.CurrentHull)}）");
                    }
                }
            }
            foreach (var gone in piled.Keys.Where(k => !seen.Contains(k)).ToList()) { piled.Remove(gone); }
            foreach (var st in CloseCombat.Stances().Where(st => st.Stance == CloseCombat.Stance.Flank && CloseCombat.Ordered(st.Shooter)))
            {
                Audit.Note("協同", CoordMechanism, $"A4o|{st.Shooter.ID}", $"{st.Shooter.Name} 有命令還在繞路打 {st.Enemy.DisplayName}");
            }
            // Scenario gaps (row 21): a retarget under a player order (the order decides the target, V7).
            foreach (var rt in CloseCombat.Retargets().Where(rt => CloseCombat.Ordered(rt.Shooter)))
            {
                Audit.Note("協同", CoordMechanism, $"A4r|{rt.Shooter.ID}", $"{rt.Shooter.Name} 有命令還在轉目標（{rt.Enemy?.DisplayName} → {rt.Other?.DisplayName}）");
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

        /// <summary>M-A6: an assist of 6 s without a swing; a held shooter (no assist) closer than the standoff range − 50 px for 3 s with room behind.</summary>
        private static void WatchAssists(double now)
        {
            var stances = CloseCombat.Stances().ToList();
            Audit.Watched(CoordMechanism, "M-A6 停火位置", stances.Count);
            foreach (var st in stances.Where(st => st.Stance == CloseCombat.Stance.Assist && now - st.Since >= 6.0 && st.Swings == 0))
            {
                Audit.Note("協同", CoordMechanism, $"A6a|{st.Shooter.ID}|{st.Enemy.ID}", $"換近戰沒揮到：{st.Shooter.Name} 對 {st.Enemy.DisplayName} {now - st.Since:0} 秒 0 揮（被擋 {st.Refused} 次）");
            }
            var close = new HashSet<Character>();
            float limit = Fixes.StandoffRange.Value - 50f;
            foreach (var s in Character.CharacterList)
            {
                if (!Config.IsManagedBot(s) || !CloseCombat.HeldRecently(s, now, 1.0, out var e, out var kind, out _) || kind != CloseCombat.HoldKind.Tangled) { continue; }
                if (CloseCombat.StanceOf(s, e) == CloseCombat.Stance.Assist) { continue; }
                float d = Vector2.Distance(s.WorldPosition, e.WorldPosition);
                Audit.Sample(CoordMechanism, "纏鬥停火距離（公尺）", d / 100f);
                if (d >= limit || !CloseCombat.RoomToBackOff(s, e) || !(Fixes.Standoff.On || Fixes.BackOff.On)) { continue; }
                close.Add(s);
                if (!tooClose.TryGetValue(s, out double from)) { tooClose[s] = from = now; }
                if (now - from > 3.0) { Audit.Note("協同", CoordMechanism, $"A6c|{s.ID}|{e.ID}", $"停火還往前擠：{s.Name} 離 {e.DisplayName} {d / 100f:0.#} 公尺（守距 {Fixes.StandoffRange.Value / 100f:0.#}）"); }
            }
            foreach (var gone in tooClose.Keys.Where(k => !close.Contains(k)).ToList()) { tooClose.Remove(gone); }
        }
    }
}
