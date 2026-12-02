using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Scenarios with hatches and docking shafts.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Two bots pass each other through the hatch of a docking shaft, over and over: how long each trip takes
        /// and how often doors open and close. "hatch off" turns the courtesy off (vanilla) for comparison.
        /// "hatch up": the uppermost shaft instead of the lowest.
        /// </summary>
        private static void HatchScenario(string[] parts)
        {
            bool courtesy = !parts.Skip(2).Contains("off");
            var pairs = Door.DoorList.Where(d => d?.Item != null && d.Item.Submarine == Submarine.MainSub && d.IsHorizontal && d.LinkedGap is { IsRoomToRoom: true })
                .Select(d => (Door: d, Hulls: d.LinkedGap.linkedTo.OfType<Hull>().OrderByDescending(h => h.WorldPosition.Y).ToList()))
                .Where(x => x.Hulls.Count == 2 && x.Hulls.Any(Escort.IsExit)).OrderBy(x => x.Door.Item.WorldPosition.Y).ToList();
            var pair = parts.Skip(2).Contains("up") ? pairs.LastOrDefault() : pairs.FirstOrDefault();
            var bots = ManagedBots().Where(c => !c.IsMedic).Take(2).ToList();
            if (pair.Door == null || bots.Count < 2) { Log("要有對接艙口和兩個 bot", Color.Orange); return; }
            var top = pair.Hulls[0];
            var bottom = pair.Hulls[1];
            Doorways.Settings.Courtesy = courtesy;
            Vector2 Spot(Hull hull) => WayPoint.WayPointList.Where(w => w.CurrentHull == hull && w.SpawnType == SpawnType.Path)
                .OrderBy(w => w.Ladders == null ? 0 : 1).Select(w => (Vector2?)w.WorldPosition).FirstOrDefault() ?? hull.WorldPosition;
            bots[0].TeleportTo(Spot(top));
            bots[1].TeleportTo(Spot(bottom));
            int legs = 0, late = 0, changes = Doorways.Changes;
            double total = 0, worst = 0;
            Log($"情境 hatch（禮讓{(courtesy ? "開" : "關")}）：{Doorways.Label(pair.Door)}，{bots[0].Name} 從 {Storage.HullName(top)} 下去、{bots[1].Name} 從 {Storage.HullName(bottom)} 上來，來回 5 趟");
            void Leg(Character bot, Hull to, int left)
            {
                double began = Timing.TotalTime;
                var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
                var go = new AIObjectiveTestGo(bot, manager, to);
                manager.AddObjective(go);
                void Poll()
                {
                    double took = Timing.TotalTime - began;
                    if (bot.CurrentHull != to && took < 40) { After(0.25, "hatch poll", Poll); return; }
                    manager.Objectives.Remove(go);
                    legs++;
                    total += took;
                    worst = Math.Max(worst, took);
                    if (bot.CurrentHull != to) { late++; Log($"情境 hatch：{bot.Name} 40 秒還沒到 {Storage.HullName(to)}（在 {Storage.HullName(bot.CurrentHull)}）", Color.Orange); }
                    if (left > 1) { Leg(bot, to == top ? bottom : top, left - 1); }
                }
                After(0.25, "hatch poll", Poll);
            }
            After(2, "hatch start", () =>
            {
                changes = Doorways.Changes;
                Leg(bots[0], bottom, 10);
                Leg(bots[1], top, 10);
            });
            double endAt = Timing.TotalTime + 420;
            void Done()
            {
                if (legs < 20 && Timing.TotalTime < endAt) { After(1, "hatch wait", Done); return; }
                Doorways.Settings.Courtesy = true;
                Log($"情境 hatch 結果（禮讓{(courtesy ? "開" : "關")}）：{legs} 趟，平均 {total / Math.Max(legs, 1):0.0} 秒、最久 {worst:0} 秒、沒到 {late} 趟｜門開關 {Doorways.Changes - changes} 次｜{Doorways.Summary()}", late > 0 ? Color.Orange : Color.LightGreen);
            }
            After(5, "hatch wait", Done);
        }

        /// <summary>
        /// Between the outer and the inner hatch of a docking shaft, both shut, and the bot wants in: five times.
        /// "chamber off": vanilla's button choice. Watches the outer hatch too (it must stay shut). "up": the
        /// uppermost shaft instead of the lowest (there the way in is down, in the lowest it's up).
        /// </summary>
        private static void ChamberScenario(string[] parts)
        {
            bool courtesy = !parts.Skip(2).Contains("off");
            bool upper = parts.Skip(2).Contains("up");
            bool Links(WayPoint w, bool sea) => w.linkedTo.OfType<WayPoint>().Any(n => n.ConnectedDoor is Door d && d.IsHorizontal && Doorways.IsWayOut(d) == sea);
            var node = WayPoint.WayPointList.Where(w => w.Submarine == Submarine.MainSub && w.Ladders != null && w.ConnectedDoor == null && Links(w, true) && Links(w, false))
                .OrderBy(w => upper ? -w.WorldPosition.Y : w.WorldPosition.Y).FirstOrDefault();
            var bot = ManagedBots().FirstOrDefault(c => !c.IsMedic);
            if (node == null || bot == null) { Log("要有兩道艙口中間的梯子路點和一個 bot", Color.Orange); return; }
            var outer = node.linkedTo.OfType<WayPoint>().Select(n => n.ConnectedDoor).First(d => d != null && Doorways.IsWayOut(d));
            var inner = node.linkedTo.OfType<WayPoint>().Select(n => n.ConnectedDoor).First(d => d != null && !Doorways.IsWayOut(d));
            // Which way is in: past the inner hatch, away from the chamber.
            int inward = Math.Sign(inner.Item.WorldPosition.Y - node.WorldPosition.Y);
            var goal = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && !Escort.IsExit(h) && (h.WorldPosition.Y - inner.Item.WorldPosition.Y) * inward > 150f)
                .OrderBy(h => Vector2.DistanceSquared(h.WorldPosition, inner.Item.WorldPosition)).First();
            Doorways.Settings.Courtesy = courtesy;
            Log($"情境 chamber（規則{(courtesy ? "開" : "關")}）：{bot.Name} 放在 {Doorways.Label(outer)} 和 {Doorways.Label(inner)} 中間（#{node.ID}），兩道都關著，要去 {Storage.HullName(goal)}，5 次");
            int done = 0, stuck = 0, outerOpened = 0;
            double sum = 0, longest = 0;
            void Trip(int left)
            {
                if (outer.IsOpen) { outer.TrySetState(false, isNetworkMessage: false, sendNetworkMessage: true); }
                if (inner.IsOpen) { inner.TrySetState(false, isNetworkMessage: false, sendNetworkMessage: true); }
                After(3, "chamber start", () =>
                {
                    bot.TeleportTo(node.WorldPosition + new Vector2(0f, 40f));
                    double began = Timing.TotalTime;
                    var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
                    var go = new AIObjectiveTestGo(bot, manager, goal);
                    manager.AddObjective(go);
                    bool wasOpen = false, through = false;
                    void Poll()
                    {
                        double took = Timing.TotalTime - began;
                        if (outer.IsOpen && !wasOpen) { outerOpened++; }
                        wasOpen = outer.IsOpen;
                        // Past the inner hatch, really: a metre beyond it, not bobbing in its opening.
                        through |= (bot.WorldPosition.Y - inner.Item.WorldPosition.Y) * inward > 100f;
                        if (!through && took < 40) { After(0.1, "chamber poll", Poll); return; }
                        manager.Objectives.Remove(go);
                        done++;
                        sum += took;
                        longest = Math.Max(longest, took);
                        if (!through) { stuck++; }
                        Log($"情境 chamber：第 {done} 次{(through ? $" {took:0.0} 秒進船" : " 40 秒還沒進船")}｜{PathInfo(bot)}", through ? Color.White : Color.Orange);
                        if (left > 1) { Trip(left - 1); return; }
                        Doorways.Settings.Courtesy = true;
                        Log($"情境 chamber 結果（規則{(courtesy ? "開" : "關")}）：平均 {sum / done:0.0} 秒、最久 {longest:0} 秒、沒進去 {stuck}/{done} 次、外側艙口被打開 {outerOpened} 次｜{Doorways.Summary()}", stuck > 0 || outerOpened > 0 ? Color.Orange : Color.LightGreen);
                    }
                    Poll();
                });
            }
            Trip(5);
        }

        /// <summary>A way out left open with nobody around (and the sea running in): someone should close it.</summary>
        private static void PatrolScenario(string[] parts)
        {
            var door = Door.DoorList.FirstOrDefault(d => d?.Item != null && d.Item.Submarine == Submarine.MainSub && Doorways.IsWayOut(d) && d.IsClosed && !d.IsBroken);
            if (door == null) { Log("沒有對外的門", Color.Orange); return; }
            door.TrySetState(true, isNetworkMessage: false, sendNetworkMessage: true);
            Log($"情境 patrol：打開 {Doorways.Label(door)}，等人去關");
            for (int sec = 5; sec <= 90; sec += 5)
            {
                int at = sec;
                After(at, "patrol watch", () => Log($"情境 patrol +{at}s：{Doorways.Label(door)} {(door.IsOpen ? "開著" : "關著")}，不關的理由：{Doorways.WhyLeave(door, out _) ?? "（沒有，該關）"}｜{Doorways.Summary()}"));
            }
        }

        /// <summary>A worn hatch to the sea at the top of a docking shaft: fixed without opening and closing hatches over and over.</summary>
        private static void HatchfixScenario(string[] parts)
        {
            Doorways.Settings.Courtesy = !parts.Skip(2).Contains("off");
            var outer = Door.DoorList.Where(d => d?.Item != null && d.Item.Submarine == Submarine.MainSub && Doorways.IsWayOut(d) && d.IsHorizontal)
                .OrderByDescending(d => d.Item.WorldPosition.Y).FirstOrDefault();
            if (outer == null) { Log("沒有對外的艙口", Color.Orange); return; }
            outer.Item.Condition = outer.Item.MaxCondition * 0.45f;
            // The crew knows about it (nobody looks up there by chance).
            Awareness.Settings.Enabled = false;
            Doorways.Trace = true;
            int before = Doorways.Changes;
            bool opened = false;
            Log($"情境 hatchfix（禮讓{(Doorways.Settings.Courtesy ? "開" : "關")}）：{Doorways.Label(outer)} 耐久改成 45%");
            for (int sec = 1; sec <= 120; sec++)
            {
                int at = sec;
                After(at, "hatchfix watch", () =>
                {
                    opened |= outer.IsOpen;
                    if (at % 10 == 0)
                    {
                        var fixer = ManagedBots().FirstOrDefault(c => c.AIController is HumanAIController a && a.ObjectiveManager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).OfType<AIObjectiveRepairItem>().Any(r => r.Item == outer.Item) == true);
                        var fixPath = (fixer?.AIController as HumanAIController)?.PathSteering?.CurrentPath;
                        string fixInfo = fixer == null ? "" : $"，離外側艙口高 {fixer.WorldPosition.Y - outer.Item.WorldPosition.Y:0}，碰得到 {fixer.CanInteractWith(outer.Item, checkLinked: false)}，" +
                            $"做 {string.Join(" > ", ((HumanAIController)fixer.AIController).ObjectiveManager.CurrentObjective.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value))}，" +
                            (fixPath == null ? "沒有路線" : $"路線 {fixPath.CurrentIndex + 1}/{fixPath.Nodes.Count}{(fixPath.Unreachable ? "（走不到）" : "")}{(fixPath.Finished ? "（走完）" : "")} 目前 #{fixPath.CurrentNode?.ID} 高 {(fixPath.CurrentNode?.WorldPosition.Y ?? 0) - outer.Item.WorldPosition.Y:0}");
                        Log($"情境 hatchfix +{at}s：耐久 {outer.Item.ConditionPercentage:0}%｜{(fixer == null ? "沒人在修" : $"{fixer.Name} @{Storage.HullName(fixer.CurrentHull)}{(fixer.IsClimbing ? "（梯子上）" : "")}{fixInfo}")}｜門開關 {Doorways.Changes - before} 次，外側艙口{(opened ? "被打開過" : "一直關著")}");
                    }
                    if (at == 120) { Doorways.Settings.Courtesy = true; Awareness.Settings.Enabled = true; Doorways.Trace = false; Log($"情境 hatchfix 結果：耐久 {outer.Item.ConditionPercentage:0}%，門開關 {Doorways.Changes - before} 次，外側艙口{(opened ? "被打開過" : "一直關著")}｜{Doorways.Summary()}"); }
                });
            }
        }
    }
}
