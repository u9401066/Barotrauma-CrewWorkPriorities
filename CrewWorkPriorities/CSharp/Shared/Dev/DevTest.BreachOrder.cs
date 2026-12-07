using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The order of breaches against the reactor without an explosion (breachorder; the user's third sub: with 45 breaches
    /// open and 10 rooms flooded, the engineer went for the reactor), the tail after damage control and a breach out of
    /// the welders' reach (live run 128, breachorder fire).
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// breachorder [spread] [flat] [holes=N] [reactor=0|5] [off] [ballast] [nopump] [order] [fire] [single] [tail] [high]
        /// [sink] [blast]: breaches in several rooms, the reactor at 5 % (or broken without its fuel, so it doesn't blow) and a dead
        /// junction box; spread = every dry room but three breached (the moment the old base looked sealed). Passes when
        /// nobody touches the reactor while by the clocks the hull comes first (reactorFirstSec = 0; a job only the
        /// dispatch's hold keeps is counted apart); with order (the engineer ordered to repair systems, the reactor too) when
        /// nobody joins it there and the others weld. tail: 3 holes; when damage control is about to end with them sealed,
        /// one more within a welder's reach: damage control ends with it open, and sealing it has to stay ahead of the
        /// routine repairs until it is sealed (within 60 s). high: a hole high in the tallest dry room's wall, beyond the
        /// welders' reach, and 2 normal ones: the high one has to be put down within 18 s of a welder getting near (not
        /// stood at for good), held after two tries with a call for help, and the others sealed. The sub's depth is held
        /// unless sink (live run 128: it sank onto the seabed, 2 → 21 breaches). cwp:fixall puts the sub right again.
        /// The holes open without vanilla's wall burst unless blast (live run 135: spread's 14 bursts at once cut a bot to
        /// 32 % before anything had started), and no higher than a welder reaches from the floor (the reactor room's
        /// ceiling, 361 px up against a reach of 324, was never sealed in "fire" and "order"; that is what high tests).
        /// "ballast threat [outside]" and "crowd" are the seal guard's runs (<see cref="BreachGuardScenario"/>).
        /// </summary>
        private static void BreachOrderScenario(string[] parts)
        {
            // The seal guard's own runs (DevTest.BreachGuard.cs).
            if (parts.Contains("threat") || parts.Contains("crowd"))
            {
                BreachGuardScenario(parts);
                return;
            }
            var reactorItem = ReactorItem();
            var reactor = reactorItem?.GetComponent<Reactor>();
            var bots = ManagedBots().ToList();
            if (reactor == null || bots.Count < 2 || Submarine.MainSub.GodMode) { Log("breachorder：要有反應爐和至少 2 個 bot", Color.Orange); return; }
            bool ballast = parts.Contains("ballast"), single = parts.Contains("single"), off = parts.Contains("off"), tail = parts.Contains("tail"), high = parts.Contains("high");
            var meter = new Meter { Reactor = reactorItem };
            var dry = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && h.WaterPercentage < 10f && !Escort.IsExit(h)).OrderBy(h => h.ID).ToList();
            int holes = single ? 1 : high ? 2 : (int)Option(parts, "holes", tail ? 3 : 4);
            var rooms = parts.Contains("spread") ? dry.Skip(3).ToList() : dry.Where((h, i) => i % Math.Max(1, dry.Count / Math.Max(1, holes)) == 0).Take(holes).ToList();
            if (ballast) { rooms = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && !DamageControl.MeantDry(h) && !Escort.IsExit(h)).Take(1).ToList(); }
            // high: the tallest dry room's wall above where a welder reaches standing on its floor.
            var welder = bots.FirstOrDefault(c => c.CurrentHull != null && !c.IsIncapacitated);
            float reach = WelderReach(welder), aim = welder == null ? 0f : welder.AnimController.AimSourceWorldPos.Y - (welder.CurrentHull.WorldRect.Y - welder.CurrentHull.WorldRect.Height);
            var tall = high ? dry.Where(h => !rooms.Contains(h)).OrderByDescending(h => h.Rect.Height).FirstOrDefault() : null;
            if (high && (tall == null || reach <= 0f || tall.Rect.Height - aim <= reach))
            {
                Log($"breachorder high：沒有搆不到的牆（不確定，略過）｜最高的乾艙 {Storage.HullName(tall)} 高 {tall?.Rect.Height ?? 0}px、瞄準高度 {aim:0}px、焊槍可及 {reach:0}px", Color.Orange);
                return;
            }
            LockSub(parts);
            if (off) { Config.Enabled = false; }
            if (parts.Contains("flat")) { Flat(); }
            if (!ballast && !single)
            {
                if (Option(parts, "reactor", 5f) <= 0f)
                {
                    // Without fuel the broken reactor doesn't blow (reactor.xml: AvailableFuel gt 1).
                    foreach (var rod in reactorItem.OwnInventory?.AllItems.ToList() ?? new List<Item>()) { Entity.Spawner.AddItemToRemoveQueue(rod); }
                    After(2, "breachorder reactor", () => reactorItem.Condition = 0f);
                }
                else { reactorItem.Condition = reactorItem.MaxCondition * 0.05f; }
                var box = Item.ItemList.FirstOrDefault(i => i.Submarine == Submarine.MainSub && i.GetComponent<PowerTransfer>() != null && i.Repairables.Any() && i.GetComponent<Reactor>() == null);
                if (box != null) { box.Condition = 0f; }
            }
            if (parts.Contains("nopump"))
            {
                foreach (var pump in Item.ItemList.Where(i => i.Submarine == Submarine.MainSub && i.GetComponent<Pump>() != null).ToList()) { pump.Condition = 0f; }
            }
            if (parts.Contains("order"))
            {
                var engineer = bots.OrderByDescending(c => reactor.DegreeOfSuccess(c)).First();
                engineer.SetOrder(new Order(OrderPrefab.Prefabs["repairsystems".ToIdentifier()], null, null, null).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);
                meter.Ordered.Add(engineer);
                Log($"情境 breachorder：命令 {engineer.Name} 修理系統（含反應爐）");
            }
            var made = new List<Barotrauma.Gap>();
            Barotrauma.Gap extra = null;
            // The fill-up model (Gap: 500 × size × open² per second) against the real time, per breached room (ttfError).
            var predicted = new Dictionary<Hull, (double At, float Seconds)>();
            var errors = new List<float>();
            After(3, "breachorder holes", () =>
            {
                float within = reach > 0f ? aim + reach - 30f : float.PositiveInfinity;
                foreach (var h in rooms) { made.AddRange(Breach(h, ballast ? 2 : 1, 0.9f, explode: parts.Contains("blast"), below: within)); }
                if (high && BreachHigh(tall, aim + reach) is Barotrauma.Gap up) { made.Add(extra = up); }
                foreach (var h in rooms)
                {
                    float inflow = made.Where(g => g.linkedTo.Contains(h)).Sum(g => DamageControl.BreachInflow(g.Size, g.Open));
                    if (inflow > 0f) { predicted[h] = (Timing.TotalTime, DamageControl.FillSeconds(h.Volume, h.WaterVolume, inflow)); }
                }
                if (parts.Contains("fire") && rooms.FirstOrDefault() is Hull burning)
                {
                    new FireSource(new Vector2(burning.WorldRect.X + burning.WorldRect.Width / 2f, burning.WorldRect.Y - burning.WorldRect.Height + 20f), burning);
                }
                Log($"情境 breachorder{(off ? " off" : "")}：破洞 {made.Count}（乾艙 {TrueBreaches(dry: true)}）在 {string.Join("、", rooms.Select(Storage.HullName))}；反應爐 {reactorItem.ConditionPercentage:0}%，電池 {DamageControl.Battery * 100f:0}%" +
                    (high ? $"｜高處破洞 {(extra == null ? "開不出來" : $"{Storage.HullName(tall)} 離地板 {extra.WorldPosition.Y - (tall.WorldRect.Y - tall.WorldRect.Height):0}px（瞄準高度 {aim:0} + 焊槍可及 {reach:0}）")}" : ""));
            });
            int maxLevel = 0, end = tail ? 214 : 154;
            bool everActive = false;
            double tailAt = -1, tailSealed = -1, nearAt = -1, stallAt = -1;
            for (int t = 4; t <= end; t++)
            {
                int at = t;
                After(at, "breachorder watch", () =>
                {
                    meter.Sample(1f);
                    foreach (var h in predicted.Keys.ToList())
                    {
                        if (h.WaterPercentage < 98f) { continue; }
                        float actual = (float)(Timing.TotalTime - predicted[h].At);
                        errors.Add(Math.Abs(predicted[h].Seconds - actual) / Math.Max(1f, actual));
                        Log($"情境 breachorder：{Storage.HullName(h)} 淹滿，預測 {predicted[h].Seconds:0} 秒、實際 {actual:0} 秒");
                        predicted.Remove(h);
                    }
                    maxLevel = Math.Max(maxLevel, DamageControl.Level);
                    everActive |= DamageControl.Active;
                    // tail: one more hole within reach when damage control is about to end with the others sealed.
                    if (tail && extra == null && everActive && DamageControl.Active && DamageControl.ActiveLeft <= 12 && TrueBreaches(dry: true) == 0)
                    {
                        var free = dry.Where(h => !rooms.Contains(h)).OrderByDescending(h => h.Rect.Width).ToList();
                        extra = free.Select(h => Breach(h, 1, 0.9f, explode: false, below: 150f).FirstOrDefault()).FirstOrDefault(g => g != null);
                        if (extra != null) { made.Add(extra); }
                        Log($"情境 breachorder tail +{at - 3}s：損管還有 {DamageControl.ActiveLeft:0} 秒解除 → 再開一個破洞：{(extra == null ? "開不出來" : Storage.HullName(extra.linkedTo.OfType<Hull>().FirstOrDefault()))}");
                    }
                    if (tailAt < 0 && !DamageControl.Active && DamageControl.SealTail) { tailAt = at; }
                    if (tailAt >= 0 && tailSealed < 0 && TrueBreaches(dry: true) == 0) { tailSealed = at; }
                    if (high && extra != null && stallAt < 0)
                    {
                        // The stretch that ends in the first put-down: near and on it without a break (run 135: a welder near at
                        // +8 s left for a suit, and its 15 s under the hole were counted from then).
                        if (WeldWatch.StallsAt(extra) > 0) { stallAt = at; }
                        else if (!bots.Any(c => Welds(c, extra, out float d) && d <= 2f * WelderReach(c))) { nearAt = -1; }
                        else if (nearAt < 0) { nearAt = at; }
                    }
                    if (made.Any(g => g.Removed) || at % 5 == 0)
                    {
                        Log($"情境 breachorder +{at - 3}s：{Situation(reactorItem)}｜知道的破洞 {DamageControl.Breaches}／實際 {TrueBreaches()}{(DamageControl.SealTail ? "｜損管解除後補洞優先中" : "")}");
                    }
                    if (at < end) { return; }
                    Config.Enabled = true;
                    Submarine.LockY = false;
                    // The ordered repairer and the hand that runs the reactor for it are two by design (Dispatch.OccupiesReactor).
                    bool ok = single ? maxLevel <= 1 : ballast ? maxLevel <= 1
                        : meter.ReactorFirst <= 0f && meter.OnReactorMax <= 1 + Math.Min(1, meter.OrderedMax) && (meter.Ordered.Count == 0 || meter.FirstWeld >= 0);
                    string ttf = errors.Count == 0 ? "沒有房間淹滿" : $"{errors.Count} 間淹滿，平均誤差 {errors.Average() * 100f:0}%（≤ 30% 算準）";
                    Log($"情境 breachorder 結果：{meter.Text()}｜損管{(everActive ? "啟動過" : "沒啟動")}、危急等級最高 {maxLevel}｜淹滿模型 {ttf}｜{Dispatch.Summary()}", ok ? Color.LightGreen : Color.Red);
                    if (off || (!tail && !high)) { return; }
                    pass = fail = 0;
                    if (tail) { TailChecks(meter, tailAt, tailSealed, extra); }
                    if (high) { HighChecks(meter, bots, made, extra, nearAt, stallAt); }
                    Log($"breachorder：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
                });
            }
        }

        /// <summary>breachorder tail: the tail came, no repair went ahead of the leaks in it, and the hole was sealed within 60 s.</summary>
        private static void TailChecks(Meter meter, double tailAt, double tailSealed, Barotrauma.Gap extra)
        {
            if (extra == null || tailAt < 0) { Log($"breachorder tail：損管解除時沒有破洞（{(extra == null ? "沒開出破洞" : "解除前就封好了")}，不確定）", Color.Orange); return; }
            Check("尾段出現（損管解除時還有破洞）", meter.TailSeconds > 0f, $"{meter.TailSeconds:0} 秒");
            Check("尾段補洞沒被維修搶先（0 次）", meter.TailInversions == 0, $"{meter.TailInversions} 次");
            if (WeldWatch.StallsAt(extra) > 0) { Log("breachorder tail：那個破洞焊不到被放下過（60 秒內封好：不確定）", Color.Orange); return; }
            Check("尾段 60 秒內封好", tailSealed >= 0 && tailSealed - tailAt <= 60, tailSealed < 0 ? "沒封好" : $"{tailSealed - tailAt:0} 秒");
        }

        /// <summary>breachorder high: the out-of-reach hole put down in time, nobody stood at a gap for good, held after two tries, the rest sealed.</summary>
        private static void HighChecks(Meter meter, List<Character> bots, List<Barotrauma.Gap> made, Barotrauma.Gap extra, double nearAt, double stallAt)
        {
            if (extra == null) { Log("breachorder high：高處破洞開不出來（不確定）", Color.Orange); return; }
            if (!ShipFacts.IsBreach(extra) && WeldWatch.StallsAt(extra) == 0) { Log("breachorder high：高處破洞焊得到（不確定）", Color.Orange); return; }
            Check("搆不到的破洞 18 秒內被放下", stallAt >= 0 && nearAt >= 0 && stallAt - nearAt <= 18, $"靠近 {(nearAt < 0 ? "沒有" : $"+{nearAt - 3:0}s")}、放下 {(stallAt < 0 ? "沒有" : $"+{stallAt - 3:0}s")}");
            Check("沒有人對同一個破洞 20 秒以上沒進展", meter.WeldStallMax <= 20f, $"最久 {meter.WeldStallMax:0} 秒");
            Check("放下兩次後 3 分鐘不再派同一人", bots.Any(c => TaskSpawner.LeakHeld(c, extra)));
            Check("其他破洞都封好", made.Where(g => g != extra).All(g => g.Removed || !ShipFacts.IsBreach(g)), $"還有 {made.Count(g => g != extra && !g.Removed && ShipFacts.IsBreach(g))} 個");
        }

        /// <summary>The bot is on its way to weld that gap, and how far its aim is from it.</summary>
        private static bool Welds(Character c, Barotrauma.Gap gap, out float distance)
        {
            distance = Vector2.Distance(gap.WorldPosition, c.AnimController.AimSourceWorldPos);
            var chain = ((HumanAIController)c.AIController).ObjectiveManager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true);
            return chain != null && chain.OfType<AIObjectiveFixLeak>().Any(f => f.Leak == gap);
        }

        /// <summary>How far a welding tool aboard reaches for this bot (RepairTool.CalculateReach; 0: none).</summary>
        private static float WelderReach(Character c)
        {
            if (c == null) { return 0f; }
            var tool = (c.Inventory?.FindItemByTag("weldingequipment".ToIdentifier(), recursive: true) ??
                Item.ItemList.FirstOrDefault(i => !i.Removed && i.Submarine == Submarine.MainSub && i.HasTag("weldingequipment".ToIdentifier())))?.GetComponent<RepairTool>();
            return tool?.CalculateReach(c) ?? 0f;
        }

        /// <summary>A quiet hole to the sea in the highest wall section of the room above <paramref name="minHeight"/> px over its floor (null: none).</summary>
        private static Barotrauma.Gap BreachHigh(Hull hull, float minHeight)
        {
            var box = hull.WorldRect;
            var sections = Structure.WallList.Where(w => w.Submarine == hull.Submarine && w.HasBody && !w.IsPlatform && !w.Indestructible)
                .SelectMany(w => Enumerable.Range(0, w.SectionCount).Select(i => (Wall: w, Index: i, At: w.SectionPosition(i, world: true))))
                .Where(s => !s.Wall.SectionIsLeaking(s.Index) && s.At.X >= box.X - 80 && s.At.X <= box.Right + 80 && s.At.Y <= box.Y + 80 && s.At.Y - (box.Y - box.Height) > minHeight)
                .OrderByDescending(s => s.At.Y).ToList();
            foreach (var (wall, i, _) in sections)
            {
                wall.SetDamage(i, wall.SectionDamage(i) + wall.MaxHealth * 0.9f, createExplosionEffect: false);
                var gap = Barotrauma.Gap.GapList.FirstOrDefault(g => g.ConnectedWall == wall && ShipFacts.IsBreach(g) && g.linkedTo.Contains(hull));
                if (gap != null) { return gap; }
                wall.SetDamage(i, 0f);
            }
            return null;
        }
    }
}
