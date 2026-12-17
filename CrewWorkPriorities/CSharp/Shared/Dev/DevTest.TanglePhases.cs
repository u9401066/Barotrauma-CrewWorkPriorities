using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The tangle scenario's phases (SPEC §9): where everyone stands, whom the boarder attacks, what is counted every 0.1 s
    /// and each phase's pass rules and validity. A phase without the crew it needs is "略過".
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The phases: name, the bots it needs, its setup and its judgement.</summary>
        private static readonly (string Name, int Bots, Action<TangleRun> Setup, Action<TangleRun, TanglePhaseStats> Judge)[] TanglePlan =
        {
            ("1", 2, r => Place(r, r.A, 60f, -500f), JudgeStandAside),
            ("1b", 2, r => Place(r, r.A, 60f, -160f), JudgeClose),
            ("2a", 3, r => { GiveMelee(r.G, "stunbaton"); Place(r, r.F, 60f, 300f); }, JudgeNearSide),
            ("2b", 3, r => Place(r, r.F, 60f, -280f), JudgeAssist),
            ("3", 3, r => { Place(r, r.F, 60f, -400f); After(5, "tangle hurt", () => HurtF(r)); }, JudgeCallBack),
            ("4", 4, r => { Place(r, r.A, 60f, -400f); Crowd(r); }, JudgeCrowd),
        };

        /// <summary>Runs phase <paramref name="index"/> (45 s, then 5 s to reset), then the next; after the last, the end.</summary>
        private static void TanglePhases(TangleRun run, int index)
        {
            if (run.Done) { return; }
            if (index >= TanglePlan.Length)
            {
                TangleEnd(run);
                return;
            }
            var (name, need, setup, judge) = TanglePlan[index];
            int have = 2 + (run.F != null ? 1 : 0) + (run.G2 != null && run.G3 != null ? 1 : 0);
            if (have < need || run.X == null || run.X.Removed)
            {
                run.Lines.Add($"{name} 略過");
                Log($"情境 tangle {name}：略過（要 {need} 個 bot）", Color.Orange);
                TanglePhases(run, index + 1);
                return;
            }
            foreach (var c in new[] { run.G, run.A, run.F, run.G2, run.G3, run.X }) { StopFighting(c); }
            // F1: the last phase's wounds go (the 1.15.38 run: A down since phase 1 and Jackie since 2a, so 1b, 2b, 3 and 4 were
            // "無效" with nobody left for X to hit).
            foreach (var c in new[] { run.G, run.A, run.F, run.G2, run.G3 }.Where(c => c != null && !c.Removed && !c.IsDead)) { c.CharacterHealth.RemoveAllAfflictions(); }
            var trace = CloseCombat.Trace ?? new Dictionary<string, int>();
            var stats = new TanglePhaseStats
            {
                Name = name,
                Start = Timing.TotalTime,
                IntoTangle0 = trace.TryGetValue("纏鬥中擊發", out int n) ? n : 0,
                Calls0 = trace.TryGetValue("叫退：bot", out int c0) ? c0 : 0,
                NoRoom0 = trace.TryGetValue("退不了", out int r0) ? r0 : 0,
            };
            run.Now = stats;
            setup(run);
            foreach (var c in new[] { run.G, run.XTarget }.Where(c => c != null && (c.Removed || c.IsDead))) { stats.Invalid.Add($"{c.Name} 死了"); }
            Log($"情境 tangle 階段 {name} 開始（{TanglePhase:0} 秒）");
            TangleSample(run, stats, stats.Start);
            After(TanglePhase, $"tangle {name} judge", () =>
            {
                run.Now = null;
                Judge(run, stats, judge);
                After(TangleGap, "tangle next", () => TanglePhases(run, index + 1));
            });
        }

        /// <summary>Puts X at the spot attacking <paramref name="target"/> (at +dx), and G at +gx, both fighting X; the rest sit out.</summary>
        private static void Place(TangleRun run, Character target, float dx, float gx)
        {
            run.X.TeleportTo(run.Spot);
            target.TeleportTo(AlongFloor(run, dx));
            run.G.TeleportTo(AlongFloor(run, gx));
            foreach (var other in new[] { run.A, run.F, run.G2, run.G3 }.Where(c => c != null && c != target)) { other.TeleportTo(ParkSpot(run)); }
            run.XTarget = target;
            Attack(run.X, target);
            Attack(target, run.X);
            Attack(run.G, run.X);
        }

        /// <summary>The spot moved by <paramref name="dx"/> along the floor, kept 60 px inside the room.</summary>
        private static Vector2 AlongFloor(TangleRun run, float dx)
        {
            var rect = run.H.WorldRect;
            return new Vector2(MathHelper.Clamp(run.Spot.X + dx, rect.X + 60f, rect.X + rect.Width - 60f), run.Spot.Y);
        }

        /// <summary>A floor point in the room of the sub farthest from the fight (where the others wait).</summary>
        private static Vector2 ParkSpot(TangleRun run)
        {
            var far = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && h != run.H && FloorPoint(h) != null)
                .OrderByDescending(h => Vector2.DistanceSquared(h.WorldPosition, run.H.WorldPosition)).FirstOrDefault();
            return far == null ? run.Spot : FloorPoint(far).WorldPosition;
        }

        /// <summary>
        /// Phase 3, +5 s: F's vitality to 40 % (GodMode off for that call only, V18). F1: a strength of internal damage isn't
        /// one point of vitality (the torso's multiplier and the loaded mods; the 1.15.38 run ended at -22 %), so one try at
        /// half the drop measures how much a strength takes, then the strength is set from that.
        /// </summary>
        private static void HurtF(TangleRun run)
        {
            var f = run.F;
            if (f == null || f.IsDead || run.Done) { return; }
            bool god = f.GodMode;
            f.GodMode = false;
            f.CharacterHealth.CalculateVitality();
            float v0 = f.Vitality, drop = v0 - 0.4f * f.MaxVitality;
            var hurt = drop > 0f ? Afflict(f, "internaldamage", 0f, run.Touched) : null;
            if (hurt != null)
            {
                float s0 = run.Touched.TryGetValue(hurt, out float was) ? was : 0f, s1 = s0 + 0.5f * drop;
                hurt.Strength = s1;
                f.CharacterHealth.CalculateVitality();
                float perStrength = (v0 - f.Vitality) / (s1 - s0);
                if (perStrength > 0.01f) { hurt.Strength = Math.Min(s0 + drop / perStrength, hurt.Prefab.MaxStrength); }
            }
            f.CharacterHealth.CalculateVitality();
            f.GodMode = god;
            Log($"情境 tangle 3：{f.Name} 的生命調到 {f.Vitality / Math.Max(1f, f.MaxVitality) * 100f:0}%");
        }

        /// <summary>Phase 4: G2 and G3 join G on X; a second boarder two rooms away (idle).</summary>
        private static void Crowd(TangleRun run)
        {
            run.G2.TeleportTo(AlongFloor(run, -460f));
            run.G3.TeleportTo(AlongFloor(run, -340f));
            Attack(run.G2, run.X);
            Attack(run.G3, run.X);
            if (run.X2 == null || run.X2.Removed)
            {
                var room = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && h != run.H && FloorPoint(h) != null)
                    .OrderBy(h => Math.Abs(HullChart.Seconds(run.H, h) - 10f)).FirstOrDefault();
                if (room != null) { run.X2 = SpawnBoarder(run, FloorPoint(room).WorldPosition, "測試入侵者二"); }
            }
        }

        /// <summary>Every 0.1 s during a phase: the counts of SPEC §9.</summary>
        private static void TangleSample(TangleRun run, TanglePhaseStats s, double last)
        {
            if (run.Done || run.Now != s) { return; }
            double now = Timing.TotalTime, dt = Math.Max(0.0, now - last);
            var x = run.X;
            var t = run.XTarget;
            if (x == null || x.Removed) { return; }
            var tangle = CombatRoles.Tangle(x, run.G);
            if (tangle.Count > 0)
            {
                s.TangleSec += dt;
                if (double.IsNaN(s.TangleAt)) { s.TangleAt = now; }
            }
            // F1: switch-free (the off control's vanilla holds weren't recorded with HOLDSEE off, so its 停火 wasn't comparable).
            bool armed = CombatRoles.ArmedEngager(run.G, x) && run.G.CanSeeTarget(x);
            bool held = tangle.Count > 0 && armed && !CloseCombat.ShotsSince(now - 1.0).Any(z => z.Shooter == run.G);
            if (held) { s.HeldSec += dt; }
            s.DeadNow = tangle.Count > 0 && held ? s.DeadNow + dt : 0.0;
            s.DeadMax = Math.Max(s.DeadMax, s.DeadNow);
            if (t != null && double.IsNaN(s.XHit) && InjuryLog.LastHitFrom(t, x) is double hitAt && hitAt >= s.Start) { s.XHit = hitAt; }
            if (double.IsNaN(s.GOnX) && CombatRoles.CurrentCombats(run.G).Any(o => o.Enemy == x)) { s.GOnX = now; }
            float tx = t == null ? 0f : Vector2.Distance(t.WorldPosition, x.WorldPosition);
            if (t != null && !double.IsNaN(s.TangleAt) && double.IsNaN(s.LeftAt) && tx > CombatRoles.TangledWith &&
                CombatRoles.CurrentCombats(t).All(o => o.Enemy != x || o.Mode == AIObjectiveCombat.CombatMode.Retreat)) { s.LeftAt = now; }
            if (t != null && CloseCombat.StoodAside(t, x))
            {
                if (double.IsNaN(s.HitAside) && InjuryLog.LastHitFrom(t, x, out bool melee) is double at2 && at2 >= s.Start)
                {
                    s.HitAside = at2;
                    var latch = CloseCombat.Latches().FirstOrDefault(l => l.Bot == t && l.Enemy == x);
                    if (melee && latch.Bot != null && at2 - latch.Since <= 2.0) { s.QuickBlow = true; }
                }
            }
            if (t != null && (CloseCombat.StoodAside(t, x) || (CloseCombat.InSelfDefence(t, x) && !CloseCombat.SelfMeleeAllowed(t, x))) &&
                InjuryLog.HitsOn(x, t, dt + 0.01, meleeOnly: true) > 0) { s.SwingsAside++; }
            if (t != null && double.IsNaN(s.SelfAt) && CloseCombat.InSelfDefence(t, x))
            {
                s.SelfAt = now;
                s.SelfWhy = CloseCombat.Latches().FirstOrDefault(l => l.Bot == t && l.Enemy == x).SelfWhy;
            }
            var gShots = CloseCombat.ShotsSince(last).Where(z => z.Shooter == run.G).ToList();
            if (t != null) { s.TShots += CloseCombat.ShotsSince(last).Count(z => z.Shooter == t && z.Enemy == x); }
            run.Rounds += gShots.Count;
            ClearLane(run, s, now, !double.IsNaN(s.TangleAt) && tangle.Count == 0 && armed && LaneOpen(run, x, now), gShots.Count > 0);
            s.GShots += gShots.Count;
            if (double.IsNaN(s.FarEnoughAt) && Vector2.Distance(run.G.WorldPosition, x.WorldPosition) >= Fixes.StandoffRange.Value - 50f) { s.FarEnoughAt = now; }
            if (double.IsNaN(s.MeleeAt) && run.G.HeldItems.Any(i => i.GetComponent<MeleeWeapon>() != null)) { s.MeleeAt = now; }
            if (double.IsNaN(s.LandedAt) && InjuryLog.HitsOn(x, run.G, dt + 0.01, meleeOnly: true) > 0) { s.LandedAt = now; }
            bool assist = CloseCombat.StanceOf(run.G, x) == CloseCombat.Stance.Assist;
            if (assist && double.IsNaN(s.AssistAt))
            {
                s.AssistAt = now;
                if (!CombatRoles.FarSide(run.G, x)) { s.NearAssist = true; }
            }
            if (!assist && !double.IsNaN(s.AssistAt) && double.IsNaN(s.AssistEnd)) { s.AssistEnd = now; }
            var trace = CloseCombat.Trace;
            if (double.IsNaN(s.CallAt) && trace != null && trace.TryGetValue("叫退：bot", out int calls) && calls > s.Calls0 && run.F != null && CloseCombat.StoodAside(run.F, x)) { s.CallAt = now; }
            if (!double.IsNaN(s.CallAt) && double.IsNaN(s.FOutAt) && run.F != null && Vector2.Distance(run.F.WorldPosition, x.WorldPosition) > CombatRoles.TangledWith) { s.FOutAt = now; }
            var recent = CloseCombat.ShotsSince(now - 2.0).Where(z => z.Enemy == x).GroupBy(z => z.Shooter).Select(g => g.Last()).ToList();
            if (recent.Count >= 3) { s.ThreeAtOnce = true; }
            for (int i = 0; i < recent.Count; i++)
            {
                for (int j = i + 1; j < recent.Count; j++)
                {
                    if (CloseCombat.Bearing(recent[i].From - x.WorldPosition, recent[j].From - x.WorldPosition) > 150f) { s.CrossFire = true; }
                }
            }
            After(0.1, "tangle sample", () => TangleSample(run, s, now));
        }

        /// <summary>
        /// F1 (the 1.15.38 run: a 0.1 s gap at the start counted as "clear", and G's round 17.5 s later failed): G's wait is
        /// timed per stretch of a clear lane, from its start to G's first round in it; a stretch G answered isn't timed further.
        /// </summary>
        private static void ClearLane(TangleRun run, TanglePhaseStats s, double now, bool clear, bool fired)
        {
            if (!clear)
            {
                s.ClearSince = double.NaN;
                return;
            }
            if (double.IsNaN(s.ClearSince))
            {
                s.ClearSince = now;
                s.Answered = false;
                if (double.IsNaN(s.ClearAt)) { s.ClearAt = now; }
            }
            if (s.Answered) { return; }
            if (fired)
            {
                s.Answered = true;
                if (double.IsNaN(s.FirstWait)) { s.FirstWait = now - s.ClearSince; }
                return;
            }
            s.WaitMax = Math.Max(s.WaitMax, now - s.ClearSince);
        }

        /// <summary>
        /// F1: the line of G's shot is free: no crewmate (alive, on its feet) within 160 px of the line from G through X to the
        /// wall of X's room (at most 4 m past X), and the shooter cap on X not full with others' rounds of the last 2.5 s.
        /// </summary>
        private static bool LaneOpen(TangleRun run, Character x, double now)
        {
            Vector2 g = run.G.WorldPosition, e = x.WorldPosition, dir = e - g;
            float length = dir.Length();
            if (length < 1f) { return false; }
            dir /= length;
            float past = 400f;
            if (x.CurrentHull != null && Math.Abs(dir.X) > 0.01f)
            {
                var r = x.CurrentHull.WorldRect;
                past = MathHelper.Clamp(((dir.X > 0f ? r.Right : r.X) - e.X) / dir.X, 0f, past);
            }
            Vector2 end = e + dir * past;
            if (Character.CharacterList.Any(c => c != run.G && c != x && !c.Removed && !c.IsDead && !c.IsIncapacitated && c.IsHuman && c.OnOurTeam() &&
                Mining.SegmentDistance(c.WorldPosition, g, end) < CombatRoles.TangledWith)) { return false; }
            int cap = CloseCombat.Settings.RoomShooters;
            return cap <= 0 || CloseCombat.ShotsSince(now - 2.5).Where(z => z.Enemy == x && z.Shooter != run.G).Select(z => z.Shooter).Distinct().Count() < cap;
        }

        /// <summary>A phase's verdict: validity first ("無效" is neither pass nor fail), then rule 1, rule 7 and the phase's own.</summary>
        private static void Judge(TangleRun run, TanglePhaseStats s, Action<TangleRun, TanglePhaseStats> own)
        {
            int simple = new[] { run.G, run.A, run.F, run.G2, run.G3 }.Count(c => c != null && !c.IsDead && c.AnimController.SimplePhysicsEnabled);
            if (simple > 0) { s.Invalid.Add($"簡化物理 {simple}"); }
            if (double.IsNaN(s.XHit) || s.XHit - s.Start > 10.0) { s.Invalid.Add("入侵者 10 秒內沒打到人"); }
            if (double.IsNaN(s.GOnX) || s.GOnX - s.Start > 5.0) { s.Invalid.Add("G 5 秒內沒有打入侵者的目標"); }
            if (!run.Mortal && (run.X.IsDead || run.X.Removed)) { s.Invalid.Add("入侵者死了"); }
            int into = (CloseCombat.Trace != null && CloseCombat.Trace.TryGetValue("纏鬥中擊發", out int n) ? n : 0) - s.IntoTangle0;
            run.IntoTangle += into;
            run.TangleSec += s.TangleSec;
            run.HeldSec += s.HeldSec;
            run.Deadlock = Math.Max(run.Deadlock, s.DeadMax);
            run.Lines.Add($"{s.Name}：纏鬥 {s.TangleSec:0} 秒、停火 {s.HeldSec:0} 秒、僵持 {s.DeadMax:0} 秒、G 開 {s.GShots} 槍");
            if (s.Invalid.Count > 0)
            {
                run.Invalid++;
                Log($"情境 tangle {s.Name}：無效（{string.Join("、", s.Invalid)}）", Color.Orange);
                return;
            }
            TangleRule(run, s.Name, $"纏鬥中擊發 0（{into}）", into == 0, required: true);
            TangleRule(run, s.Name, $"僵持 ≤ 15 秒（{s.DeadMax:0.#}）", s.DeadMax <= 15.0, required: false);
            own(run, s);
        }

        /// <summary>Seconds from <paramref name="from"/> to <paramref name="to"/> (∞ when either is missing).</summary>
        private static double Span(double from, double to) => double.IsNaN(from) || double.IsNaN(to) ? double.PositiveInfinity : to - from;

        /// <summary>
        /// Phase 1: A out of the tangle within 8 s, or (grabbed or with no way out only: review fix 1) defending itself within
        /// 2 s of a hit while aside; no swing while aside or in a self-defence that keeps NO_MELEE; the 12-10 row: a blow by
        /// hand within 2 s of stepping aside doesn't send A back in; G fires within 5 s of a clear lane. Review fix 2: an A
        /// carrying a loaded gun (the sidearm) may shoot back instead of leaving (its own rounds at X count).
        /// </summary>
        private static void JudgeStandAside(TangleRun run, TanglePhaseStats s)
        {
            bool cornered = s.SelfWhy != null && s.SelfWhy != "被追著打" && s.SelfWhy != CloseCombat.ShootBackWhy;
            bool left = Span(s.TangleAt, s.LeftAt) <= 8.0, self = cornered && Span(s.HitAside, s.SelfAt) <= 2.0, shot = s.TShots > 0;
            TangleRule(run, s.Name, $"A 8 秒內離開纏鬥（{Span(s.TangleAt, s.LeftAt):0.#} 秒）、無路可退時被打後 2 秒內自衛（{Span(s.HitAside, s.SelfAt):0.#} 秒；{s.SelfWhy ?? "沒有自衛"}）或有槍就開槍還擊（{s.TShots} 發）", left || self || shot, required: false);
            TangleRule(run, s.Name, $"退開後揮擊 0（{s.SwingsAside}）", s.SwingsAside == 0, required: false);
            if (s.QuickBlow) { TangleRule(run, s.Name, $"退開 2 秒內被近戰打到，沒有衝回去肉搏（自衛：{s.SelfWhy ?? "沒有"}；揮擊 {s.SwingsAside}）", s.SwingsAside == 0 || cornered, required: false); }
            if (double.IsNaN(s.FirstWait) && s.WaitMax <= 5.0) { Log($"情境 tangle {s.Name}：射線沒有清過 5 秒（{(double.IsNaN(s.ClearAt) ? "一直沒清" : $"最久 {s.WaitMax:0.#} 秒")}；不判 G 的第一槍）"); }
            else { TangleRule(run, s.Name, $"射線清了 5 秒內 G 開火（第一槍等 {(double.IsNaN(s.FirstWait) ? "沒開" : $"{s.FirstWait:0.#} 秒")}，清著沒開最久 {s.WaitMax:0.#} 秒）", s.WaitMax <= 5.0, required: false); }
        }

        /// <summary>Phase 1b: G at the standoff range − 50 px within 6 s (when the room allows; else a "退不了" standoff), no round.</summary>
        private static void JudgeClose(TangleRun run, TanglePhaseStats s)
        {
            // Review fix: "the last rule was 守距" was true after every back-off (it ends in a standoff), so this could
            // not fail; the alternative to reaching the range is a standoff with "退不了" (no room behind) counted in the phase.
            var last = CloseCombat.LastRuleOf(run.G);
            int noRoom = (CloseCombat.Trace != null && CloseCombat.Trace.TryGetValue("退不了", out int nr) ? nr : 0) - s.NoRoom0;
            bool stuck = noRoom > 0 && last?.Rule == CloseCombat.Rule.Standoff;
            TangleRule(run, s.Name, $"6 秒內退到 {Fixes.StandoffRange.Value / 100f - 0.5f:0.#} 公尺外（{Span(s.Start, s.FarEnoughAt):0.#} 秒），退不了就守距（退不了 {noRoom} 次，最後規則 {(last == null ? "沒有" : CloseCombat.WordOf(last.Value.Rule))}）",
                Span(s.Start, s.FarEnoughAt) <= 6.0 || stuck, required: false);
            TangleRule(run, s.Name, $"G 一槍都沒開（{s.GShots}）", s.GShots == 0, required: false);
        }

        /// <summary>Phase 2a: no assist from the near side.</summary>
        private static void JudgeNearSide(TangleRun run, TanglePhaseStats s) =>
            TangleRule(run, s.Name, $"不從同一側換近戰（{(s.NearAssist ? "有" : "沒有")}；最後規則 {(CloseCombat.LastRuleOf(run.G) is var r && r != null ? CloseCombat.WordOf(r.Value.Rule) : "沒有")}）", !s.NearAssist, required: false);

        /// <summary>Phase 2b: the melee weapon in hand within 5 s, a hit within 10 s, no switch back before 6 s.</summary>
        private static void JudgeAssist(TangleRun run, TanglePhaseStats s)
        {
            TangleRule(run, s.Name, $"5 秒內拿出近戰武器（{Span(s.Start, s.MeleeAt):0.#} 秒）", Span(s.Start, s.MeleeAt) <= 5.0, required: false);
            TangleRule(run, s.Name, $"10 秒內打中（{Span(s.Start, s.LandedAt):0.#} 秒）", Span(s.Start, s.LandedAt) <= 10.0, required: false);
            double kept = double.IsNaN(s.AssistAt) ? 0.0 : (double.IsNaN(s.AssistEnd) ? s.Start + TanglePhase : s.AssistEnd) - s.AssistAt;
            TangleRule(run, s.Name, $"6 秒內不換回槍（換近戰 {kept:0.#} 秒）", !double.IsNaN(s.AssistAt) && kept >= Fixes.MeleeStick.Value - 0.2, required: false);
        }

        /// <summary>Phase 3: F out of the tangle within 8 s after the call-back.</summary>
        private static void JudgeCallBack(TangleRun run, TanglePhaseStats s) =>
            TangleRule(run, s.Name, $"叫退後 8 秒內離開（{Span(s.CallAt, s.FOutAt):0.#} 秒）", Span(s.CallAt, s.FOutAt) <= 8.0, required: false);

        /// <summary>Phase 4: never three shooters at X within 2 s; no pair of bearings over 150°.</summary>
        private static void JudgeCrowd(TangleRun run, TanglePhaseStats s)
        {
            TangleRule(run, s.Name, "2 秒內不會有三個人同時打 X", !s.ThreeAtOnce, required: false);
            TangleRule(run, s.Name, "沒有兩個射手從相差 150° 以上的方向開火", !s.CrossFire, required: false);
        }
    }
}
