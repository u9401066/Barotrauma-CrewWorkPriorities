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
        /// <summary>
        /// burn [reactor [touch|run]] [grow=px/s] [solo] [order] [mortal] [off]: fires every 200 px along a room's floor, kept
        /// at least 40 + grow × t px wide (default grow=6) whoever sprays them; reactor = in the reactor's room with it
        /// overheating (fire delay 5 s); touch = instead one small flame (30-50 px) at the reactor's controls, everyone
        /// out of the room first, the overheating kept up until the hand has touched the controls (2.18.0 review: vanilla's
        /// go-to refused the unsafe room, touches 0); run = instead two small flames at the far end of the reactor's room,
        /// clear of its controls (the reactor doesn't light any), everyone out first: once at the controls the hand mustn't be
        /// taken away by vanilla's finding safety (2.18.0 review: in the room unsafe for its fire it was, within a second, and
        /// went back once out); solo = a fire team of one; order = one bot ordered to put fires out
        /// (the escape and the wait before going back in still apply); mortal = no safety net (below 35 % the bot is taken
        /// out and healed, with a FAIL line); off = without CWP, for comparison. A door job given up because the bot
        /// couldn't get to the button fails it (2.18.0 review: the room outside, which the flames reach into, was unsafe
        /// for the bot heading for the button there, and vanilla's go-to gave up on it).
        /// </summary>
        private static void BurnScenario(string[] parts)
        {
            var bots = ManagedBots().ToList();
            var reactorItem = ReactorItem();
            var reactor = reactorItem?.GetComponent<Reactor>();
            bool atReactor = parts.Contains("reactor") && reactorItem?.CurrentHull != null;
            var room = atReactor ? reactorItem.CurrentHull
                : Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && !Escort.IsExit(h) && h.FireSources.Count == 0 && h.Rect.Width > 400)
                    .OrderByDescending(h => h.Rect.Width).FirstOrDefault();
            if (room == null || bots.Count < 2 || Extinguishers.Working() < 1) { Log("burn：要有夠寬的乾燥房間、至少 2 個 bot 和 1 支能用的滅火器", Color.Orange); return; }
            bool off = parts.Contains("off"), touch = atReactor && parts.Contains("touch"), run = atReactor && !touch && parts.Contains("run"), small = touch || run;
            float grow = Option(parts, "grow", 6f);
            int touchesBefore = FireSafety.Touches, unreachedBefore = DoorControl.Unreached;
            // run: two flames (30-50 px) at the far end of the room from the reactor, beyond their reach plus the standoff
            // and 50 px from its sides (FireSafety.Clear).
            bool rightEnd = run && reactorItem.WorldPosition.X < room.WorldPosition.X;
            float far = rightEnd ? room.WorldRect.Right - 70f : room.WorldRect.X + 20f, step = rightEnd ? -70f : 70f;
            float clearance = !run ? 0f : rightEnd ? far + step - reactorItem.WorldRect.Right : reactorItem.WorldRect.X - (far + step + 50f);
            if (run && clearance < 250f) { Log($"burn run：反應爐房太窄，火離反應爐只有 {clearance:0}px（要 250）", Color.Orange); return; }
            foreach (var c in bots) { c.GodMode = false; }
            var outside = small ? room.ConnectedGaps.Where(g => g.IsRoomToRoom).SelectMany(g => g.linkedTo).OfType<Hull>().FirstOrDefault(h => h != room && h.FireSources.Count == 0) : null;
            if (small && outside == null) { Log("burn touch/run：反應爐房沒有隔壁房間", Color.Orange); return; }
            if (small) { foreach (var c in bots.Where(c => c.CurrentHull == room)) { c.TeleportTo(outside.WorldPosition); } }
            else if (!bots.Any(c => c.CurrentHull == room)) { bots[0].TeleportTo(room.WorldPosition); }
            if (parts.Contains("solo")) { FireFighting.Settings.MinTeam = 1; }
            if (off) { Config.Enabled = false; }
            float delay = reactor?.FireDelay ?? 0f;
            void Overheat()
            {
                // touch: left to the automatic control once the hand has touched the controls.
                if (!atReactor || reactor == null || (touch && FireSafety.Touches > touchesBefore)) { return; }
                reactor.PowerOn = true;
                reactor.AutoTemp = false;
                reactor.TargetFissionRate = 100f;
                reactor.TargetTurbineOutput = 0f;
            }
            if (atReactor && reactor != null)
            {
                Overheat();
                reactor.FireDelay = run ? 1e6f : 5f;
            }
            var fires = new List<FireSource>();
            float y = room.WorldRect.Y - room.WorldRect.Height + 20f;
            if (touch) { fires.Add(new FireSource(new Vector2(reactorItem.WorldPosition.X - 20f, y), room)); }
            else if (run) { fires.AddRange(new[] { far, far + step }.Select(x => new FireSource(new Vector2(x, y), room))); }
            else { for (float x = room.WorldRect.X + 100f; x < room.WorldRect.Right - 60f; x += 200f) { fires.Add(new FireSource(new Vector2(x, y), room)); } }
            if (parts.Contains("order"))
            {
                var ordered = bots.FirstOrDefault(c => c.CurrentHull != room) ?? bots[0];
                ordered.SetOrder(new Order(OrderPrefab.Prefabs["extinguishfires".ToIdentifier()], null, null, null).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);
                Log($"情境 burn：命令 {ordered.Name} 滅火");
            }
            var meter = new Meter { Reactor = atReactor ? reactorItem : null, Net = !parts.Contains("mortal") };
            Log($"情境 burn（{(atReactor ? "反應爐" : "一般房間")}、每秒長 {grow:0}px{(off ? "、off" : "")}）：{Storage.HullName(room)}（寬 {room.Rect.Width}px）起火 {fires.Count} 處；" +
                $"房裡 {string.Join("、", bots.Where(c => c.CurrentHull == room).Select(c => c.Name))}｜能用的滅火器 {Extinguishers.Working()} 支");
            double started = Timing.TotalTime, outAt = -1, runAt = -1;
            Character runner = null;
            int pulled = 0;
            bool done = false;
            for (int i = 1; i <= 240; i++)
            {
                double at = i / 2.0;
                After(at, "burn watch", () =>
                {
                    if (done) { return; }
                    Overheat();
                    float width = room.FireSources.Sum(f => f.Size.X);
                    // touch: one small flame at the controls, kept burning (30-50 px) until the hand has touched them.
                    if (touch && FireSafety.Touches == touchesBefore)
                    {
                        if (room.FireSources.Count == 0) { new FireSource(new Vector2(reactorItem.WorldPosition.X - 20f, y), room); }
                        foreach (var f in room.FireSources.ToList()) { f.Size = new Vector2(MathHelper.Clamp(f.Size.X, 30f, 50f), f.Size.Y); }
                    }
                    // run: the two small flames at the far end, kept burning (30-50 px each); the hand at the controls is watched.
                    else if (run)
                    {
                        if (room.FireSources.Count == 0) { foreach (float x in new[] { far, far + step }) { new FireSource(new Vector2(x, y), room); } }
                        foreach (var f in room.FireSources.ToList()) { f.Size = new Vector2(MathHelper.Clamp(f.Size.X, 30f, 50f), f.Size.Y); }
                        var hand = DamageControl.ReactorHand(reactorItem);
                        if (runner == null && hand?.SelectedItem == reactorItem) { (runner, runAt) = (hand, at); }
                        if (runner != null && !FireSafety.Exposed(runner) && DamageControl.Need(reactorItem) != DamageControl.ReactorNeed.None &&
                            ((HumanAIController)runner.AIController).ObjectiveManager.CurrentObjective is AIObjectiveFindSafety)
                        {
                            pulled++;
                        }
                    }
                    // Kept growing whoever sprays it (until it's out: then it stays out).
                    else if (!small && grow > 0f && width > 0f)
                    {
                        float least = Math.Min(room.Rect.Width, 40f + grow * (float)at);
                        foreach (var f in room.FireSources.ToList()) { f.Size = new Vector2(Math.Max(f.Size.X, least / Math.Max(1, room.FireSources.Count)), f.Size.Y); }
                    }
                    meter.Sample(0.5f);
                    // touch: the flame at the controls is lit again until the hand has touched them, so it isn't out before that.
                    if (outAt < 0 && !run && !(touch && FireSafety.Touches == touchesBefore) && !FireSafety.Fires().Any(f => f.Submarine == Submarine.MainSub)) { outAt = at; }
                    bool busy = ManagedBots().Any(c => FireSafety.Exposed(c) || c.Vitality < 0.6f * c.MaxVitality);
                    if (busy || i % 4 == 0)
                    {
                        Log($"情境 burn +{at:0.0}s：火 {Storage.HullName(room)} {width:0}px（{room.FireSources.Count} 團）氧氣 {room.OxygenPercentage:0}%｜" +
                            string.Join("｜", ManagedBots().Select(c => Burnt(c, reactorItem))) + (FireSafety.Containing(room) ? "｜圍堵中" : ""));
                    }
                    bool touched = FireSafety.Touches > touchesBefore;
                    bool finished = at >= 120 || (outAt >= 0 && at - outAt >= 10) || (touch && (at >= 60 || touched) && at >= 10) ||
                        (run && (at >= 45 || (runAt >= 0 && at - runAt >= 10)));
                    if (!finished) { return; }
                    done = true;
                    foreach (var f in Hull.HullList.Where(h => h.Submarine == Submarine.MainSub).SelectMany(h => h.FireSources).ToList()) { f.Remove(); }
                    if (atReactor && reactor != null)
                    {
                        reactor.FireDelay = delay;
                        reactor.AutoTemp = true;
                    }
                    FireFighting.Settings.MinTeam = 2;
                    Config.Enabled = true;
                    var doors = room.ConnectedGaps.Where(g => g.ConnectedDoor != null).Select(g => g.ConnectedDoor).ToList();
                    // touch: the hand is allowed in the flames for the trip (FireSafety.Allow), which the overstay doesn't know.
                    int unreached = DoorControl.Unreached - unreachedBefore;
                    bool pass = meter.MinVitality >= 50f && meter.Downed == 0 && meter.NetHits == 0 && (touch || meter.Overstay <= 0.5f) && meter.Swaps10 <= 2 && meter.RescueInFire == 0 &&
                        (touch ? touched : run ? runAt >= 0 && pulled == 0 : outAt >= 0 || doors.All(d => d.IsClosed)) && unreached == 0;
                    if (touch) { Log($"情境 burn touch：接手人{(touched ? "碰過控制台" : "沒碰到控制台（原版走路不進不安全的反應爐房？）")}，交給自動控溫 {FireSafety.Touches - touchesBefore} 次", touched ? Color.LightGreen : Color.Red); }
                    if (run)
                    {
                        Log($"情境 burn run：接手人 {runner?.Name ?? "沒有"}{(runAt < 0 ? " 沒走到控制台" : $" +{runAt:0}s 到控制台")}，之後在火外被原版找安全處帶走 {pulled} 次（每 0.5 秒算一次）",
                            runAt >= 0 && pulled == 0 ? Color.LightGreen : Color.Red);
                    }
                    Log($"情境 burn 結果：{(outAt < 0 ? "沒滅掉" : $"{outAt:0} 秒滅掉")}，門 {doors.Count(d => d.IsClosed)}/{doors.Count} 關、走不到開關 {unreached} 次｜{meter.Text()}｜{FireSafety.Summary()}", pass ? Color.LightGreen : Color.Red);
                });
            }
        }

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
