using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The way home: into the sub from outside, or out of a spot.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// home [up] [off] [trace]: a suited bot in the water outside the lower (up: upper) outer hatch, both hatches
        /// closed, goes to a dry room: five trips, the time until it's past the inner hatch. "off": without the
        /// button checks and closing behind; "plain": all of CWP off; "notrail": only the way-home
        /// steering off. "out": the other way round, from that room after someone out in the water.
        /// </summary>
        private static void Home(bool up, bool off, bool trace, bool plain, bool noTrail, bool outward, bool noSensor)
        {
            var sub = Submarine.MainSub;
            var spawner = Entity.Spawner;
            var bot = ManagedBots().FirstOrDefault(c => !c.IsClimbing && !Escort.IsExit(c.CurrentHull));
            var outer = Door.DoorList.Where(d => d?.Item != null && !d.Item.Removed && d.Item.Submarine == sub && d.IsHorizontal && Doorways.IsWayOut(d))
                .OrderBy(d => up ? -d.Item.WorldPosition.Y : d.Item.WorldPosition.Y).FirstOrDefault();
            var goal = outer == null || bot == null ? null : Hull.HullList.Where(h => h.Submarine == sub && !Escort.IsExit(h) && h.WaterPercentage < 5f && h.Rect.Width > 250)
                .OrderBy(h => Vector2.DistanceSquared(h.WorldPosition, outer.Item.WorldPosition)).FirstOrDefault();
            var leader = ManagedBots().FirstOrDefault(c => c != bot);
            if (goal == null || leader == null || !Prefab("divingsuit", out var suitPrefab) || !Prefab("oxygentank", out var tank)) { Log("要兩個 bot 和對外的艙口", Color.Orange); return; }
            // It follows someone standing in that room (out there anything below an order waits for "find safety").
            if (leader.AIController != null) { leader.AIController.Enabled = false; }
            // The sub drifts: where the room is now.
            Vector2 Room() => new Vector2(goal.WorldPosition.X, goal.WorldRect.Y - goal.WorldRect.Height + 100f);
            Vector2 Sea() => outer.Item.WorldPosition + new Vector2(0f, up ? 500f : -500f);
            leader.GodMode = outward;
            leader.TeleportTo(outward ? Sea() : Room());
            var chamber = outer.LinkedGap.linkedTo.OfType<Hull>().First();
            var inner = Door.DoorList.FirstOrDefault(d => d != outer && d?.Item != null && d.IsHorizontal && d.LinkedGap != null && d.LinkedGap.linkedTo.Contains(chamber));
            Doorways.Settings.Courtesy = Doorways.Settings.CloseBehind = !off;
            Trail.Settings.Enabled = !noTrail;
            Doorways.SensorRule = !noSensor;
            string label = $"{(outward ? " 出船" : "")}{(up ? " 上層" : " 下層")}{(noSensor ? "（對照：感應門規則關）" : "")}{(plain ? "（對照：CWP 全關）" : noTrail ? "（對照：回航路線關）" : off ? "（對照：艙門規則關）" : "")}";
            var results = new List<double>();
            int left = 0;
            // Without one vanilla takes the long way around flooded rooms (and the sea crushes it): a fresh one each trip,
            // whatever it wore before goes.
            void Suit()
            {
                if (bot.AIController != null) { bot.AIController.Enabled = false; }
                if (HumanAIController.HasDivingSuit(bot)) { return; }
                var old = bot.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes);
                if (old != null) { spawner.AddEntityToRemoveQueue(old); }
                After(0.4, "home suit", () => spawner.AddItemToSpawnQueue(suitPrefab, bot.Inventory, onSpawned: s =>
                {
                    if (s.OwnInventory.IsEmpty()) { spawner.AddItemToSpawnQueue(tank, s.OwnInventory); }
                    if (!bot.HasEquippedItem(s)) { bot.Inventory.TryPutItem(s, bot, new List<InvSlotType> { InvSlotType.OuterClothes }); }
                }, slot: InvSlotType.OuterClothes));
            }
            Log($"情境 home{label}：{bot.Name}，外艙口 {Doorways.Label(outer)}、內艙口 {(inner == null ? "沒有" : Doorways.Label(inner))}，過渡艙 {Storage.HullName(chamber)}#{chamber.ID}，目的地 {Storage.HullName(goal)}");
            const int Trips = 5;
            const double Each = 45;
            for (int n = 0; n < Trips; n++)
            {
                int trip = n;
                Order order = null;
                double began = 0;
                bool done = false;
                After(0.2 + n * Each, "home suit up", Suit);
                After(1.6 + n * Each, "home suit up", Suit);
                After(3 + n * Each, "home start", () =>
                {
                    if (bot.AIController != null) { bot.AIController.Enabled = true; }
                    if (!HumanAIController.HasDivingSuit(bot))
                    {
                        Log($"情境 home 第 {trip + 1} 趟：潛水衣沒穿好（外衣欄：{bot.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes)?.Name ?? "空的"}）→ 不測這趟", Color.Orange);
                        return;
                    }
                    if (outer.IsOpen) { outer.TrySetState(false, false, true); }
                    if (inner != null && inner.IsOpen) { inner.TrySetState(false, false, true); }
                    bot.TeleportTo(outward ? Room() : outer.Item.WorldPosition + new Vector2(0f, up ? 350f : -350f));
                    began = Timing.TotalTime;
                    Config.Enabled = !plain;
                    Doorways.Trace = trace && trip == 0;
                    After(1, "home go", () =>
                    {
                        order = EscortOrder("follow".ToIdentifier(), "", leader);
                        bot.SetOrder(order, isNewOrder: true, speak: false);
                    });
                });
                for (int k = 10; k < (Each - 2) * 5; k++)
                {
                    int tick = k;
                    After(3 + n * Each + k * 0.2, "home watch", () =>
                    {
                        float above = bot.WorldPosition.Y - outer.Item.WorldPosition.Y;
                        bool close = Math.Abs(above) < 70f && tick < 100;
                        // Taking long: from now on step by step, whatever was asked for.
                        bool slow = tick >= 75 && began > 0 && !done;
                        if (slow) { Doorways.Trace = true; }
                        if (((trace && trip == 0 && (close || tick % 10 == 0)) || (slow && tick % 5 == 0)) && !done)
                        {
                            Log($"情境 home +{tick / 5f:0.0}s{(bot.IsDead ? "（死了）" : bot.IsIncapacitated ? "（昏迷）" : "")}：{Storage.HullName(bot.CurrentHull)}#{bot.CurrentHull?.ID}，離外艙口 {bot.WorldPosition.Y - outer.Item.WorldPosition.Y:0}，外{(outer.IsOpen ? "開" : "關")} 內{(inner == null ? "-" : inner.IsOpen ? "開" : "關")}，過渡艙水 {chamber.WaterPercentage:0}%，" +
                                $"{(bot.IsClimbing ? "梯子上" : bot.AnimController.InWater ? "水中" : "站著")}，{(HumanAIController.HasDivingSuit(bot) ? "" : "沒穿潛水衣，")}想走 ({bot.AnimController.TargetMovement.X:0.0},{bot.AnimController.TargetMovement.Y:0.0})，" +
                                $"{((HumanAIController)bot.AIController).SteeringManager.GetType().Name}，所在 {bot.Submarine?.Info?.Name ?? "海"}，手扶 {bot.SelectedSecondaryItem?.Name}#{bot.SelectedSecondaryItem?.ID}，{Trail.DebugState(bot)}｜{PathInfo(bot)}");
                        }
                        if (done || began <= 0) { return; }
                        if (outward && !leader.Removed && Vector2.DistanceSquared(leader.WorldPosition, Sea()) > 50f * 50f) { leader.TeleportTo(Sea()); }
                        bool inside = outward ? bot.CurrentHull == null && bot.Submarine == null
                            : bot.CurrentHull != null && bot.CurrentHull != chamber && bot.CurrentHull.Submarine == sub;
                        if (!inside && tick < (Each - 3) * 5) { return; }
                        done = true;
                        double took = Timing.TotalTime - began - 1;
                        results.Add(inside ? took : -1);
                        After(2, "home end", () => { if (order != null) { bot.SetOrder(order.GetDismissal(), isNewOrder: true, speak: false); } });
                        After(1.5, "home doors", () =>
                        {
                            if (outer.IsOpen) { left++; }
                            Log($"情境 home 第 {trip + 1} 趟：{(inside ? $"{took:0.0} 秒{(outward ? "出到船外" : "進到船內")}" : outward ? "沒出到船外" : "沒進到船內")}，之後外艙口{(outer.IsOpen ? "開著" : "關著")}、內艙口{(inner == null ? "沒有" : inner.IsOpen ? "開著" : "關著")}，過渡艙水 {chamber.WaterPercentage:0}%{(bot.IsDead ? "，死了" : bot.IsIncapacitated ? "，昏迷" : "")}");
                            if (trip < Trips - 1) { return; }
                            Doorways.Settings.Courtesy = Doorways.Settings.CloseBehind = true;
                            Doorways.Trace = false;
                            Config.Enabled = Trail.Settings.Enabled = true;
                            leader.GodMode = false;
                            Doorways.SensorRule = true;
                            leader.TeleportTo(Room());
                            if (outward) { bot.TeleportTo(Room()); }
                            if (leader.AIController != null) { leader.AIController.Enabled = true; }
                            var ok = results.Where(r => r >= 0).ToList();
                            Log($"情境 home 結果{label}：{ok.Count}/{results.Count} 趟{(outward ? "出到船外" : "進到船內")}，平均 {(ok.Count == 0 ? 0 : ok.Average()):0.0} 秒、最久 {(ok.Count == 0 ? 0 : ok.Max()):0.0} 秒，之後外艙口沒關 {left} 次");
                        });
                    });
                }
            }
        }

        /// <summary>spot &lt;room&gt; [n] [x] [y]: puts a bot on the room's nth lowest waypoint and sends it to another room: does it get out, and how long does it take?</summary>
        private static void Spot(string[] parts)
        {
            var bot = ManagedBots().FirstOrDefault(c => !c.IsClimbing);
            if (bot == null || parts.Length < 3) { Log("spot <艙室名稱> [第幾低的路點] [x] [y]", Color.Orange); return; }
            float Number(int i) => parts.Length > i && float.TryParse(parts[i], out float v) ? v : 0f;
            var points = WayPoint.WayPointList.Where(w => w.Submarine == Submarine.MainSub && w.CurrentHull != null && w.Ladders == null && Storage.HullName(w.CurrentHull).Contains(parts[2])).OrderBy(w => w.WorldPosition.Y).ToList();
            if (points.Count == 0) { Log($"沒有這個艙室的路點：{parts[2]}", Color.Orange); return; }
            var at = points[Math.Min((int)Number(3), points.Count - 1)];
            ushort id = at.ID;
            Vector2 offset = new Vector2(Number(4), Number(5));
            var goal = Hull.HullList.Where(h => h.Submarine == at.Submarine && h != at.CurrentHull && !Escort.IsExit(h) && h.WaterPercentage < 5f)
                .OrderByDescending(h => Vector2.DistanceSquared(h.WorldPosition, at.WorldPosition)).First();
            bot.TeleportTo(at.WorldPosition + offset);
            var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
            Log($"情境 spot：{bot.Name} 放到路點 #{id}（{Storage.HullName(at.CurrentHull)}，艙室 {at.CurrentHull?.ID} {at.CurrentHull?.Rect}）→ 去 {Storage.HullName(goal)}");
            After(1, "spot go", () =>
            {
                var go = new AIObjectiveGoTo(goal, bot, manager, repeat: false, getDivingGearIfNeeded: false) { SpeakIfFails = false, requiredCondition = () => bot.CurrentHull == goal };
                Executor.Trips.Add(manager, go, new TripInfo(GearKind.Carry, "測試路線", 69f, Cond.None));
            });
            Vector2 start = Vector2.Zero;
            for (int t = 2; t <= 40; t += 2)
            {
                int sec = t;
                After(t, "spot watch", () =>
                {
                    if (sec == 2) { start = bot.WorldPosition; }
                    Vector2 rel = bot.WorldPosition - at.WorldPosition;
                    var anim = bot.AnimController as HumanoidAnimController;
                    Log($"情境 spot +{sec}s：{Storage.HullName(bot.CurrentHull)}（艙室 {bot.CurrentHull?.ID}），離路點 ({rel.X:0},{rel.Y:0})，移動 {Vector2.Distance(start, bot.WorldPosition) / 100f:0.0} 公尺，{(bot.IsClimbing ? "爬梯子" : bot.AnimController.InWater ? "水中" : anim?.Crouching == true ? "蹲著" : "站著")}" +
                        $"，速度 {bot.AnimController.Collider.LinearVelocity.Length():0.0}，想走 ({bot.AnimController.TargetMovement.X:0.0},{bot.AnimController.TargetMovement.Y:0.0})｜{PathInfo(bot)}");
                });
            }
        }
    }
}
