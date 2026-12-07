using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The self-test of the emergency repair core: fire safety's and the dispatch's numbers on made-up input, and what the loaded sub says.</summary>
    internal static partial class DevTest
    {
        private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;

        private static void EmergencyChecks()
        {
            // Spraying from outside the flames' reach is possible with vanilla's extinguisher (0.8 × 500 = 400 ≥ 250 + 60). A
            // mod's shorter one (a portable sprinkler, 350) reaches the biggest fires only from inside: the spot is worked out
            // with the tool in hand (FireSafety.Stand), so it is only listed.
            float standoff = FireSafety.Settings.Standoff;
            var tooShort = new List<string>();
            int extinguishers = 0;
            bool vanillaFits = false;
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                var tool = prefab.ConfigElement?.Element?.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("RepairTool", StringComparison.OrdinalIgnoreCase));
                if (tool == null || Number(tool, "extinguishamount") <= 0f) { continue; }
                extinguishers++;
                bool fits = FireSafety.Reach * Number(tool, "range") >= FireSource.MaxDamageRange + standoff;
                if (!fits) { tooShort.Add($"{prefab.Identifier}({Number(tool, "range"):0})"); }
                if (prefab.Identifier == "extinguisher") { vanillaFits = fits; }
            }
            Check("滅火器站位可行（原版滅火器 0.8 × 射程 ≥ 火焰範圍上限 + standoff）", vanillaFits, $"滅火器 {extinguishers} 種");
            if (tooShort.Count > 0) { Log($"射程短、最大的火只能在範圍內噴（照手上的工具算站位）：{string.Join(",", tooShort)}"); }
            if (ItemPrefab.Prefabs.TryGet("divingsuit".ToIdentifier(), out ItemPrefab suit)) { Check("防火係數：潛水衣 0.75", Near(FireSafety.BurnFactor(suit), 0.75f, 0.001f), $"{FireSafety.BurnFactor(suit):0.###}"); }
            if (ItemPrefab.Prefabs.TryGet("wrench".ToIdentifier(), out ItemPrefab wrench)) { Check("防火係數：扳手 1", Near(FireSafety.BurnFactor(wrench), 1f, 0.001f), $"{FireSafety.BurnFactor(wrench):0.###}"); }

            Check("時鐘：FillSeconds(150000, 0, 1500) = 100", Near(DamageControl.FillSeconds(150000f, 0f, 1500f), 100f, 0.01f));
            Check("時鐘：BreachInflow(100, 0.75) = 28125", Near(DamageControl.BreachInflow(100f, 0.75f), 28125f, 0.5f));
            Check("時鐘：SinkBudget(1e6, 50000) = 20000", Near(DamageControl.SinkBudget(1e6f, 50000f), 20000f, 0.5f));
            Check("時鐘：沒有淨進水 = ∞", float.IsPositiveInfinity(DamageControl.FillSeconds(1000f, 0f, 0f)) && float.IsPositiveInfinity(DamageControl.FillSeconds(1000f, 0f, -5f)));
            // Pump.CurrFlow is the absolute flow: the direction comes from FlowPercentage (2.18.0 review: CurrFlow < 0 never held).
            Check("泵浦：抽出 −100%、CurrFlow 8 → 每秒 480", Near(DamageControl.PumpRate(true, false, true, 100f, -100f, 8f), 480f, 0.01f),
                $"{DamageControl.PumpRate(true, false, true, 100f, -100f, 8f):0}");
            Check("泵浦：灌入、關著、沒電、壞掉 → 0", DamageControl.PumpRate(true, false, true, 100f, 100f, 8f) == 0f && DamageControl.PumpRate(false, false, true, 100f, -100f, 8f) == 0f &&
                DamageControl.PumpRate(true, false, false, 100f, -100f, 8f) == 0f && DamageControl.PumpRate(true, false, true, 0f, -100f, 8f) == 0f);
            // Air guarded by power: only those breathing the room's air (no diving gear with a tank) count.
            Check("空氣：600×300 的房間、氧氣 100%、1 人 → 180 秒；沒人呼吸艙內空氣 → ∞",
                Near(DamageControl.AirSeconds(0.7f * 600f * 300f, 1), 180f, 0.5f) && float.IsPositiveInfinity(DamageControl.AirSeconds(126000f, 0)),
                $"{DamageControl.AirSeconds(0.7f * 600f * 300f, 1):0}");

            Check("滅火人數：37px → 1", FireSafety.HandsNeeded(37f, 1, 100f, 60f, 20f) == 1, $"{FireSafety.HandsNeeded(37f, 1, 100f, 60f, 20f)}");
            Check("滅火人數：520px 兩團 → 2", FireSafety.HandsNeeded(520f, 2, 100f, 60f, 20f) == 2, $"{FireSafety.HandsNeeded(520f, 2, 100f, 60f, 20f)}");
            Check("滅火人數：氧氣 5% 的 500px → 1", FireSafety.HandsNeeded(500f, 1, 5f, 60f, 20f) == 1, $"{FireSafety.HandsNeeded(500f, 1, 5f, 60f, 20f)}");
            Check("打得贏：600px、1 人、噴 50 秒", FireSafety.Winnable(600f, 1, 100f, 60f, 1, 50f));
            Check("打不贏：沒有人、只剩 5 秒、滅火器 15/s", !FireSafety.Winnable(600f, 1, 100f, 60f, 0, 50f) && !FireSafety.Winnable(600f, 1, 100f, 60f, 1, 5f) && !FireSafety.Winnable(600f, 1, 100f, 15f, 1, 50f));
            float outSeconds = FireSafety.SecondsOut(250f, 4.72f);
            Check("單位：250px 用 4.72 sim/s 走出去約 0.93 秒（不是 53）", Near(outSeconds, 0.53f + 0.4f, 0.05f), $"{outSeconds:0.00}");
            Check("暴露預算：37px、1 人、生命 90 → 可以", FireSafety.ExposureBudget(37f, 1, 100f, 60f, 1, 1f, 0.3f, 0.3f, 1f, 90f, 60f));
            Check("暴露預算：500px、1 人 → 不行", !FireSafety.ExposureBudget(500f, 1, 100f, 60f, 1, 1f, 0.3f, 0.3f, 1f, 90f, 60f));
            float flood = DamageControl.FillSeconds(2000000f, 0f, DamageControl.BreachInflow(96f, 0.75f));
            Check("危急不膨脹：乾艙 2,000,000、一個全開的牆洞約 74 秒，floodeta 60 時不危急", Near(flood, 74f, 1f) && flood >= DamageControl.Settings.FloodEta, $"{flood:0} 秒");
            Check("activate=0 時時鐘不啟動損管", Dispatch.Settings.Activate > 0f || !Dispatch.Activates, $"activate={Dispatch.Settings.Activate:0}");
            MeltdownChecks();
            BlastChecks();
            SuitRunChecks();
            PlanChecks();
            SealChecks();
            EscapeChecks();
            FireChecks();
        }

        private static float Number(System.Xml.Linq.XElement e, string name) =>
            float.TryParse(e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value,
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 0f;

        /// <summary>Dispatch.Plan on made-up crews and threats (design §5.1, cases a-i).</summary>
        private static void PlanChecks()
        {
            const DamageControl.ThreatKind Pool = DamageControl.ThreatKind.Pool, Power = DamageControl.ThreatKind.Power, Melt = DamageControl.ThreatKind.Meltdown;
            Dispatch.Hand H(string who, bool welds = true, float reactor = 0.5f, bool medic = false) =>
                new Dispatch.Hand { Who = who, Welds = welds, Seal = 0.5f, Medic = medic, Skill = j => reactor };
            Dispatch.Job J(DamageControl.ThreatKind kind, float clock, int hands = 1, float gain = 0f) => new Dispatch.Job { Kind = kind, Clock = clock, Hands = hands, Gain = gain };
            int On(Dictionary<object, Dispatch.Job> plan, Dispatch.Duty duty) => plan.Values.Count(j => j.Duty == duty);
            float h = Dispatch.Settings.Horizon;

            var a = Dispatch.Plan(new List<Dispatch.Job> { J(Pool, 30f, 3), J(Power, 400f) }, new List<Dispatch.Hand> { H("A"), H("B") }, 0, 1, 1, h);
            Check("分派 (a) 破洞 30 秒、電力 400 秒、2 人 → 都補洞", On(a, Dispatch.Duty.Seal) == 2 && On(a, Dispatch.Duty.Power) == 0);
            var b = Dispatch.Plan(new List<Dispatch.Job> { J(Pool, 300f, 3), J(Power, 20f) }, new List<Dispatch.Hand> { H("A", reactor: 0.8f), H("B", reactor: 0.3f) }, 0, 1, 1, h);
            Check("分派 (b) 破洞 300 秒、電力 20 秒 → 反應爐 1 人（技能好的）、1 人補洞", b.TryGetValue("A", out var bA) && bA.Duty == Dispatch.Duty.Power && On(b, Dispatch.Duty.Seal) == 1);
            var c = Dispatch.Plan(new List<Dispatch.Job> { J(Pool, 50f, 1), J(Power, 100f) }, Enumerable.Range(0, 5).Select(i => H($"W{i}")).ToList(), 0, 1, 1, h);
            Check("分派 (c) 5 人、1 個破洞、電力 100 秒 → 1 補洞、1 反應爐、3 人沒工作", On(c, Dispatch.Duty.Seal) == 1 && On(c, Dispatch.Duty.Power) == 1 && c.Count == 2);
            var d = Dispatch.Plan(new List<Dispatch.Job> { J(Power, 10f), J(Melt, 5f), J(Pool, 30f, 2) }, Enumerable.Range(0, 4).Select(i => H($"D{i}")).ToList(), 0, 1, 1, h);
            Check("分派 (d) 反應爐不超過 reactorhands", On(d, Dispatch.Duty.Power) <= 1);
            var e = Dispatch.Plan(new List<Dispatch.Job> { J(Power, 700f), J(Pool, float.PositiveInfinity, 1) }, new List<Dispatch.Hand> { H("A") }, 0, 1, 1, h);
            Check("分派 (e) 破洞 ∞、電力 700 秒（超過 horizon）→ 補洞先", e.TryGetValue("A", out var eA) && eA.Duty == Dispatch.Duty.Seal);
            var f = Dispatch.Plan(new List<Dispatch.Job> { J(Power, 20f) }, new List<Dispatch.Hand> { H("A") }, 1, 1, 1, h);
            Check("分派 (f) 已有玩家/命令 bot 在修反應爐 → 反應爐 0 人", On(f, Dispatch.Duty.Power) == 0);
            var g = Dispatch.Plan(new List<Dispatch.Job> { J(Pool, 30f, 2) }, new List<Dispatch.Hand> { H("M", medic: true), H("A") }, 0, 1, 1, h, urgentPatient: true);
            Check("分派 (g) 有緊急傷患 → 醫師不分派", !g.ContainsKey("M") && g.ContainsKey("A"));
            var big = J(Pool, 50f, 1, gain: 27000f);
            var hh = Dispatch.Plan(new List<Dispatch.Job> { J(Pool, 50f, 1, gain: 2000f), big }, new List<Dispatch.Hand> { H("A") }, 0, 1, 1, h);
            Check("分派 (h) 同樣只剩浮力時鐘：大洞先", hh.TryGetValue("A", out var hA) && hA == big);
            Check("分派 (i) 還有通往乾艙的破洞時，其他維修 ≤ 55", Dispatch.RepairCeiling(57f, 3) <= Config.TopPriority - 4f && Dispatch.RepairCeiling(57f, 0) == 57f,
                $"{Dispatch.RepairCeiling(57f, 3):0.0}");
            // Device jobs only for bots vanilla's repairs would act on (live run 128: the captain at 0.33 got the junction box).
            const DamageControl.ThreatKind Device = DamageControl.ThreatKind.Device;
            Check("損管分派（live 128 艦長）：接線盒成功率 0.33、不是緊急 → 不能派；0.6 → 0.6", Dispatch.RepairChance(0.33f, true, false) == 0f && Dispatch.RepairChance(0.6f, true, false) == 0.6f);
            Check("沒人夠格（緊急搶修）→ 最會的人強修；不在它的維修目標（不知道／別人在修／放棄過）→ 0", Dispatch.RepairChance(0.33f, true, true) > 0f && Dispatch.RepairChance(0.9f, false, false) == 0f);
            float captain = Dispatch.RepairChance(0.33f, true, false);
            var j = Dispatch.Plan(new List<Dispatch.Job> { J(Device, 30f) }, new List<Dispatch.Hand> { H("C", reactor: captain), H("E", reactor: 0.6f) }, 0, 1, 1, h);
            var k = Dispatch.Plan(new List<Dispatch.Job> { J(Device, 30f) }, new List<Dispatch.Hand> { H("C", reactor: captain) }, 0, 1, 1, h);
            Check("分派 (j) 修裝置給成功率夠的工程師、艦長沒有；(k) 只有艦長 → 沒人", j.ContainsKey("E") && !j.ContainsKey("C") && k.Count == 0);
            var device = J(Device, 30f);
            var l = Dispatch.Plan(new List<Dispatch.Job> { device }, new List<Dispatch.Hand> { H("C", reactor: 0f), H("E", reactor: 0.6f) }, 0, 1, 1, h, keep: new Dictionary<object, Dispatch.Job> { ["C"] = device });
            var m = Dispatch.Plan(new List<Dispatch.Job> { J(Device, 30f) }, new List<Dispatch.Hand> { H("C", reactor: Dispatch.RepairChance(0.33f, true, true)) }, 0, 1, 1, h);
            Check("分派 (l) 留著的工作排不上（0）→ 換給工程師；(m) 緊急、只有艦長 → 艦長強修", l.ContainsKey("E") && !l.ContainsKey("C") && m.ContainsKey("C"));
            Check("損管分派：10 秒沒排上 → 改派；有排上或不到 10 秒 → 留著", Dispatch.Stale(false, 0, 10.5, 10f) && !Dispatch.Stale(true, 0, 30, 10f) && !Dispatch.Stale(false, 0, 9, 10f));
            Check("損管分派：保留在 hold 內、或在 margin 內 → 留；都超過 → 換", Dispatch.Keeps(3, 53f, 3f, 10f, 10f) && !Dispatch.Keeps(12, 53f, 3f, 10f, 10f) && Dispatch.Keeps(12, 12f, 3f, 10f, 10f));
            Check("反應爐（live 128 breachorder order）：被命令修理、這次修的是反應爐 → 去拿潛水衣時也算有人；自己走過去的不算",
                Dispatch.OccupiesReactor(false, false, false, true, false) && !Dispatch.OccupiesReactor(false, false, false, false, false));
            Check("反應爐：被命令修理、這次修的是反應爐，但反應爐還能用、要人開或補燃料 → 不佔名額（指定的人照去）",
                !Dispatch.OccupiesReactor(false, false, false, true, true) && Dispatch.OccupiesReactor(false, false, true, false, true));
            Check("補洞：沒有已知破洞、或有一個沒被擱置 → 可以派；全部擱置 → 不派", Dispatch.CanSealAny(0, 0) && !Dispatch.CanSealAny(2, 2) && Dispatch.CanSealAny(2, 1));
            // After damage control (live run 128, breachorder fire: the last breach stayed open under 53 repairs).
            Check("損管解除後：還有通往乾艙的破洞 → 補洞優先（最多 5 分鐘）；封好、平時的破洞、超過 5 分鐘 → 不",
                DamageControl.TailHolds(false, true, 1, 0) && DamageControl.TailHolds(true, false, 1, 100) && !DamageControl.TailHolds(true, false, 0, 10) &&
                !DamageControl.TailHolds(false, false, 3, 0) && !DamageControl.TailHolds(true, false, 1, 301));
            float step = Config.TopPriority - Config.Step;
            Check("損管解除後：補洞 50 → 56、維修 53 照舊、維修 59 → 55、沒破洞時補洞 50、其他 59 照舊",
                Near(Dispatch.TailRank(true, false, 50f, 1), step, 0.01f) && Dispatch.TailRank(false, true, 53f, 1) == 53f && Dispatch.TailRank(false, true, 59f, 1) <= Config.TopPriority - 4f &&
                Dispatch.TailRank(true, false, 50f, 0) == 50f && Dispatch.TailRank(false, false, 59f, 1) == 59f, $"補洞 {Dispatch.TailRank(true, false, 50f, 1):0.0}");
            HarnessChecks();
        }

        /// <summary>The weld watch's and the test harness's own rules (live run 128: a gap stood at for good, the seabed, the safety net).</summary>
        private static void HarnessChecks()
        {
            Check("焊補：15 秒沒進展 → 放下；還沒開始或不到 15 秒 → 不", !WeldWatch.Stalled(double.NaN, 100, 15) && WeldWatch.Stalled(85, 100, 15) && !WeldWatch.Stalled(90, 100, 15));
            Check("焊補：開口小了 0.015 → 有進展；0.005 → 沒有", WeldWatch.Progressed(0.40f, 0.385f) && !WeldWatch.Progressed(0.40f, 0.395f));
            Check("焊補（live 135 high）：距離 221、可及 186、路走完沒在焊 → 搆不到；正在焊卻沒進展、距離 150 → 不算搆不到",
                WeldWatch.OutOfReach(221f, 186f, false) && !WeldWatch.OutOfReach(221f, 186f, true) && !WeldWatch.OutOfReach(150f, 186f, false));
            Check("焊補：放下 1 次 → 還派；2 次、60 秒前 → 3 分鐘內不派；200 秒前 → 再派；隔了 200 秒再放下 → 從 1 算起",
                !TaskSpawner.Held(1, 10.0) && TaskSpawner.Held(2, 60.0) && !TaskSpawner.Held(2, 200.0) && TaskSpawner.Counted(1, 30.0) == 2 && TaskSpawner.Counted(2, 200.0) == 1);
            Check("量測：爆炸在 705／750px、沒牆擋 → 約 6%；隔一道牆（×0.01）→ 不到 0.1%；範圍外 → 0",
                Near(BlastShare(705f, 750f, 1f), 0.06f, 0.001f) && BlastShare(705f, 750f, 0.01f) < 0.001f && BlastShare(800f, 750f, 1f) == 0f);
            Check("量測：速度 Y −3.2 → 0 是撞擊；−0.3 → 0、橫向 1 → 1.2 不是",
                Impacted(new Vector2(0f, -3.2f), Vector2.Zero) && !Impacted(new Vector2(0f, -0.3f), Vector2.Zero) && !Impacted(new Vector2(1f, 0f), new Vector2(1.2f, 0f)));
            Check("安全網：生命 30、上次 20 秒前 → 出手；5 秒前、生命 40 → 不", NetFires(30f, 20.0) && !NetFires(30f, 5.0) && !NetFires(40f, 20.0));
            Check("安全網：K-01 指揮室 23×57 的細長房間不放人；688×304 可以", !NetRoomFits(23f, 57f) && NetRoomFits(688f, 304f));
        }

        /// <summary>With a round: what the clocks and the sub's rooms say (recorded, not judged, where noted).</summary>
        private static void EmergencyRoundChecks(Submarine sub)
        {
            Log($"下沉方向（記錄）：速度 Y {sub.Velocity.Y:0.00} sim/s（負 = 往下）、深度 {sub.RealWorldDepth:0} 公尺、壓壞深度 {sub.RealWorldCrushDepth:0} 公尺｜" +
                $"F2 {DamageControl.Seconds(DamageControl.BuoyancyClock)}、F3 {DamageControl.Seconds(DamageControl.CrushClock)}、淹滿 {DamageControl.Seconds(DamageControl.FloodClock)}");
            var reactor = Item.ItemList.FirstOrDefault(i => i.Submarine == sub && i.GetComponent<Reactor>() != null && !WorldState.IsDecor(i));
            if (reactor != null)
            {
                // reactor.xml: InWater lowers the condition only while above 10 (it still produces at any condition).
                var water = reactor.Prefab.ConfigElement?.Element?.Descendants().Where(e => e.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("type", StringComparison.OrdinalIgnoreCase))?.Value, "InWater", StringComparison.OrdinalIgnoreCase)).ToList();
                string conditions = string.Join(",", water?.SelectMany(e => e.Descendants()).SelectMany(e => e.Attributes()).Where(a => a.Value.Contains("gt")).Select(a => $"{a.Name.LocalName}={a.Value}") ?? Enumerable.Empty<string>());
                Check("反應爐泡水只損壞到 10%", conditions.Contains("gt 10"), conditions);
                var r = reactor.GetComponent<Reactor>();
                Log($"接手不清 LastUser（記錄）：{reactor.Name} 上次使用 {r.LastUser?.Name ?? "無"}、玩家用過 {r.LastUserWasPlayer}；接手時只清「玩家用過」（伺服器沒有玩家，請在遊戲裡確認）");
            }
            var rooms = Hull.HullList.Where(h => h.Submarine == sub).ToList();
            var wet = rooms.Where(h => !DamageControl.MeantDry(h)).ToList();
            Log($"乾艙判斷（記錄）：{rooms.Count} 間，不算乾艙 {wet.Count} 間：{string.Join("、", wet.Select(h => $"{Storage.HullName(h)}（{DamageControl.WetReason(h)}）"))}");
            // A pump pumping out right now counts in its pool (recorded when none is, the rate is checked when one is).
            var pumping = Item.ItemList.Select(i => i.GetComponent<Pump>()).FirstOrDefault(p => p != null && p.Item.Submarine == sub && DamageControl.PumpRate(p) > 0f && DamageControl.MeantDry(p.Item.CurrentHull));
            if (pumping != null)
            {
                Check("抽水中的泵浦算進它那組乾艙", DamageControl.PoolPumped(pumping.Item.CurrentHull) > 0f,
                    $"{pumping.Item.Name} 流量 {pumping.FlowPercentage:0}%、每秒 {DamageControl.PumpRate(pumping):0}，水池 {DamageControl.PoolPumped(pumping.Item.CurrentHull):0}/s");
            }
            else { Log("抽水（記錄）：乾艙裡現在沒有在抽水的泵浦，略過「算進水池」的檢查"); }
            var ballastNamed = rooms.Where(h => (h.RoomName ?? "").Contains("ballast", StringComparison.OrdinalIgnoreCase)).ToList();
            if (ballastNamed.Count > 0) { Check("壓載艙都不算乾艙", ballastNamed.All(h => !DamageControl.MeantDry(h)), string.Join("、", ballastNamed.Select(Storage.HullName))); }
            // A dry room whose pumps only ever pump out (a water detector's bilge pump: Dugong's engine and reactor rooms) stays dry (2.18.0 review).
            var pumps = Item.ItemList.Select(i => i.GetComponent<Pump>()).Where(p => p != null && p.Item.Submarine == sub && p.Item.CurrentHull != null).ToList();
            var bilge = rooms.Where(h => !h.IsWetRoom && pumps.Any(p => p.Item.CurrentHull == h) &&
                pumps.Where(p => p.Item.CurrentHull == h).All(p => !p.TargetLevel.HasValue && !p.Item.HasTag("ballast".ToIdentifier()) && p.FlowPercentage <= 0f)).ToList();
            if (bilge.Count > 0)
            {
                var wrong = bilge.Where(h => !DamageControl.MeantDry(h)).ToList();
                Check("只往外抽的艙底泵（水位偵測器）不讓乾艙變壓載艙", wrong.Count == 0,
                    wrong.Count == 0 ? $"{bilge.Count} 間" : string.Join("、", wrong.Select(h => $"{Storage.HullName(h)}（{DamageControl.WetReason(h)}）")));
            }
            else { Log("艙底泵（記錄）：乾艙裡沒有只往外抽的泵，略過「不變壓載艙」的檢查"); }
        }
    }
}
