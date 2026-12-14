using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 近身協同's outcome monitors (2.21.3, M-A1..M-A6), once a second: what the coordination's enforcers let through,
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

        /// <summary>Round start: forgets the monitors' memory (not the injury log's hook).</summary>
        private static void ResetCloseCombat()
        {
            coordLast = double.NegativeInfinity;
            friendlyHits.Clear();
            stuck.Clear();
            piled.Clear();
            unretreated.Clear();
            tooClose.Clear();
        }

        /// <summary>The injury log's friendly hit, in its own frame: the victim's distance to what the shooter fights now (M-A1's twin).</summary>
        private static void OnFriendlyHit(Character shooter, Character victim, string weapon)
        {
            if (shooter == null || victim == null || friendlyHits.Count >= 64) { return; }
            var enemy = CombatRoles.CurrentCombats(shooter).Select(o => o.Enemy).FirstOrDefault();
            float d = enemy == null ? float.PositiveInfinity : Vector2.Distance(victim.WorldPosition, enemy.WorldPosition);
            friendlyHits.Add((shooter, victim, enemy, d));
        }

        /// <summary>The monitors M-A1..M-A6 (registered by the integrator in Outcomes.Tick: Guard("近身協同", ...)).</summary>
        internal static void WatchCloseCombat(double now)
        {
            // A new round: forget the last one's (also called from Reset once the integrator wires it).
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

        /// <summary>M-A2 (IA2): a non-fighter's swing at an armed boarder someone else shot at; twin: the injury log's melee hits by a non-fighter in that state.</summary>
        private static void WatchNonFighterMelee(double since)
        {
            var leaks = CloseCombat.MeleeLeaksSince(since).ToList();
            var hits = InjuryLog.CrewHitsSince(since).Where(h => h.Melee).ToList();
            Audit.Watched(CoordMechanism, "M-A2 近戰命中", hits.Count);
            foreach (var l in leaks)
            {
                Audit.Note("協同", CoordMechanism, $"A2|{l.Bot.ID}|{l.Enemy.ID}", $"{l.Bot.Name} 跟有武器的 {l.Enemy.DisplayName} 近身（{CombatRoles.EngagerBesides(l.Enemy, l.Bot)?.Name ?? "有人"} 在開槍）");
            }
            if (!Fixes.StandAside.On) { return; }
            foreach (var h in hits)
            {
                if (!Config.IsManagedBot(h.By) || !CombatRoles.IsNonFighter(h.By) || !CombatRoles.ArmedHostile(h.Victim)) { continue; }
                if (CloseCombat.InSelfDefence(h.By, h.Victim) || EnemyAIController.IsLatchedTo(h.Victim, h.By)) { continue; }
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
                Audit.Note("僵持", CoordMechanism, $"A3|{e.ID}", $"{e.DisplayName}：{mate.Name} 纏鬥、{shooter.Name} 停火 20 秒（最後動作：{acted}）");
            }
        }

        /// <summary>M-A4: two bots firing at one target within 2 s from bearings over 150° apart; two held shooters within 120 px for 10 s; a flank under an order.</summary>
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
            var heldNow = Character.CharacterList.Where(c => Config.IsManagedBot(c) && CloseCombat.HeldRecently(c, now, 1.0, out _, out _, out _)).ToList();
            var seen = new HashSet<(Character, Character)>();
            foreach (var a in heldNow)
            {
                foreach (var b in heldNow)
                {
                    if (a.ID >= b.ID || Vector2.DistanceSquared(a.WorldPosition, b.WorldPosition) > 120f * 120f) { continue; }
                    seen.Add((a, b));
                    if (!piled.TryGetValue((a, b), out double from)) { piled[(a, b)] = from = now; }
                    if (now - from > 10.0 && Fixes.Flank.On)
                    {
                        Audit.Note("擠在門口", CoordMechanism, $"A4p|{a.ID}|{b.ID}", $"{a.Name} 和 {b.Name} 停火擠在一起超過 10 秒（{Storage.HullName(a.CurrentHull)}）");
                    }
                }
            }
            foreach (var gone in piled.Keys.Where(k => !seen.Contains(k)).ToList()) { piled.Remove(gone); }
            foreach (var st in CloseCombat.Stances().Where(st => st.Stance == CloseCombat.Stance.Flank && CloseCombat.Ordered(st.Shooter)))
            {
                Audit.Note("協同", CoordMechanism, $"A4o|{st.Shooter.ID}", $"{st.Shooter.Name} 有命令還在繞路打 {st.Enemy.DisplayName}");
            }
        }

        /// <summary>
        /// M-A5: a latched bot's acting combat on its enemy not retreating for over 1 s (IA11); hit by that enemy while aside
        /// and not defending itself 2 s later (IA12); an Offensive written over the casualty rule's retreat (IA10).
        /// </summary>
        private static void WatchLatches(double now, double since)
        {
            var latches = CloseCombat.Latches().ToList();
            Audit.Watched(CoordMechanism, "M-A5 退開", latches.Count);
            var live = new HashSet<(Character, Character)>();
            foreach (var (n, e, from, self) in latches)
            {
                // A bot that is down doesn't act on its objectives: nothing to retreat (review fix: no false 退開失效).
                if (self || n.IsIncapacitated) { continue; }
                live.Add((n, e));
                bool fighting = CombatRoles.CurrentCombats(n).Any(o => o.Enemy == e && o.Mode != AIObjectiveCombat.CombatMode.Retreat);
                if (!fighting) { unretreated.Remove((n, e)); }
                else
                {
                    if (!unretreated.TryGetValue((n, e), out double t)) { unretreated[(n, e)] = t = now; }
                    if (now - t > 1.0) { Audit.Note("協同", CoordMechanism, $"A5r|{n.ID}|{e.ID}", $"退開失效：{n.Name} 對 {e.DisplayName} 還在打（不是撤退）"); }
                }
                double at = InjuryLog.LastHitFrom(n, e);
                if (at >= from && now - at > 2.0 && now - at < 4.0)
                {
                    Audit.Note("協同", CoordMechanism, $"A5h|{n.ID}|{e.ID}", $"退開中被打：{n.Name} 被 {e.DisplayName} 打了 {now - at:0} 秒還沒自衛");
                }
            }
            foreach (var gone in unretreated.Keys.Where(k => !live.Contains(k)).ToList()) { unretreated.Remove(gone); }
            foreach (var w in CloseCombat.ModeWritesSince(since).Where(w => w.Mode == AIObjectiveCombat.CombatMode.Offensive && w.Wounded))
            {
                Audit.Note("協同", CoordMechanism, $"A5c|{w.Bot.ID}", $"蓋掉傷兵撤退：{w.Bot.Name} 被改成進攻 {w.Enemy.DisplayName}");
            }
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
