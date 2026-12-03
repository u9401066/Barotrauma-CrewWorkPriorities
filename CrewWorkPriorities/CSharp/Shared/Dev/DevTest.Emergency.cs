using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Scenarios for the emergency repair core: the reactor blowing up with breaches and fire (meltdown), and the order
    /// of breaches against the reactor without an explosion (breachorder). The user's third sub: with 45 breaches open
    /// and 10 rooms flooded, the engineer went for the reactor (2.17.1's shrinking base looked sealed).
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// meltdown [break|hot] [save] [pin] [smallfire] [flat] [near] [holes=N] [fire] [off] [mortal]: break = the reactor
        /// broken at once (its explosion, as the third sub); hot = a real meltdown run-up of 8 s that nobody can stop
        /// (everyone stays out of the blast: Meltdown); save = the same overheat 90 s from the blast with the controls clear
        /// (the hand cools it in time: passes only with no blast, never past saving, nobody sent out and the hand at the
        /// controls); pin: kept overheating until it blows (the controls do nothing: everyone out); smallfire = 60 s with a
        /// 20 px fire on the controls (touch and go, or at the controls while that's in time and survivable, else out); near:
        /// the bots near the reactor stay there (they have to leave the blast in time). Passes with nobody dead and nobody
        /// within the blast without a wall between them and the reactor when it goes off (vanilla's cover: a bot waiting
        /// behind the reactor room's floor takes a hundredth; break near: it goes off at once, not counted).
        /// </summary>
        private static void MeltdownScenario(string[] parts)
        {
            var reactorItem = ReactorItem();
            var reactor = reactorItem?.GetComponent<Reactor>();
            var bots = ManagedBots().ToList();
            if (reactor == null || bots.Count < 2 || Submarine.MainSub.GodMode || reactorItem.Indestructible || reactorItem.InvulnerableToDamage)
            {
                Log("meltdown：要有可以損壞的反應爐和至少 2 個 bot", Color.Orange);
                return;
            }
            bool save = parts.Contains("save"), hot = save || parts.Contains("hot"), pin = parts.Contains("pin"), smallfire = parts.Contains("smallfire"), off = parts.Contains("off");
            int holes = (int)Option(parts, "holes", hot ? 0 : 3);
            float delay = reactor.MeltdownDelay, fireDelay = reactor.FireDelay;
            var meter = new Meter { Reactor = reactorItem, Net = !parts.Contains("mortal") };
            // Who is within the blast when it goes off with no wall in between (the dead too: the blast kills at once); the
            // cover as it was just before (the blast itself breaks walls).
            float blast = Meltdown.BlastRange(reactorItem.Prefab);
            int inBlast = -1;
            var cover = new Dictionary<Character, float>();
            void Blown(double at)
            {
                var near = bots.Where(c => Vector2.Distance(c.WorldPosition, reactorItem.WorldPosition) < blast).ToList();
                float Of(Character c) => reactorItem.Condition > 0f ? Cover(c, reactorItem) : cover.TryGetValue(c, out float m) ? m : 1f;
                inBlast = near.Count(c => Of(c) >= Bare);
                Log($"情境 meltdown +{at:0}s：爆炸，範圍 {blast:0}px 內 {near.Count} 人、沒有牆擋 {inBlast} 人" +
                    $"{(near.Count > 0 ? "：" + string.Join("、", near.Select(c => $"{c.Name}（{Vector2.Distance(c.WorldPosition, reactorItem.WorldPosition):0}px、遮蔽 ×{Of(c):0.###}{(c.IsDead ? " 已死" : "")}）")) : "")}｜{Meltdown.Summary()}",
                    inBlast == 0 ? Color.LightGreen : Color.Red);
            }
            if (!parts.Contains("near"))
            {
                // The blast (range 750, burn 500) kills anyone next to it, as it killed the player on the third sub.
                var far = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h)).OrderByDescending(h => Vector2.Distance(h.WorldPosition, reactorItem.WorldPosition)).FirstOrDefault();
                foreach (var c in bots.Where(c => Vector2.Distance(c.WorldPosition, reactorItem.WorldPosition) < 1000f && far != null)) { c.TeleportTo(far.WorldPosition); }
            }
            if (parts.Contains("flat")) { Flat(); }
            if (off) { Config.Enabled = false; }
            Log($"情境 meltdown（{(hot ? "hot" : "break")}{(save ? " save" : "")}{(pin ? " pin" : "")}{(smallfire ? " smallfire" : "")}{(off ? " off" : "")}）：{Submarine.MainSub.Info?.Name}，反應爐 {reactorItem.Name} 燃料 {reactor.AvailableFuel:0}，" +
                $"電池 {DamageControl.Battery * 100f:0}%，bot：{string.Join("、", bots.Select(c => $"{c.Name}[{c.Info?.Job?.Prefab.Identifier}]"))}");
            void Overheat()
            {
                reactor.PowerOn = true;
                reactor.AutoTemp = false;
                reactor.TargetFissionRate = 100f;
                reactor.TargetTurbineOutput = 0f;
            }
            After(2, "meltdown start", () =>
            {
                if (hot || smallfire)
                {
                    Overheat();
                    reactor.Temperature = 100f;
                    reactor.MeltdownDelay = smallfire ? 60f : save ? 90f : 8f;
                    reactor.FireDelay = smallfire || save ? 1000f : 3f;
                    if (smallfire) { new FireSource(reactorItem.WorldPosition, reactorItem.CurrentHull); }
                }
                else
                {
                    if (reactor.AvailableFuel <= 1f) { Log("meltdown：燃料 ≤ 1，爆炸不會發生（reactor.xml 的條件）", Color.Orange); }
                    Blown(0);
                    reactorItem.Condition = 0f;
                }
                if (parts.Contains("fire") && reactorItem.CurrentHull is Hull room)
                {
                    new FireSource(new Vector2(room.WorldRect.X + room.WorldRect.Width / 3f, room.WorldRect.Y - room.WorldRect.Height + 20f), room);
                }
            });
            After(3, "meltdown holes", () =>
            {
                var rooms = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && h != reactorItem.CurrentHull && h.WaterPercentage < 10f &&
                    Vector2.Distance(h.WorldPosition, reactorItem.WorldPosition) > 1200f).OrderBy(h => h.ID).Take(holes).ToList();
                foreach (var h in rooms) { Breach(h, 2, 0.9f); }
                Log($"情境 meltdown +1s：破洞 {TrueBreaches()}（乾艙 {TrueBreaches(dry: true)}），反應爐耐久 {reactorItem.ConditionPercentage:0}%，另開破洞的房間：{string.Join("、", rooms.Select(Storage.HullName))}");
            });
            bool reached = false;
            int doomedBefore = Meltdown.DoomedCount, sentBefore = Meltdown.Evacuations;
            for (int i = 6; i <= 480; i++)
            {
                double at = i / 2.0;
                After(at, "meltdown watch", () =>
                {
                    if (pin && reactorItem.Condition > 0f) { Overheat(); }
                    reached |= bots.Any(c => !c.IsDead && c.SelectedItem == reactorItem);
                    if (inBlast < 0 && reactorItem.Condition <= 0f) { Blown(at - 3); }
                    else if (reactorItem.Condition > 0f)
                    {
                        foreach (var c in bots.Where(c => Vector2.Distance(c.WorldPosition, reactorItem.WorldPosition) < blast)) { cover[c] = Cover(c, reactorItem); }
                    }
                    meter.Sample(0.5f);
                    if (at % 5 == 0) { Log($"情境 meltdown +{at - 3:0}s：{Situation(reactorItem)}"); }
                    if (at < 240) { return; }
                    reactor.MeltdownDelay = delay;
                    reactor.FireDelay = fireDelay;
                    Config.Enabled = true;
                    int dead = bots.Count(c => c.IsDead), crushed = bots.Count(c => c.IsDead && c.CauseOfDeath?.Type == CauseOfDeathType.Pressure);
                    bool blastOk = inBlast <= 0 || (!hot && !smallfire && parts.Contains("near"));
                    // Live run 128: no more than a second in a crushing room; with fire on the way out, no going back into the
                    // flames, no turns between the fire escape and the blast escape, and nobody caught by the safety net.
                    bool pass = dead == 0 && blastOk && meter.OnReactorMax <= 1 && (hot || smallfire || parts.Contains("flat") || meter.ReactorFirst <= 0f) && meter.Overstay <= 0.5f &&
                        meter.PressureMax <= 1f && (!smallfire || (meter.Reentries == 0 && meter.BlastFlips <= 1 && meter.NetHits == 0));
                    // save: a reactor that can be saved is saved (2.18.0 review: nothing checked that).
                    bool saved = inBlast < 0 && reactorItem.Condition > 0f && reached && Meltdown.DoomedCount == doomedBefore && Meltdown.Evacuations == sentBefore && float.IsPositiveInfinity(DamageControl.MeltdownSeconds(reactor));
                    if (save) { pass &= saved; }
                    Log($"情境 meltdown 結果：死亡 {dead}（水壓 {crushed}）｜反應爐 {reactorItem.ConditionPercentage:0}%（{(reactor.AutoTemp ? "自動控溫" : "手動")}，{reactor.Temperature:0} 度）｜爆炸時範圍內 {(inBlast < 0 ? "沒爆炸" : $"{inBlast} 人")}｜" +
                        (save ? $"救回來 {(saved ? "是" : "否")}（有人到過控制台 {(reached ? "是" : "否")}、救不回來 {Meltdown.DoomedCount - doomedBefore} 次、撤離 {Meltdown.Evacuations - sentBefore} 人次）｜" : "") + $"{meter.Text()}｜" +
                        $"{Dispatch.Summary()}｜{FireSafety.Summary()}｜{Meltdown.Summary()}｜{SuitRun.Summary()}｜{SelfCare.Summary()}", pass ? Color.LightGreen : Color.Red);
                });
            }
        }

        /// <summary>
        /// breachorder [spread] [flat] [holes=N] [reactor=0|5] [off] [ballast] [nopump] [order] [fire] [single]: breaches
        /// in several rooms, the reactor at 5 % (or broken without its fuel, so it doesn't blow) and a dead junction
        /// box; spread = every dry room but three breached (the moment the old base looked sealed). Passes when nobody
        /// touches the reactor while by the clocks the hull comes first (reactorFirstSec = 0); with order (the engineer
        /// ordered to repair systems, the reactor too) when nobody joins it there and the others weld.
        /// </summary>
        private static void BreachOrderScenario(string[] parts)
        {
            var reactorItem = ReactorItem();
            var reactor = reactorItem?.GetComponent<Reactor>();
            var bots = ManagedBots().ToList();
            if (reactor == null || bots.Count < 2 || Submarine.MainSub.GodMode) { Log("breachorder：要有反應爐和至少 2 個 bot", Color.Orange); return; }
            bool ballast = parts.Contains("ballast"), single = parts.Contains("single"), off = parts.Contains("off");
            var meter = new Meter { Reactor = reactorItem };
            var dry = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && h.WaterPercentage < 10f && !Escort.IsExit(h)).OrderBy(h => h.ID).ToList();
            int holes = single ? 1 : (int)Option(parts, "holes", 4);
            var rooms = parts.Contains("spread") ? dry.Skip(3).ToList() : dry.Where((h, i) => i % Math.Max(1, dry.Count / Math.Max(1, holes)) == 0).Take(holes).ToList();
            if (ballast) { rooms = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && !DamageControl.MeantDry(h) && !Escort.IsExit(h)).Take(1).ToList(); }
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
            // The fill-up model (Gap: 500 × size × open² per second) against the real time, per breached room (ttfError).
            var predicted = new Dictionary<Hull, (double At, float Seconds)>();
            var errors = new List<float>();
            After(3, "breachorder holes", () =>
            {
                foreach (var h in rooms) { made.AddRange(Breach(h, ballast ? 2 : 1, 0.9f)); }
                foreach (var h in rooms)
                {
                    float inflow = made.Where(g => g.linkedTo.Contains(h)).Sum(g => DamageControl.BreachInflow(g.Size, g.Open));
                    if (inflow > 0f) { predicted[h] = (Timing.TotalTime, DamageControl.FillSeconds(h.Volume, h.WaterVolume, inflow)); }
                }
                if (parts.Contains("fire") && rooms.FirstOrDefault() is Hull burning)
                {
                    new FireSource(new Vector2(burning.WorldRect.X + burning.WorldRect.Width / 2f, burning.WorldRect.Y - burning.WorldRect.Height + 20f), burning);
                }
                Log($"情境 breachorder{(off ? " off" : "")}：破洞 {made.Count}（乾艙 {TrueBreaches(dry: true)}）在 {string.Join("、", rooms.Select(Storage.HullName))}；反應爐 {reactorItem.ConditionPercentage:0}%，電池 {DamageControl.Battery * 100f:0}%");
            });
            int maxLevel = 0;
            bool everActive = false;
            for (int t = 4; t <= 154; t++)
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
                    if (made.Any(g => g.Removed) || at % 5 == 0)
                    {
                        Log($"情境 breachorder +{at - 3}s：{Situation(reactorItem)}｜知道的破洞 {DamageControl.Breaches}／實際 {TrueBreaches()}");
                    }
                    if (at < 154) { return; }
                    Config.Enabled = true;
                    bool pass = single ? maxLevel <= 1 : ballast ? maxLevel <= 1
                        : meter.ReactorFirst <= 0f && meter.OnReactorMax <= 1 && (meter.Ordered.Count == 0 || meter.FirstWeld >= 0);
                    string ttf = errors.Count == 0 ? "沒有房間淹滿" : $"{errors.Count} 間淹滿，平均誤差 {errors.Average() * 100f:0}%（≤ 30% 算準）";
                    Log($"情境 breachorder 結果：{meter.Text()}｜損管{(everActive ? "啟動過" : "沒啟動")}、危急等級最高 {maxLevel}｜淹滿模型 {ttf}｜{Dispatch.Summary()}", pass ? Color.LightGreen : Color.Red);
                });
            }
        }

        /// <summary>A wall (or shut door) takes the blast when vanilla's cover multiplier is below this (× 0.01 each intact one, × 0.1 leaking).</summary>
        private const float Bare = 0.05f;

        /// <summary>What vanilla lets through of a blast at the reactor to the bot (Explosion.GetObstacleDamageMultiplier, as DamageCharacters calls it).</summary>
        private static float Cover(Character c, Item reactor)
        {
            var at = reactor.WorldPosition;
            if (c.Submarine != null) { at -= c.Submarine.Position; }
            return Explosion.GetObstacleDamageMultiplier(ConvertUnits.ToSimUnits(at), reactor.WorldPosition, c.SimPosition);
        }

        /// <summary>The batteries at 5 % (no reactor power: 2.17.1's "reactor urgent").</summary>
        private static void Flat()
        {
            foreach (var item in Item.ItemList.Where(i => i.Submarine == Submarine.MainSub))
            {
                if (item.GetComponent<PowerContainer>() is PowerContainer battery) { battery.Charge = battery.GetCapacity() * 0.05f; }
            }
        }

        private static string Situation(Item reactorItem)
        {
            var reactor = reactorItem.GetComponent<Reactor>();
            var bots = ManagedBots().Select(c => $"{c.Name} {Job(c, reactorItem, out _, out _)} {c.Vitality / c.MaxVitality * 100f:0}%@{Storage.HullName(c.CurrentHull)}{Suitless(c)}");
            return $"損管 {(DamageControl.Active ? $"等級 {DamageControl.Level}" : "否")}、破洞 {TrueBreaches(dry: true)}、淹水過半 {Hull.HullList.Count(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && h.WaterPercentage > 50f)} 間、" +
                $"F2 {DamageControl.Seconds(DamageControl.BuoyancyClock)}、電力 {DamageControl.Seconds(DamageControl.GuardedClock)}｜反應爐 {reactorItem.ConditionPercentage:0}% {reactor.Temperature:0}度 接手 {DamageControl.ReactorHand(reactorItem)?.Name ?? "無"}｜" +
                $"{(Dispatch.Stage.Length > 0 ? Dispatch.Stage + "｜" : "")}{string.Join("；", bots)}{Pressures()}";
        }

        /// <summary>For a bot without a suit: its room's water and pressure, its pressure clock and the suit run's plan (live run 128 had none of it).</summary>
        private static string Suitless(Character c)
        {
            if (c.IsProtectedFromPressure || c.CurrentHull is not Hull h) { return ""; }
            string plan = SuitRun.Describe(c);
            return $"（沒潛水衣：水 {h.WaterPercentage:0}%、壓力 {h.LethalPressure:0}{(c.PressureTimer > 0f ? $"、水壓計時 {c.PressureTimer:0}%" : "")}{(plan.Length > 0 ? "、" + plan : "")}）";
        }

        /// <summary>The rooms of our sub with any pressure, as pressure/water %.</summary>
        private static string Pressures()
        {
            var rooms = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && h.LethalPressure > 0f).OrderByDescending(h => h.LethalPressure).Select(h => $"{Storage.HullName(h)} {h.LethalPressure:0}/{h.WaterPercentage:0}%").ToList();
            return rooms.Count == 0 ? "" : $"｜水壓：{string.Join("、", rooms)}";
        }
    }
}
