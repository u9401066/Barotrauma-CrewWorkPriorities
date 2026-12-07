using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A breach high up in a tall room (breachorder high; the session it comes from: three small holes in the K-01's
    /// reactor room ceiling, 222 px from the aim point against vanilla's 186, stood under 34 times and never sealed).
    /// One variant per way of sealing it (<see cref="WeldReach"/>).
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// breachorder high [beam|water|foam|outside|none] [off] [crisis] [open=0.9] [sink]: a hole high in the tallest dry
        /// room and two ordinary ones elsewhere. beam (the default): above vanilla's reach from the floor, within the
        /// beam's: sealed within 60 s by a bot standing under it, no verdict, no grenade used (crisis: with a crisis
        /// forced and a grenade aboard). The others count the beam as no longer than vanilla's for the run, so the same
        /// ceiling is out of reach: water (the room's water is held at 60 px, then raised to what a swimmer needs at
        /// +25 s): judged, nobody under it meanwhile, released when the water is there, sealed within 60 s of that, nobody
        /// short of air; foam (a crisis forced, one grenade handed out, a small hole): exactly one grenade used, sealed
        /// within 120 s; outside (a small hole, no crisis): someone goes out in a suit, sealed within 270 s, everyone back
        /// aboard and well; none (outside and foam off): judged once, nobody under it for more than 20 s in all, the rest
        /// sealed. off: the weld reach switched off for the run (2.20.0's behaviour), expected to fail. Every run: nobody
        /// at one gap for 20 s without progress, the other holes sealed, nobody down. The last line reads
        /// 情境 breachorder high … 結果：…｜通過 N、失敗 M (a run that can't be set up: 略過, 通過 0、失敗 0).
        /// </summary>
        private static void BreachHighScenario(string[] parts)
        {
            string variant = new[] { "water", "foam", "outside", "none" }.FirstOrDefault(parts.Contains) ?? "beam";
            bool off = parts.Contains("off"), crisis = variant == "foam" || parts.Contains("crisis");
            string name = $"breachorder high {variant}{(parts.Contains("crisis") && variant != "foam" ? " crisis" : "")}{(off ? " off" : "")}";
            void Skip(string why) => Log($"情境 {name} 結果：略過（{why}）｜通過 0、失敗 0", Color.Orange);
            var bots = ManagedBots().Where(c => !c.IsIncapacitated).ToList();
            var welder = bots.FirstOrDefault();
            var tool = WelderTool(welder);
            if (bots.Count < 2 || tool == null || Submarine.MainSub == null || Submarine.MainSub.GodMode) { Skip("要有至少 2 個 bot 和一把焊槍"); return; }
            float vanilla = WeldReach.VanillaReach(tool, welder), beam = WeldReach.BeamReach(tool, welder);
            float aim = welder.AnimController.AimSourceWorldPos.Y - (welder.CurrentHull.WorldRect.Y - welder.CurrentHull.WorldRect.Height);
            var dry = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && h.WaterPercentage < 10f && !Escort.IsExit(h)).OrderBy(h => h.ID).ToList();
            var tall = dry.OrderByDescending(h => h.Rect.Height).FirstOrDefault();
            // beam: beyond vanilla's reach with room to spare, within the beam's. The others: beyond vanilla's and the wall's
            // depth (looked at again once the hole is there: the depth is the hole's own).
            float lo = aim + vanilla + (variant == "beam" ? 20f : 30f), hi = variant == "beam" ? aim + beam - 5f : float.PositiveInfinity;
            if (tall == null || tall.Rect.Height + 80f < lo) { Skip($"沒有夠高的乾艙：最高 {Storage.HullName(tall)} {tall?.Rect.Height ?? 0}px，要超過 {lo:0}px（瞄準高度 {aim:0} + 原版可及 {vanilla:0}）"); return; }
            var others = dry.Where(h => h != tall && !h.linkedTo.Contains(tall)).ToList();
            var rooms = others.Where((h, i) => i % Math.Max(1, others.Count / 2) == 0).Take(2).ToList();
            float open = Option(parts, "open", variant is "foam" or "outside" or "none" ? 0.15f : 0.9f);
            var meter = new Meter { Net = false };
            bool wasOn = WeldReach.Settings.Enabled, wasOutside = WeldReach.Settings.Outside, wasFoam = WeldReach.Settings.Foam;
            float wasWait = WeldReach.Settings.MaxWait;
            LockSub(parts);
            if (off) { WeldReach.Settings.Enabled = false; }
            if (variant != "beam") { WeldReach.TestBeamCap = vanilla; }
            if (variant is "water" or "none") { WeldReach.Settings.Outside = WeldReach.Settings.Foam = false; }
            // The other rooms' holes flood the pool: whether its water is waited for isn't what these three test.
            if (variant is "foam" or "outside" or "none") { WeldReach.Settings.MaxWait = 0f; }
            int end = variant switch { "outside" => 304, "water" => 154, "beam" => 94, _ => 124 };
            if (crisis)
            {
                DamageControl.TestCrisisUntil = Timing.TotalTime + end;
                if (Prefab("fixfoamgrenade", out var grenade) && welder.Inventory != null) { Entity.Spawner.AddItemToSpawnQueue(grenade, welder.Inventory); }
            }
            var made = new List<Barotrauma.Gap>();
            Barotrauma.Gap high = null;
            int grenadesBefore = 0, judgedBefore = WeldReach.Judged, extendedBefore = WeldReach.Extended;
            var methods = new List<WeldReach.Method>();
            float under = 0f, underBeforeWater = 0f, minOxygen = 100f, needed = 0f;
            double sealedAt = -1, judgedAt = -1, firstNear = -1, waterAt = -1, releasedAt = -1;
            bool wentOut = false;
            After(3, "breachhigh holes", () =>
            {
                grenadesBefore = Grenades();
                foreach (var h in rooms) { made.AddRange(Breach(h, 1, 0.9f, explode: false, below: aim + vanilla - 30f)); }
                high = BreachBetween(tall, lo, hi, open);
                // With the beam counted as vanilla's, the hole has to be beyond that plus its own wall's depth.
                if (high != null && variant != "beam" && high.WorldPosition.Y - (tall.WorldRect.Y - tall.WorldRect.Height) - aim - WeldReach.Depth(high) < vanilla + 5f)
                {
                    high.ConnectedWall.SetDamage(high.ConnectedWall.FindSectionIndex(high.WorldPosition, world: true, clamp: true), 0f);
                    high = null;
                }
                if (high != null) { made.Add(high); }
                float up = high == null ? 0f : high.WorldPosition.Y - (tall.WorldRect.Y - tall.WorldRect.Height);
                needed = high == null ? 0f : Math.Min(tall.Rect.Height - 10f, Math.Max(WeldReach.SwimDepth, up - WeldReach.Limit(vanilla, WeldReach.Depth(high)) - WeldReach.SwimLift + 5f) + 30f);
                Log($"情境 {name}：高處破洞 {(high == null ? "開不出來" : $"{Storage.HullName(tall)} 離地板 {up:0}px、開口 {high.Open:0.00}（瞄準高度 {aim:0}、原版可及 {vanilla:0}、光束 {beam:0}{(variant != "beam" ? $"，這次算 {vanilla:0}" : "")}、牆厚一半 {WeldReach.Depth(high):0}）")}" +
                    $"；另外 {made.Count - (high == null ? 0 : 1)} 個在 {string.Join("、", rooms.Select(Storage.HullName))}{(crisis ? $"｜指定危急、泡沫手榴彈 {grenadesBefore} 顆" : "")}");
            });
            for (int t = 4; t <= end; t++)
            {
                int at = t;
                After(at, "breachhigh watch", () =>
                {
                    meter.Sample(1f);
                    // Told to the crew as with vanilla's report button, so the run doesn't depend on who happens to look up.
                    if (at == 5 && high != null) { foreach (var h in rooms.Prepend(tall)) { Awareness.Report(welder, "reportbreach", h); } }
                    bool open2 = high != null && !high.Removed && ShipFacts.IsBreach(high);
                    if (high != null && !open2 && sealedAt < 0) { sealedAt = at; }
                    int below = high == null || !open2 ? 0 : bots.Count(c => !c.Removed && Welds(c, high, out float d) && d <= 2f * vanilla);
                    under += below > 0 ? 1f : 0f;
                    if (below > 0 && firstNear < 0) { firstNear = at; }
                    var verdict = high == null ? null : WeldReach.Of(high);
                    if (verdict != null && (methods.Count == 0 || methods[methods.Count - 1] != verdict.Method)) { methods.Add(verdict.Method); }
                    if (verdict != null && judgedAt < 0) { judgedAt = at; }
                    if (verdict == null && judgedAt >= 0 && releasedAt < 0 && open2) { releasedAt = at; }
                    wentOut |= bots.Any(c => !c.Removed && WeldReach.OutsideWelder(c) && c.CurrentHull == null);
                    foreach (var c in bots.Where(c => !c.Removed && !c.IsDead)) { minOxygen = Math.Min(minOxygen, c.Oxygen); }
                    if (variant == "water" && high != null && open2)
                    {
                        // The room's water where the run wants it: shallow first, then what a swimmer needs.
                        float depth = at < 28 ? 60f : needed;
                        if (at == 28) { waterAt = at; underBeforeWater = under; }
                        foreach (var h in tall.linkedTo.OfType<Hull>().Where(DamageControl.MeantDry).Prepend(tall)) { h.WaterVolume = Math.Min(h.Volume, depth * h.Rect.Width); }
                    }
                    if (at % 5 == 0 || at == end)
                    {
                        Log($"情境 {name} +{at - 3}s：高處破洞 {(high == null ? "無" : open2 ? $"開口 {high.Open:0.00}" : "已封")}｜判定 {(verdict == null ? "無" : WeldReach.Label(verdict.Method))}｜底下 {below} 人（累計 {under:0} 秒）" +
                            $"｜水深 {WeldReach.WaterDepth(tall):0}px｜損管等級 {DamageControl.Level}｜實際破洞 {TrueBreaches()}");
                    }
                    if (at < end) { return; }
                    WeldReach.Settings.Enabled = wasOn;
                    WeldReach.Settings.Outside = wasOutside;
                    WeldReach.Settings.Foam = wasFoam;
                    WeldReach.Settings.MaxWait = wasWait;
                    WeldReach.TestBeamCap = 0f;
                    DamageControl.TestCrisisUntil = 0.0;
                    Submarine.LockY = false;
                    pass = fail = 0;
                    if (high == null) { Skip("高處破洞開不出來（沒有夠高、牆又不太厚的地方）"); return; }
                    int used = grenadesBefore - Grenades();
                    string seen = methods.Count == 0 ? "沒有判定" : string.Join(" → ", methods.Select(WeldReach.Label));
                    Check("沒有人對同一個破洞 20 秒以上沒進展", meter.WeldStallMax <= 20f, $"最久 {meter.WeldStallMax:0} 秒");
                    Check("其他破洞都封好", made.Where(g => g != high).All(g => g.Removed || !ShipFacts.IsBreach(g)), $"還有 {made.Count(g => g != high && !g.Removed && ShipFacts.IsBreach(g))} 個");
                    Check("沒有人倒下、沒有人缺氧（氧氣一直 > 0）", bots.All(c => !c.Removed && !c.IsDead && !c.IsIncapacitated) && minOxygen > 0f, $"最低氧氣 {minOxygen:0}");
                    switch (variant)
                    {
                        case "beam":
                            Check("60 秒內封好", sealedAt >= 0 && sealedAt - 3 <= 60, sealedAt < 0 ? "沒封好" : $"{sealedAt - 3:0} 秒");
                            Check("照光束距離從地板焊（沒有判定搆不到）", WeldReach.Extended > extendedBefore && methods.Count == 0, $"照光束距離焊 {WeldReach.Extended - extendedBefore} 次、{seen}");
                            Check("焊得到的不用泡沫手榴彈", used == 0, $"用了 {used} 顆（原有 {grenadesBefore}）");
                            break;
                        case "water":
                            Check("水到之前就判定（等水位或擱置），25 秒內", judgedAt >= 0 && judgedAt < 28, $"{(judgedAt < 0 ? "沒有" : $"+{judgedAt - 3:0}s")}、{seen}");
                            Check("水到之前底下站的時間合計 ≤ 20 秒", underBeforeWater <= 20f, $"{underBeforeWater:0} 秒");
                            Check("水位到了 5 秒內解除擱置", releasedAt >= 0 && waterAt >= 0 && releasedAt - waterAt <= 5, $"水 +{waterAt - 3:0}s、解除 {(releasedAt < 0 ? "沒有" : $"+{releasedAt - 3:0}s")}");
                            Check("水位到了 60 秒內游上去封好", sealedAt >= 0 && waterAt >= 0 && sealedAt - waterAt <= 60, sealedAt < 0 ? "沒封好" : $"水到後 {sealedAt - waterAt:0} 秒");
                            break;
                        case "foam":
                            Check("判定用泡沫手榴彈", methods.Contains(WeldReach.Method.Foam), seen);
                            Check("只用一顆泡沫手榴彈", used == 1, $"用了 {used} 顆（原有 {grenadesBefore}）");
                            Check("120 秒內封好", sealedAt >= 0 && sealedAt - 3 <= 120, sealedAt < 0 ? "沒封好" : $"{sealedAt - 3:0} 秒");
                            break;
                        case "outside":
                            Check("判定從船外焊，有人穿潛水衣出艙", methods.Contains(WeldReach.Method.Outside) && wentOut, $"{seen}、{(wentOut ? "出艙了" : "沒人出艙")}");
                            Check("270 秒內封好", sealedAt >= 0 && sealedAt - 3 <= 270, sealedAt < 0 ? "沒封好" : $"{sealedAt - 3:0} 秒");
                            Check("結束時所有人都在船內", bots.All(c => !c.Removed && c.CurrentHull != null && WorldState.IsCrewSub(c.Submarine)), string.Join("、", bots.Where(c => c.CurrentHull == null).Select(c => c.Name)));
                            break;
                        default:
                            Check("第一個人到了之後 10 秒內判定補不了", judgedAt >= 0 && firstNear >= 0 && judgedAt - firstNear <= 10 && methods.Contains(WeldReach.Method.None), $"靠近 {(firstNear < 0 ? "沒有" : $"+{firstNear - 3:0}s")}、判定 {(judgedAt < 0 ? "沒有" : $"+{judgedAt - 3:0}s")}、{seen}");
                            Check("整場底下站的時間合計 ≤ 20 秒（不再輪流回去）", under <= 20f, $"{under:0} 秒");
                            Check("只判定一次", WeldReach.Judged - judgedBefore == 1, $"{WeldReach.Judged - judgedBefore} 次");
                            break;
                    }
                    Log($"情境 {name} 結果：高處破洞 {(sealedAt < 0 ? "沒封好" : $"+{sealedAt - 3:0}s 封好")}、{seen}、底下站了 {under:0} 秒、泡沫手榴彈用 {used} 顆、{(wentOut ? "有人出艙" : "沒人出艙")}｜{meter.Text()}｜{WeldReach.Summary()}｜通過 {pass}、失敗 {fail}",
                        fail == 0 ? Color.LightGreen : Color.Red);
                });
            }
        }

        /// <summary>Fresh foam grenades aboard (carried or stored).</summary>
        private static int Grenades() => Item.ItemList.Count(i => !i.Removed && FoamGrenades.FreshGrenade(i) && (WorldState.IsCrewSub(i.Submarine) || i.GetRootInventoryOwner() is Character));

        /// <summary>The bot is on its way to weld that gap, and how far its aim is from it.</summary>
        private static bool Welds(Character c, Barotrauma.Gap gap, out float distance)
        {
            distance = Vector2.Distance(gap.WorldPosition, c.AnimController.AimSourceWorldPos);
            var chain = (c.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true);
            return chain != null && chain.OfType<AIObjectiveFixLeak>().Any(f => f.Leak == gap);
        }

        /// <summary>
        /// A quiet hole to the sea in the room's highest wall section between <paramref name="min"/> and <paramref name="max"/>
        /// px over its floor, with that share of the wall's health gone (null: none).
        /// </summary>
        private static Barotrauma.Gap BreachBetween(Hull hull, float min, float max, float fraction)
        {
            var box = hull.WorldRect;
            var sections = Structure.WallList.Where(w => w.Submarine == hull.Submarine && w.HasBody && !w.IsPlatform && !w.Indestructible)
                .SelectMany(w => Enumerable.Range(0, w.SectionCount).Select(i => (Wall: w, Index: i, At: w.SectionPosition(i, world: true))))
                .Where(s => !s.Wall.SectionIsLeaking(s.Index) && s.At.X >= box.X - 80 && s.At.X <= box.Right + 80 && s.At.Y <= box.Y + 80 &&
                    s.At.Y - (box.Y - box.Height) > min && s.At.Y - (box.Y - box.Height) < max)
                .OrderByDescending(s => s.At.Y).ToList();
            foreach (var (wall, i, _) in sections)
            {
                wall.SetDamage(i, wall.SectionDamage(i) + wall.MaxHealth * fraction, createExplosionEffect: false);
                var gap = Barotrauma.Gap.GapList.FirstOrDefault(g => g.ConnectedWall == wall && ShipFacts.IsBreach(g) && g.linkedTo.Contains(hull));
                // The gap's own middle has to be in the band too (a slanted shell's sits elsewhere than its section's).
                float up = gap == null ? 0f : gap.WorldPosition.Y - (box.Y - box.Height);
                if (gap != null && up > min && up < max) { return gap; }
                wall.SetDamage(i, 0f);
            }
            return null;
        }
    }
}
