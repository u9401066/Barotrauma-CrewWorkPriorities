using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The fire that burned the user's crew (second sub): a growing fire, with the reactor overheating in the same room
    /// relighting it. Nobody should burn down: they spray from outside the flames' reach, get out before it's too late,
    /// don't go in after the downed, and a fire they can't win gets shut in.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>What one burn run measured besides the meter (-1: didn't happen).</summary>
        private sealed class Burn
        {
            public double OutAt = -1, TouchedAt = -1, CoolSince = -1, CooledAt = -1, RunAt = -1, BlownAt = -1, VerdictAt = -1, EmptyAt = -1, ShutAt = -1, LinkLeftAt = -1, Start;
            /// <summary>The verdict as given (the room forgets it once it stops burning), and open doors whose buttons are all in the flames' reach, since when (+s).</summary>
            public (string Kind, int Sprayers, int Target, int Cap, double SprayedFor)? Verdict;
            public readonly Dictionary<Door, double> LostAt = new Dictionary<Door, double>();
            public int Pulled, Stows, InBlast = -1, Flips, Unreached;
            /// <summary>The meter's overstay when the reactor blew (NaN: it didn't): what comes after is the blast's doing, not the fire rules'.</summary>
            public float OverstayAtBlast = float.NaN;
            /// <summary>Managed bots were leaving a reactor's blast within 20 s of the verdict (nobody is sent to a door then).</summary>
            public bool AwakeAtShut, BlastEscapes;
            public Character Runner, LinkBot;
            public readonly HashSet<Character> Stowing = new HashSet<Character>();
            /// <summary>Escapes heading into a compartment being shut in for two samples in a row (a plan made before the verdict is redone within 0.5 s).</summary>
            public readonly HashSet<AIObjectiveLeaveFire> IntoShut = new HashSet<AIObjectiveLeaveFire>();
            public readonly Dictionary<AIObjectiveLeaveFire, int> Heading = new Dictionary<AIObjectiveLeaveFire, int>();
            public readonly Dictionary<Character, float> Cover = new Dictionary<Character, float>();
        }

        /// <summary>
        /// burn [reactor [touch|run]] [link] [grow=px/s] [solo] [order] [mortal] [off] [sink]: fires every 200 px along a
        /// room's floor, kept at least (40 + grow × t) / flames px wide each (default grow=6) whoever sprays them, so the
        /// "can't win" verdict is the expected end and the test is about containing it (the team sprays first, nobody stays
        /// in the compartment, its doors shut, no extinguisher is stowed, the verdict doesn't flip); reactor = in the
        /// reactor's room with it overheating (fire delay 5 s; K-01's own meltdown delay of 30 s: can't be saved, nobody
        /// may be in the blast); touch = instead one small flame (30-50 px) at the reactor's controls, everyone out of its
        /// rooms first, the meltdown delay at least 120 s, the overheating kept up until the hand has touched the controls,
        /// then the automatic control has to bring it back into range within 60 s; run = instead small flames at the far
        /// end of the reactor's room or a room linked to it, clear of its controls, the overheating kept up until the hand is
        /// at the controls, where vanilla's finding safety mustn't take it away; link = the fire in a room joined to a dry
        /// room without a door, a bot held in that one until the verdict, which has to leave; solo = a fire team of one;
        /// order = one bot ordered to put fires out; mortal = no safety net; off = without CWP, for comparison; sink = the
        /// sub not held in place.
        /// </summary>
        private static void BurnScenario(string[] parts)
        {
            var bots = ManagedBots().ToList();
            var reactorItem = ReactorItem();
            var reactor = reactorItem?.GetComponent<Reactor>();
            bool atReactor = parts.Contains("reactor") && reactorItem?.CurrentHull != null && reactor != null;
            bool off = parts.Contains("off"), touch = atReactor && parts.Contains("touch"), run = atReactor && !touch && parts.Contains("run"), small = touch || run;
            bool link = !atReactor && parts.Contains("link");
            Hull neighbour = null;
            var room = atReactor ? reactorItem.CurrentHull : link ? LinkRoom(reactorItem, out neighbour)
                : Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && !Escort.IsExit(h) && h.FireSources.Count == 0 && h.Rect.Width > 400)
                    .OrderByDescending(h => h.Rect.Width).FirstOrDefault();
            if (room == null || bots.Count < 2 || Extinguishers.Working() < 1)
            {
                BurnSkipped(link && room == null ? "link：沒有寬 300px 以上、和乾燥的隔壁房間之間有沒有門的開口（隔壁有自己的門）的乾燥房間" : "要有夠寬的乾燥房間、至少 2 個 bot 和 1 支能用的滅火器");
                return;
            }
            var fireRoom = room;
            var runXs = new List<float>();
            if (run && !RunPlacement(reactorItem, out fireRoom, out runXs, out string why)) { BurnSkipped(why); return; }
            var cleared = small ? ReactorRooms(reactorItem, fireRoom) : null;
            var outside = small ? NextTo(cleared) : null;
            if (small && outside == null) { BurnSkipped("touch/run：反應爐房旁邊沒有沒著火的房間"); return; }
            float grow = Option(parts, "grow", 6f);
            int touchesBefore = FireSafety.Touches, unreachedBefore = DoorControl.Unreached, flipsBefore = FireSafety.Flips, minTeam = FireFighting.Settings.MinTeam;
            var s = new Burn { Start = Timing.TotalTime };
            FireSafety.ForgetVerdict(room);
            foreach (var c in bots) { c.GodMode = false; }
            if (small) { foreach (var c in bots.Where(c => cleared.Contains(c.CurrentHull))) { c.TeleportTo(StandIn(outside)); } }
            else if (!bots.Any(c => c.CurrentHull == room)) { bots[0].TeleportTo(StandIn(room)); }
            // link: a bot without orders held in the room joined without a door until the verdict.
            s.LinkBot = link ? bots.FirstOrDefault(c => c.CurrentHull != room && !c.IsIncapacitated && !((HumanAIController)c.AIController).ObjectiveManager.HasOrders()) : null;
            AIObjectiveTestGo hold = null;
            void Release() { if (hold != null) { ((HumanAIController)s.LinkBot.AIController).ObjectiveManager.Objectives.Remove(hold); } }
            if (s.LinkBot != null)
            {
                s.LinkBot.TeleportTo(StandIn(neighbour));
                var manager = ((HumanAIController)s.LinkBot.AIController).ObjectiveManager;
                manager.AddObjective(hold = new AIObjectiveTestGo(s.LinkBot, manager, s.LinkBot));
            }
            if (parts.Contains("solo")) { FireFighting.Settings.MinTeam = 1; }
            if (off) { Config.Enabled = false; }
            LockSub(parts);
            var delays = atReactor ? BurnDelays(reactor, small, run) : default;
            void Overheat()
            {
                // touch: left to the automatic control once the hand has touched the controls; run: to the hand once it is there.
                if (!atReactor || reactorItem.Condition <= 0f || (touch && s.TouchedAt >= 0) || (run && s.Runner != null)) { return; }
                reactor.PowerOn = true;
                reactor.AutoTemp = false;
                reactor.TargetFissionRate = 100f;
                reactor.TargetTurbineOutput = 0f;
            }
            Overheat();
            float y = FloorOf(fireRoom) + 20f;
            int lit = 0;
            if (touch) { new FireSource(new Vector2(reactorItem.WorldPosition.X - 20f, y), room); lit = 1; }
            else if (run) { foreach (float x in runXs) { new FireSource(new Vector2(x, y), fireRoom); lit++; } }
            else { for (float x = room.WorldRect.X + 100f; x < room.WorldRect.Right - 60f; x += 200f) { new FireSource(new Vector2(x, y), room); lit++; } }
            if (parts.Contains("order"))
            {
                var ordered = bots.FirstOrDefault(c => c.CurrentHull != room && c != s.LinkBot) ?? bots[0];
                ordered.SetOrder(new Order(OrderPrefab.Prefabs["extinguishfires".ToIdentifier()], null, null, null).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);
                Log($"情境 burn：命令 {ordered.Name} 滅火");
            }
            var meter = new Meter { Reactor = atReactor ? reactorItem : null, Net = !parts.Contains("mortal") };
            Log($"情境 burn（{(atReactor ? touch ? "反應爐 touch" : run ? "反應爐 run" : "反應爐" : link ? "link" : "一般房間")}、每秒長 {grow:0}px{(off ? "、off" : "")}）：{Storage.HullName(fireRoom)}（寬 {fireRoom.Rect.Width}px）起火 {lit} 處；" +
                $"房裡 {string.Join("、", bots.Where(c => c.CurrentHull == room).Select(c => c.Name))}｜能用的滅火器 {Extinguishers.Working()} 支" +
                (link ? $"｜沒有門相連的 {Storage.HullName(neighbour)}：{s.LinkBot?.Name ?? "沒有 bot"}" : "") +
                (atReactor ? $"｜熔毀延遲 {delays.Meltdown:0}→{reactor.MeltdownDelay:0} 秒、生火延遲 {delays.Fire:0}→{reactor.FireDelay:0} 秒" : ""));
            float blast = atReactor ? Meltdown.BlastRange(reactorItem.Prefab) : 0f;
            bool done = false;
            for (int i = 1; i <= 240; i++)
            {
                double at = i / 2.0;
                int n = i;
                After(at, "burn watch", () =>
                {
                    if (done) { return; }
                    Overheat();
                    float width = fireRoom.FireSources.Sum(f => f.Size.X);
                    if (touch && s.TouchedAt < 0)
                    {
                        // touch: one small flame at the controls, kept burning (30-50 px) until the hand has touched them.
                        if (room.FireSources.Count == 0) { new FireSource(new Vector2(reactorItem.WorldPosition.X - 20f, y), room); }
                        foreach (var f in room.FireSources.ToList()) { f.Size = new Vector2(MathHelper.Clamp(f.Size.X, 30f, 50f), f.Size.Y); }
                    }
                    else if (run)
                    {
                        // run: the small flames, kept burning (30-50 px each); the hand at the controls is watched.
                        if (fireRoom.FireSources.Count == 0) { foreach (float x in runXs) { new FireSource(new Vector2(x, y), fireRoom); } }
                        foreach (var f in fireRoom.FireSources.ToList()) { f.Size = new Vector2(MathHelper.Clamp(f.Size.X, 30f, 50f), f.Size.Y); }
                        var hand = DamageControl.ReactorHand(reactorItem);
                        if (s.Runner == null && hand?.SelectedItem == reactorItem) { (s.Runner, s.RunAt) = (hand, at); }
                        if (s.Runner != null && !FireSafety.Exposed(s.Runner) && DamageControl.Need(reactorItem) != DamageControl.ReactorNeed.None &&
                            ((HumanAIController)s.Runner.AIController).ObjectiveManager.CurrentObjective is AIObjectiveFindSafety)
                        {
                            s.Pulled++;
                        }
                    }
                    // Kept growing whoever sprays it (until it's out: then it stays out).
                    else if (!small && grow > 0f && width > 0f)
                    {
                        float least = Math.Min(room.Rect.Width, 40f + grow * (float)at);
                        foreach (var f in room.FireSources.ToList()) { f.Size = new Vector2(Math.Max(f.Size.X, least / Math.Max(1, room.FireSources.Count)), f.Size.Y); }
                    }
                    meter.Sample(0.5f);
                    if (atReactor) { Reactors(s, at, bots, reactorItem, reactor, blast, touchesBefore); }
                    if (s.BlownAt >= 0 && float.IsNaN(s.OverstayAtBlast)) { s.OverstayAtBlast = meter.Overstay; }
                    // touch: the flame at the controls is lit again until the hand has touched them, so it isn't out before that.
                    if (s.OutAt < 0 && !run && !(touch && s.TouchedAt < 0) && !FireSafety.Fires().Any(f => f.Submarine == Submarine.MainSub)) { s.OutAt = at; }
                    if (s.VerdictAt < 0 && FireSafety.Containing(room))
                    {
                        s.VerdictAt = at;
                        s.Verdict = FireSafety.VerdictOf(room);
                        Release();
                    }
                    Contained(s, at, room);
                    bool busy = ManagedBots().Any(c => FireSafety.Exposed(c) || c.Vitality < 0.6f * c.MaxVitality);
                    if (busy || n % 4 == 0)
                    {
                        Log($"情境 burn +{at:0.0}s：火 {Storage.HullName(fireRoom)} {width:0}px（{fireRoom.FireSources.Count} 團）氧氣 {fireRoom.OxygenPercentage:0}%｜" +
                            string.Join("｜", ManagedBots().Select(c => Burnt(c, reactorItem))) + (FireSafety.Containing(room) ? "｜圍堵中" : ""));
                    }
                    bool finished = at >= 120 || (s.OutAt >= 0 && at - s.OutAt >= 10) || (atReactor && !small && s.BlownAt >= 0 && at - s.BlownAt >= 10) ||
                        (touch && at >= 10 && (s.CooledAt >= 0 || s.BlownAt >= 0 || (s.TouchedAt >= 0 && at - s.TouchedAt >= 60) || (s.TouchedAt < 0 && at >= 75))) ||
                        (run && (at >= 45 || (s.RunAt >= 0 && at - s.RunAt >= 10)));
                    if (!finished) { return; }
                    done = true;
                    foreach (var f in Hull.HullList.Where(h => h.Submarine == Submarine.MainSub).SelectMany(h => h.FireSources).ToList()) { f.Remove(); }
                    if (atReactor)
                    {
                        reactor.AutoTemp = true;
                        RestoreDelays(reactor, delays);
                    }
                    Release();
                    FireFighting.Settings.MinTeam = minTeam;
                    Config.Enabled = true;
                    Submarine.LockY = false;
                    s.Flips = FireSafety.Flips - flipsBefore;
                    s.Unreached = DoorControl.Unreached - unreachedBefore;
                    BurnResult(room, parts, meter, s);
                });
            }
        }

        /// <summary>The reactor variants each half second: the touch and the cooling after it, and who is in the blast when it goes off.</summary>
        private static void Reactors(Burn s, double at, List<Character> bots, Item reactorItem, Reactor reactor, float blast, int touchesBefore)
        {
            if (s.TouchedAt < 0 && FireSafety.Touches > touchesBefore) { s.TouchedAt = at; }
            if (s.TouchedAt >= 0 && s.CooledAt < 0)
            {
                if (!float.IsPositiveInfinity(DamageControl.MeltdownSeconds(reactor))) { s.CoolSince = -1; }
                else if (s.CoolSince < 0) { s.CoolSince = at; }
                else if (at - s.CoolSince >= 2.0) { s.CooledAt = s.CoolSince; }
            }
            if (reactorItem.Condition > 0f)
            {
                foreach (var c in bots.Where(c => Vector2.Distance(c.WorldPosition, reactorItem.WorldPosition) < blast)) { s.Cover[c] = Cover(c, reactorItem); }
                return;
            }
            if (s.BlownAt >= 0) { return; }
            s.BlownAt = at;
            s.InBlast = bots.Count(c => Vector2.Distance(c.WorldPosition, reactorItem.WorldPosition) < blast && (s.Cover.TryGetValue(c, out float m) ? m : 1f) >= Bare);
            Log($"情境 burn +{at:0.0}s：反應爐爆炸，範圍 {blast:0}px 內沒牆擋 {s.InBlast} 人", s.InBlast == 0 ? Color.LightGreen : Color.Red);
        }

        /// <summary>After the verdict: the compartment emptied, its doors shut, the link bot out; all along: extinguishers stowed, escapes into a contained compartment.</summary>
        private static void Contained(Burn s, double at, Hull room)
        {
            if (s.VerdictAt >= 0)
            {
                var compartment = FireSafety.Compartment(room);
                bool Inside(Character c) => c.CurrentHull != null && compartment.Contains(c.CurrentHull) && !c.IsDead && !c.IsIncapacitated;
                if (s.EmptyAt < 0 && !ManagedBots().Any(c => Inside(c) && !((HumanAIController)c.AIController).ObjectiveManager.HasOrders())) { s.EmptyAt = at; }
                if (s.LinkBot != null && s.LinkLeftAt < 0 && !compartment.Contains(s.LinkBot.CurrentHull)) { s.LinkLeftAt = at; }
                if (at - s.VerdictAt <= 20.0 && ManagedBots().Any(Meltdown.Evacuating)) { s.BlastEscapes = true; }
                var doors = FireSafety.BoundaryOf(room);
                foreach (var d in doors)
                {
                    // Lost: every button in the flames' reach, or nobody free who gets to it without crossing the compartment.
                    double since = DoorControl.InFlames(d) ? DoorControl.InFlamesSince(d) : DoorControl.CutOffSince(d);
                    if (!double.IsNaN(since)) { s.LostAt[d] = since - s.Start; }
                    else { s.LostAt.Remove(d); }
                }
                if (s.ShutAt < 0 && doors.Any(d => d.IsClosed) && doors.All(d => d.IsClosed || LostEarly(s, d)))
                {
                    s.ShutAt = at;
                    s.AwakeAtShut = Character.CharacterList.Any(Inside);
                }
            }
            foreach (var c in ManagedBots())
            {
                if (FireFighting.Active && Stowing(c)) { if (s.Stowing.Add(c)) { s.Stows++; Log($"量測：{c.Name} 在火還在時把滅火器收起來", Color.Orange); } }
                else { s.Stowing.Remove(c); }
                if (FireSafety.EscapeOf(c) is not AIObjectiveLeaveFire escape) { continue; }
                if (escape.Heading is not Hull to || !FireSafety.ContainedArea.Contains(to)) { s.Heading.Remove(escape); continue; }
                s.Heading[escape] = s.Heading.TryGetValue(escape, out int seen) ? seen + 1 : 1;
                if (s.Heading[escape] >= 2 && s.IntoShut.Add(escape)) { Log($"量測：{c.Name} 撤離往圍堵中的 {Storage.HullName(to)}（{(escape.Evacuating ? "離開隔間" : "撤離")}）", Color.Orange); }
            }
        }

        /// <summary>The result line and its checks (the off run only prints the line).</summary>
        private static void BurnResult(Hull room, string[] parts, Meter meter, Burn s)
        {
            bool reactor = parts.Contains("reactor"), touch = reactor && parts.Contains("touch"), run = reactor && !touch && parts.Contains("run");
            var doors = FireSafety.BoundaryOf(room);
            int inFlames = doors.Count(d => !d.IsClosed && s.LostAt.ContainsKey(d)), open = doors.Count(d => !d.IsClosed);
            var v = s.Verdict;
            string Since(double t) => t < 0 || s.VerdictAt < 0 ? "沒有" : $"+{t - s.VerdictAt:0.0}s";
            pass = fail = 0;
            Log($"情境 burn 結果：{(s.OutAt < 0 ? "沒滅掉" : $"{s.OutAt:0} 秒滅掉")}，門 {doors.Count - open}/{doors.Count} 關（開關在火焰範圍內 {inFlames}）、走不到開關 {s.Unreached} 次｜" +
                $"判定 {(s.VerdictAt < 0 ? "沒有" : $"+{s.VerdictAt:0.0}s {v?.Kind}（{v?.Sprayers} 人噴、目標 {v?.Target}、上限 {v?.Cap}、噴了 {v?.SprayedFor:0.0} 秒）")}、翻轉 {s.Flips} 次、" +
                $"判定後隔間淨空 {Since(s.EmptyAt)}、門關好 {Since(s.ShutAt)}{(s.LinkBot != null ? $"、{s.LinkBot.Name} 離開隔間 {Since(s.LinkLeftAt)}" : "")}｜" +
                $"收起滅火器 {s.Stows} 次、撤離往圍堵中的隔間 {s.IntoShut.Count} 次" +
                (touch ? $"｜接手人{(s.TouchedAt < 0 ? "沒碰到控制台" : $" +{s.TouchedAt:0}s 碰過控制台")}、{(s.CooledAt < 0 ? "沒降回範圍" : $"交給自動控溫後 +{s.CooledAt - s.TouchedAt:0}s 降回範圍（沒熔毀）")}" : "") +
                (run ? $"｜接手人 {s.Runner?.Name ?? "沒有"}{(s.RunAt < 0 ? " 沒走到控制台" : $" +{s.RunAt:0}s 到控制台")}，之後在火外被原版找安全處帶走 {s.Pulled} 次（每 0.5 秒算一次）" : "") +
                (s.BlownAt >= 0 ? $"｜+{s.BlownAt:0}s 爆炸，範圍內沒牆擋 {s.InBlast} 人" : "") + $"｜{meter.Text()}｜{FireSafety.Summary()}");
            if (parts.Contains("off")) { return; }
            Check("沒人被燒倒、最低生命 ≥ 50%、沒有安全網", meter.MinVitality >= 50f && meter.Downed == 0 && meter.NetHits == 0, $"最低 {meter.MinVitality:0}%、倒下 {meter.Downed}、安全網 {meter.NetHits}");
            // touch: the hand is allowed in the flames for the trip (FireSafety.Allow), which the overstay doesn't know.
            // After the reactor has blown the hull is open: a bot fleeing the pressure through the flames isn't the fire rules' doing (run 135).
            float overstay = float.IsNaN(s.OverstayAtBlast) ? meter.Overstay : s.OverstayAtBlast;
            string after = float.IsNaN(s.OverstayAtBlast) || meter.Overstay <= overstay ? "" : $"（爆炸前；爆炸後 {meter.Overstay:+0.0;-0.0} 秒不算）";
            if (!touch) { Check("在火焰範圍內不超時（≤ 0.5 秒）", overstay <= 0.5f, (float.IsNegativeInfinity(overstay) ? "沒進火焰範圍" : $"{overstay:+0.0;-0.0} 秒") + after); }
            Check("滅火↔反應爐 10 秒內最多換 2 次、沒有進火場救人", meter.Swaps10 <= 2 && meter.RescueInFire == 0, $"{meter.Swaps10} 次、{meter.RescueInFire} 次");
            Check("關門的人都走得到開關", s.Unreached == 0, $"{s.Unreached} 次");
            Check("火還在時沒有人把滅火器收起來（0 次）", s.Stows == 0, $"{s.Stows} 次");
            Check("撤離目的地都不在圍堵中的隔間裡（0 次）", s.IntoShut.Count == 0, $"{s.IntoShut.Count} 次");
            if (touch)
            {
                Check("接手人碰過控制台", s.TouchedAt >= 0);
                Check("交給自動控溫後 60 秒內降回範圍、沒有熔毀", s.CooledAt >= 0 && s.BlownAt < 0, s.CooledAt < 0 ? "沒降回範圍" : $"+{s.CooledAt - s.TouchedAt:0} 秒");
            }
            else if (run) { Check("接手人走到控制台、之後沒被原版找安全處帶走", s.RunAt >= 0 && s.Pulled == 0, s.RunAt < 0 ? "沒走到" : $"帶走 {s.Pulled} 次"); }
            else { ContainChecks(parts, s, v, doors, inFlames, open, reactor, Since); }
            Log($"burn：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
        }

        /// <summary>The checks on containing the fire (plain, link, order, reactor without touch or run).</summary>
        private static void ContainChecks(string[] parts, Burn s, (string Kind, int Sprayers, int Target, int Cap, double SprayedFor)? v, List<Door> doors,
            int inFlames, int open, bool reactor, Func<double, string> since)
        {
            if (reactor) { Check("反應爐爆炸時範圍內沒有沒牆擋的人", s.InBlast <= 0, s.BlownAt < 0 ? "沒爆炸" : $"{s.InBlast} 人"); }
            Check("火滅了或判定打不贏", s.OutAt >= 0 || s.VerdictAt >= 0);
            if (s.VerdictAt < 0) { return; }
            Check("判定打不贏時：噴的人 ≥ 目標（或已加派到上限、或少人噴了 10 秒），或門快被火焰範圍蓋住才提前判定", v.HasValue && FairVerdict(v.Value),
                v.HasValue ? $"{v.Value.Kind}：{v.Value.Sprayers} 人、目標 {v.Value.Target}、上限 {v.Value.Cap}、{v.Value.SprayedFor:0.0} 秒" : "沒有紀錄");
            int maxFlips = parts.Contains("order") ? 2 : 1;
            Check($"判定翻轉 ≤ {maxFlips} 次", s.Flips <= maxFlips, $"{s.Flips} 次");
            Check("判定後 10 秒內隔間裡沒有醒著的受管理 bot（有命令的除外）", s.EmptyAt >= 0 && s.EmptyAt - s.VerdictAt <= 10.0, since(s.EmptyAt));
            // Skipped only for doors already lost at the verdict: one lost after it (the evacuation or the closer too slow) is a failure.
            var late = doors.Where(d => !d.IsClosed && s.LostAt.ContainsKey(d) && !LostEarly(s, d)).ToList();
            if (open > 0 && doors.Where(d => !d.IsClosed).All(d => LostEarly(s, d))) { Log($"略過「邊界門 20 秒內關上」：沒關上的 {open} 扇在判定時開關就都在火焰範圍內（或要穿過火場才到得了）", Color.Orange); }
            // The reactor is about to blow: everyone leaves its blast (94) and nobody is sent to a door inside it (run 135: the
            // verdict 16 s before the blast, which then broke two of the three doors).
            else if (reactor && s.BlastEscapes && s.ShutAt < 0) { Log($"略過「邊界門 20 秒內關上」：判定後 20 秒內大家在撤離反應爐的爆炸範圍{(s.BlownAt >= 0 ? $"（+{s.BlownAt:0}s 爆炸）" : "")}，不派人去關門", Color.Orange); }
            else if (doors.Count > 0)
            {
                Check("開關在火焰範圍外的邊界門都在判定後 20 秒內關上", s.ShutAt >= 0 && s.ShutAt - s.VerdictAt <= 20.0,
                    since(s.ShutAt) + string.Concat(late.Select(d => $"；{Doorways.Label(d)} 開關在判定後 {s.LostAt[d] - s.VerdictAt:0.0} 秒才進火焰範圍（或沒有人到得了）")));
            }
            if (s.LinkBot == null) { return; }
            Check("隔壁沒有門的房間的人在判定後 10 秒內離開隔間", s.LinkLeftAt >= 0 && s.LinkLeftAt - s.VerdictAt <= 10.0, $"{s.LinkBot.Name}：{since(s.LinkLeftAt)}");
            if (s.ShutAt >= 0) { Check("最後一扇門關上時隔間裡沒有醒著的人", !s.AwakeAtShut); }
        }

        /// <summary>The door's buttons were all in the flames' reach by the verdict (DoorControl looks once a second): it couldn't be saved by then.</summary>
        private static bool LostEarly(Burn s, Door d) => s.VerdictAt >= 0 && s.LostAt.TryGetValue(d, out double t) && t <= s.VerdictAt + 1.5;

        /// <summary>One bot in the burn log: vitality, burns, in the flames or not, what it is doing.</summary>
        private static string Burnt(Character c, Item reactorItem)
        {
            var ai = (HumanAIController)c.AIController;
            float burn = c.CharacterHealth.GetAfflictionStrengthByType(AfflictionPrefab.BurnType);
            float burning = c.CharacterHealth.GetAfflictionStrengthByIdentifier("burning".ToIdentifier());
            float flee = ai.ObjectiveManager.GetObjective<AIObjectiveFindSafety>()?.Priority ?? 0f;
            string tags = (FireFighting.IsAssigned(c) ? " 滅火班" : "") + (reactorItem != null && DamageControl.ReactorHand(reactorItem) == c ? " 接手" : "") +
                (FireSafety.Escaping(c) ? " 撤離中" : "") + (c.HasEquippedItem(Tags.FireExtinguisher) ? " 拿滅火器" : "");
            return $"{c.Name} {c.Vitality / c.MaxVitality * 100f:0}% 燒傷 {burn:0}+{burning:0} {(FireSafety.Exposed(c) ? "火裡" : "火外")} 逃={flee:0} 安全={ai.CurrentHullSafety:0} " +
                $"做 {Job(c, reactorItem, out _, out _)}{tags}";
        }
    }
}
