using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The smoke check of 2.20.7's turret planner, part of cwp:selftest with a round: everything runs on the loaded sub,
    /// its real turrets (other mods' odd ones included) and the crew aboard, never on made-up values. It sweeps every
    /// turret item, holds the planner's "can aim" against each turret's own rotation limits at eight bearings (standing
    /// still and drifting sideways), the time-to-arrival against the real hull, the watch's sector choice on every turret
    /// as the current one, and the battle-station plan on the real crew for a threat from each bearing (no bot on two
    /// turrets, nothing unusable, the same answer twice, a seated gunner never moved), plus the live duty right now and
    /// the last plan made in play. Every failure names the turret, bearing or bot.
    /// </summary>
    internal static partial class DevTest
    {
        private static readonly string[] SmokeSides = { "右", "右上", "上", "左上", "左", "左下", "下", "右下" };

        /// <summary>World direction of bearing <paramref name="k"/> (0 = right, counter-clockwise, y up as in the gunnery's bearings).</summary>
        private static Vector2 SmokeDir(int k) => new Vector2(MathF.Cos(k * MathF.PI / 4f), MathF.Sin(k * MathF.PI / 4f));

        private static void GunnerySmoke(Submarine sub)
        {
            var guns = Gunnery.Guns.Where(g => g?.Item != null && !g.Item.Removed && g.Turret != null && g.Controller != null).ToList();
            TurretSweep(sub, guns);
            ArrivalSmoke(sub);
            if (guns.Count == 0)
            {
                Log("砲位：還沒有掃描到砲塔（砲塔值班要先跑過一次），略過規劃的部分", Color.Orange);
                return;
            }
            ArcSmoke(guns);
            SectorSmoke(sub, guns);
            PlanSmoke(sub, guns);
            DutySmoke();
        }

        /// <summary>Every item with a turret on the sub: sane rotation limits, and which ones the watch can't use (no periscope wired).</summary>
        private static void TurretSweep(Submarine sub, List<Gunnery.Gun> guns)
        {
            var turrets = Item.ItemList.Where(i => i.Submarine == sub && !i.Removed && i.GetComponent<Turret>() != null).ToList();
            var bad = new List<string>();
            foreach (var item in turrets)
            {
                var limits = item.GetComponent<Turret>().RotationLimits;
                if (!(limits.X <= limits.Y) || limits.Y - limits.X > 360.01f || float.IsNaN(limits.X)) { bad.Add($"{item.Name}[{item.Prefab.Identifier}] {limits.X:0}–{limits.Y:0}"); }
            }
            Check($"砲位：船上每座砲塔的轉動範圍有效（{turrets.Count} 座）", bad.Count == 0, string.Join("；", bad.Take(6)));
            var unwired = turrets.Where(i => !guns.Any(g => g.Item == i)).Select(i => $"{i.Name}[{i.Prefab.Identifier}]").ToList();
            if (unwired.Count > 0) { Log($"砲位：{unwired.Count} 座砲塔沒有接到潛望鏡或不屬於這艘船，值班和崗位不會派人：{string.Join("、", unwired.Take(8))}", Color.Orange); }
        }

        /// <summary>
        /// The planner's "can aim" (Gunnery.CoversFor: the turret's own test on the predicted point) against each turret's
        /// rotation limits (FieldsOfFire's copy of the arc test), at 8 bearings × 15 m and 80 m, standing still and drifting
        /// sideways for a 10 s walk (and a 4 s arrival that must cut the walk short).
        /// </summary>
        private static void ArcSmoke(List<Gunnery.Gun> guns)
        {
            int tried = 0;
            var wrong = new List<string>();
            foreach (var g in guns)
            {
                var limits = g.Turret.RotationLimits;
                float min = Deg(limits.X), max = Deg(limits.Y);
                Vector2 at = g.Item.WorldPosition;
                for (int k = 0; k < 8; k++)
                {
                    var dir = SmokeDir(k);
                    foreach (float meters in new[] { 15f, 80f })
                    {
                        var pos = at + dir * meters * 100f;
                        foreach (var (velocity, seconds, arrival, how) in new[]
                        {
                            (Vector2.Zero, 0f, 100f, "靜止"),
                            (new Vector2(-dir.Y, dir.X) * 300f, 10f, 100f, "側移 3 m/s 走 10 秒"),
                            (new Vector2(dir.Y, -dir.X) * 300f, 10f, 4f, "反向側移、4 秒就到"),
                        })
                        {
                            tried++;
                            bool ours = Gunnery.CoversFor(g, pos, velocity, seconds, arrival);
                            var predicted = pos + velocity * Math.Min(seconds, arrival);
                            bool limitsSay = FieldsOfFire.InArc(FieldsOfFire.AngleTo(at, predicted), min, max);
                            if (ours != limitsSay) { wrong.Add($"{g.Name} {SmokeSides[k]}方 {meters:0} m {how}：規劃說{(ours ? "打得到" : "打不到")}，轉動範圍 {limits.X:0}–{limits.Y:0} 說{(limitsSay ? "打得到" : "打不到")}"); }
                        }
                    }
                }
            }
            Check($"砲位：規劃的「打得到」和每座砲塔的轉動範圍一致（{guns.Count} 座 × {tried / Math.Max(1, guns.Count)} 個點）", wrong.Count == 0, $"{wrong.Count} 個不一致：{string.Join("；", wrong.Take(4))}");
            var map = Enumerable.Range(0, 8).Select(k =>
            {
                var who = guns.Where(g => Gunnery.CoversFor(g, Submarine.MainSub.WorldPosition + SmokeDir(k) * 6000f, Vector2.Zero, 0f, 100f)).Select(g => g.Name).ToList();
                return $"{SmokeSides[k]} → {(who.Count == 0 ? "沒有（死角）" : string.Join("、", who))}";
            });
            Log($"砲位：60 公尺外各方位打得到的砲塔｜{string.Join("｜", map)}");
        }

        /// <summary>
        /// Time to arrival on the real hull: the gap to the sub's box is 0 at its centre and, 50 m beyond the outermost
        /// room on each side, between 35 and 50 m (walls and outer fittings stick out past the rooms); something coming at the sub arrives sooner than the same thing leaving.
        /// </summary>
        private static void ArrivalSmoke(Submarine sub)
        {
            var hulls = Hull.HullList.Where(h => h.Submarine == sub).ToList();
            if (hulls.Count == 0) { Log("砲位：這艘船沒有房間，略過到達時間", Color.Orange); return; }
            float top = hulls.Max(h => h.WorldRect.Y), bottom = hulls.Min(h => h.WorldRect.Y - h.WorldRect.Height);
            float left = hulls.Min(h => h.WorldRect.X), right = hulls.Max(h => h.WorldRect.Right);
            Vector2 mid = new Vector2((left + right) / 2f, (top + bottom) / 2f);
            var bad = new List<string>();
            float centre = Gunnery.Gap(sub.WorldPosition, sub);
            if (centre > 1f) { bad.Add($"船中心 {centre / 100f:0.#} m"); }
            foreach (var (name, point) in new[] { ("上", new Vector2(mid.X, top + 5000f)), ("下", new Vector2(mid.X, bottom - 5000f)), ("左", new Vector2(left - 5000f, mid.Y)), ("右", new Vector2(right + 5000f, mid.Y)) })
            {
                float gap = Gunnery.Gap(point, sub);
                if (gap < 3500f || gap > 5010f) { bad.Add($"{name}方離最外面的房間 50 m → 算出 {gap / 100f:0.#} m"); }
                var offset = point - sub.WorldPosition;
                var toward = -Vector2.Normalize(offset) * 500f;
                float coming = Gunnery.Arrival(gap, offset, toward), leaving = Gunnery.Arrival(gap, offset, -toward);
                if (!(coming >= 0f && coming < leaving && !float.IsInfinity(leaving))) { bad.Add($"{name}方 5 m/s 靠近 {coming:0.#} 秒、離開 {leaving:0.#} 秒"); }
            }
            Check($"砲位：到船殼的距離和到達時間合理（{sub.Info?.Name}，{hulls.Count} 間房）", bad.Count == 0, string.Join("；", bad));
        }

        /// <summary>
        /// The watch's sector rule on every turret as the current one, a threat 60 m out at each bearing: a turret that
        /// covers it keeps the watch; otherwise the closest free one that covers takes it (none: stay); within the hold it
        /// waits for the second update; nothing known: stay; its own turret taken: it never picks a turret that isn't free.
        /// </summary>
        private static void SectorSmoke(Submarine sub, List<Gunnery.Gun> guns)
        {
            var walker = Gunnery.PostCrew().FirstOrDefault() ?? Character.CharacterList.FirstOrDefault(c => Config.IsManagedBot(c) && !c.IsDead);
            var wrong = new List<string>();
            for (int k = 0; k < 8; k++)
            {
                var pos = sub.WorldPosition + SmokeDir(k) * 6000f;
                var view = guns.Select(g =>
                {
                    float walk = walker == null ? 0f : Gunnery.WalkSeconds(walker, g);
                    return new Gunnery.SectorGun(true, Gunnery.CoversFor(g, pos, Vector2.Zero, walk, 100f), walk);
                }).ToList();
                int closest = -1;
                for (int i = 0; i < view.Count; i++)
                {
                    if (view[i].Covers && (closest < 0 || view[i].Walk < view[closest].Walk)) { closest = i; }
                }
                for (int cur = 0; cur < view.Count; cur++)
                {
                    string at = $"{SmokeSides[k]}方、值班在 {guns[cur].Name}";
                    int free = Gunnery.WatchSector(view, cur, true, 999.0, 1, 10.0);
                    int expect = view[cur].Covers || closest < 0 ? cur : closest;
                    if (free != expect) { wrong.Add($"{at}：選了 {Name(guns, free)}，應該是 {Name(guns, expect)}"); }
                    if (Gunnery.WatchSector(view, cur, true, 0.0, 1, 10.0) != cur) { wrong.Add($"{at}：剛換過（hold 內、第 1 次）就又換"); }
                    if (Gunnery.WatchSector(view, cur, false, 999.0, 5, 10.0) != cur) { wrong.Add($"{at}：沒有敵蹤也換砲塔"); }
                    var taken = view.Select((v, i) => i == cur ? new Gunnery.SectorGun(false, v.Covers, v.Walk) : v).ToList();
                    int moved = Gunnery.WatchSector(taken, cur, true, 0.0, 0, 10.0);
                    if (moved == cur || (moved >= 0 && !taken[moved].Free)) { wrong.Add($"{at}：砲塔被占走時選了 {Name(guns, moved)}"); }
                }
            }
            Check($"砲位：值班的方位規則在每座砲塔、8 個方位都對（{guns.Count} 座{(walker == null ? "，沒有 bot 可算走路時間" : $"，走路時間照 {walker.Name}")}）",
                wrong.Count == 0, $"{wrong.Count} 個錯：{string.Join("；", wrong.Take(4))}");
        }

        private static string Name(List<Gunnery.Gun> guns, int i) => i >= 0 && i < guns.Count ? guns[i].Name : "（沒有）";

        /// <summary>
        /// The battle-station plan on the real crew aboard (their real walks, skills, what they're doing) for a threat at
        /// each bearing: no turret twice, only usable turrets and reachable ones, no more seats than asked, at least one
        /// when one is possible; the same state planned again gives the same answer; a gunner seated at a turret that
        /// covers the threat is never moved; with every turret out of order, no seats, or no bots, nobody is placed.
        /// </summary>
        private static void PlanSmoke(Submarine sub, List<Gunnery.Gun> guns)
        {
            var crew = Gunnery.PostCrew();
            var outside = crew.Where(c => c.CurrentHull == null || !HomeScope.IsAtHome(c)).Select(c => c.Name).ToList();
            Check($"砲位：戰鬥崗位能派的人都在船上或自家哨站的房間裡（{crew.Count} 人）", outside.Count == 0, $"在外面：{string.Join("、", outside)}");
            var cand = guns.Take(Gunnery.MaxPlanGuns).ToList();
            double now = GameClock.Now;
            var hands = Gunnery.HandsFor(crew, cand, now);
            float sw = Math.Max(Gunnery.Settings.SwitchCost, 1f);
            var wrong = new List<string>();
            // Cross-check the real planner's accepted destinations against the board's walking estimates.
            int routes = 0;
            for (int i = 0; i < crew.Count; i++)
            {
                for (int j = 0; j < cand.Count; j++)
                {
                    var controls = cand[j].Controller.Item;
                    float walk = hands[i].Walk[j];
                    if (float.IsPositiveInfinity(walk) || controls.CurrentHull == null || crew[i].CurrentHull == null || crew[i].IsAnySelectedItem(controls)) { continue; }
                    routes++;
                    float board = HullChart.Seconds(crew[i], controls.CurrentHull);
                    if (!Near(walk, board, 0.01f)) { wrong.Add($"{crew[i].Name} → {cand[j].Name}：砲位 {walk:0.0} 秒、派工板 {board:0.0} 秒"); }
                }
            }
            if (routes > 0) { Check($"砲位：與派工板到控制器艙室的步行估時一致（{routes} 條）", wrong.Count == 0, string.Join("；", wrong.Take(4))); }
            var parked = Leases.All().Where(l => l.Kind == WorkKind.Standby && l.Key.Sub == 1 && l.State == LeaseState.Parked).ToList();
            if (parked.Count > 0) { Check($"戰鬥整備：暫停的 {parked.Count} 名損管待命者不計入可用人手", !parked.Any(Gunnery.OnDamageReserve)); }
            int seatedTried = 0;
            for (int k = 0; k < 8; k++)
            {
                var pos = sub.WorldPosition + SmokeDir(k) * 6000f;
                var covers = cand.Select(g => Gunnery.CoversFor(g, pos, Vector2.Zero, 0f, 100f)).ToList();
                var views = cand.Select((g, i) => new Gunnery.PlanGun(!g.Item.Removed && g.Item.Condition > 0f && !TurretAmmo.IsDry(g.Item), covers[i] ? 30f : 0f, covers[i] ? 1.5f : 0f)).ToList();
                int seats = Math.Min(3, cand.Count);
                string side = $"{SmokeSides[k]}方";
                var plan = Gunnery.AssignSeats(views, hands, seats, sw);
                wrong.AddRange(PlanProblems(side, cand, views, hands, seats, plan, crew));
                // The same state again, everyone now at the turret the plan gave (held there): nothing moves.
                var again = hands.Select((h, i) => plan[i] >= 0 ? new Gunnery.PlanHand(h.Skill, plan[i], true, 0f, h.Walk) : h).ToList();
                var second = Gunnery.AssignSeats(views, again, seats, sw);
                for (int i = 0; i < plan.Length; i++)
                {
                    if (plan[i] >= 0 && second[i] != plan[i]) { wrong.Add($"{side}：再規劃一次 {crew[i].Name} 從 {Name(cand, plan[i])} 改到 {Name(cand, second[i])}"); }
                }
                // Each bot seated in turn at each covering, usable turret it can reach: it stays there.
                for (int h = 0; h < hands.Count; h++)
                {
                    for (int g = 0; g < cand.Count; g++)
                    {
                        if (!covers[g] || !views[g].Open || float.IsPositiveInfinity(hands[h].Walk[g])) { continue; }
                        seatedTried++;
                        var walk = (float[])hands[h].Walk.Clone();
                        walk[g] = 0f;
                        var seated = hands.Select((x, i) => i == h ? new Gunnery.PlanHand(x.Skill, g, true, 0f, walk) : x).ToList();
                        int got = Gunnery.AssignSeats(views, seated, seats, sw)[h];
                        if (got != g) { wrong.Add($"{side}：{crew[h].Name} 坐在打得到的 {cand[g].Name}，規劃卻{(got < 0 ? "叫他下來" : $"改到 {cand[got].Name}")}"); }
                    }
                }
            }
            // Edge cases on the same crew and turrets.
            var closed = cand.Select(g => new Gunnery.PlanGun(false, 30f, 1.5f)).ToList();
            var open = cand.Select(g => new Gunnery.PlanGun(true, 30f, 1.5f)).ToList();
            if (Gunnery.AssignSeats(closed, hands, 3, sw).Any(x => x >= 0)) { wrong.Add("砲塔全部不能用（沒電、壞了、沒彈藥）還是派了人"); }
            if (Gunnery.AssignSeats(open, hands, 0, sw).Any(x => x >= 0)) { wrong.Add("要上砲 0 座還是派了人"); }
            if (Gunnery.AssignSeats(open, new List<Gunnery.PlanHand>(), 3, sw).Length != 0) { wrong.Add("沒有 bot 時的結果不是空的"); }
            wrong.AddRange(PlanProblems("砲塔比人多、全部要上", cand, open, hands, cand.Count, Gunnery.AssignSeats(open, hands, cand.Count, sw), crew));
            Check($"砲位：戰鬥崗位規劃在這艘船、這批船員上（{crew.Count} 人、{cand.Count} 座、8 個方位，坐著不動 {seatedTried} 種）都對",
                wrong.Count == 0, $"{wrong.Count} 個錯：{string.Join("；", wrong.Take(4))}");
        }

        /// <summary>What is wrong with one plan: a turret twice, an unusable or unreachable one, too many seats, none when one was possible.</summary>
        private static IEnumerable<string> PlanProblems(string side, List<Gunnery.Gun> cand, IReadOnlyList<Gunnery.PlanGun> views, IReadOnlyList<Gunnery.PlanHand> hands, int seats, int[] plan, List<Character> bots)
        {
            var used = new HashSet<int>();
            for (int i = 0; i < plan.Length; i++)
            {
                int g = plan[i];
                if (g < 0) { continue; }
                if (!used.Add(g)) { yield return $"{side}：{Name(cand, g)} 派了兩個人"; }
                if (!views[g].Open) { yield return $"{side}：{bots[i].Name} 被派去不能用的 {Name(cand, g)}"; }
                if (float.IsPositiveInfinity(hands[i].Walk[g])) { yield return $"{side}：{bots[i].Name} 被派去他用不了的 {Name(cand, g)}"; }
            }
            if (used.Count > seats) { yield return $"{side}：要 {seats} 座卻派了 {used.Count} 座"; }
            bool possible = seats > 0 && hands.Any(h => Enumerable.Range(0, cand.Count).Any(g => views[g].Open && !float.IsPositiveInfinity(h.Walk[g])));
            if (possible && used.Count == 0) { yield return $"{side}：有人能上、有砲塔能用，卻一個都沒派"; }
        }

        /// <summary>
        /// The live duty right now and the last plan made in play: the watch and its
        /// second gunner on different turrets, no turret with two posts, a second gunner not kept on while other work holds
        /// it away; the last plan planned again is the same, and nobody in it pinned at a turret the plan rated cold.
        /// </summary>
        private static void DutySmoke()
        {
            var duty = Gunnery.Duty;
            var bad = new List<string>();
            if (duty.Mate != null && (duty.Mate == duty.Watcher || duty.Posts.Any(p => p.Bot == duty.Mate))) { bad.Add($"第二砲手 {duty.Mate.Name} 也是值班或崗位"); }
            if (duty.WatchGun != null && duty.WatchGun == duty.MateGun) { bad.Add($"值班和第二砲手都在 {duty.WatchGun.Name}"); }
            if (duty.Mate != null && duty.MateAway > Gunnery.MateAwayLimit) { bad.Add($"第二砲手 {duty.Mate.Name} 離開 {duty.MateGun?.Name ?? "砲塔"} 去做別的 {duty.MateAway:0} 秒，還占著那座砲塔"); }
            foreach (var g in duty.Posts.GroupBy(p => p.Gun).Where(x => x.Count() > 1)) { bad.Add($"{g.Key?.Name} 有 {g.Count()} 個崗位"); }
            if (duty.Posts.Any(p => p.Gun == null)) { bad.Add("有崗位沒有砲塔"); }
            var last = Gunnery.LastPlan;
            if (last.Result.Length > 0)
            {
                var again = Gunnery.AssignSeats(last.GunViews, last.Hands, last.Seats, Gunnery.Settings.SwitchCost);
                if (!again.SequenceEqual(last.Result)) { bad.Add($"上一次的崗位規劃（{last.Bots.Count} 人、{last.Guns.Count} 座）再算一次結果不一樣"); }
                // A cold seat (worth less than nothing: no hostile it can aim at, not wanted for ColdTime) never pins its gunner.
                for (int i = 0; i < last.Hands.Count && i < last.Bots.Count; i++)
                {
                    int at = last.Hands[i].Target;
                    if (last.Hands[i].Held && at >= 0 && at < last.GunViews.Count && last.GunViews[at].Value < 0f) { bad.Add($"上一次的崗位規劃把 {last.Bots[i].Name} 釘在沒用的 {last.Guns[at].Name}（打不到要打的敵人）"); }
                }
            }
            string state = $"值班 {duty.Watcher?.Name ?? "無"}@{duty.WatchGun?.Name ?? "-"}、第二砲手 {duty.Mate?.Name ?? "無"}、崗位 {duty.Posts.Count}、上次規劃 {(last.Result.Length == 0 ? "無" : $"{last.Bots.Count} 人")}";
            Check($"砲位：現在的值班與崗位沒有重複（{state}）", bad.Count == 0, string.Join("；", bad));
        }
    }
}
