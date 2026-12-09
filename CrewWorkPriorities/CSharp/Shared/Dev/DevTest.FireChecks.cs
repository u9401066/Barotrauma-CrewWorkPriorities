using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test of the "can't win, shut it in" rules (live run 128: decided on one sprayer, flipped eleven times, the
    /// door never shut, extinguishers stowed during the fire): the measurement, the call, the hold, the door deadline, who
    /// still gets out of a compartment, and keeping the extinguisher.
    /// </summary>
    internal static partial class DevTest
    {
        private static void FireChecks()
        {
            const FireSafety.Call Measure = FireSafety.Call.Measure, Escalate = FireSafety.Call.Escalate, Lose = FireSafety.Call.Lose;
            var room = new List<(float, float)> { (0f, 200f) };
            float apart = FireSafety.Covered(new[] { (0f, 60f), (50f, 120f) }, room), merged = FireSafety.Covered(new[] { (0f, 120f) }, room);
            Check("火場量測：[0,60]+[50,120] 和合併後的 [0,120] 都蓋住 120px（原版合併火焰不算變大）", Near(apart, 120f, 0.01f) && Near(merged, 120f, 0.01f), $"{apart:0}／{merged:0}");
            var span = FireSafety.Span(300f, 250f, 500f);
            float behind = FireSafety.Covered(new[] { (400f, 450f) }, new List<(float, float)> { span }), ahead = FireSafety.Covered(new[] { (100f, 150f) }, new List<(float, float)> { span });
            Check("火場量測：站在 300 往 250 噴（射程 500）→ 背後 [400,450] 的火不算、前面 [100,150] 算 50px", behind == 0f && Near(ahead, 50f, 0.01f), $"背後 {behind:0}、前面 {ahead:0}");
            float falling = FireSafety.RateOf(new List<(double, float)> { (0, 100f), (1, 100f), (2, 90f), (3, 80f) });
            float rising = FireSafety.RateOf(new List<(double, float)> { (0, 100f), (1, 104f), (2, 108f) });
            Check("火場量測：蓋住的寬度 100,100,90,80 → −7.5px/s；100,104,108 → +4；兩筆 → 還不算", Near(falling, -7.5f, 0.01f) && Near(rising, 4f, 0.01f) &&
                float.IsNaN(FireSafety.RateOf(new List<(double, float)> { (0, 1f), (1, 2f) })), $"{falling:0.0}／{rising:0.0}");
            Check("判定：1 人噴 5 秒（目標 2、上限 4）→ 繼續量（live 128 是這樣判定打不贏的）", FireSafety.Judge(5, 1, 2, 4, 1f, 0) == Measure);
            Check("判定：2 人噴 6 秒沒變小、目標 2 上限 4 → 加派", FireSafety.Judge(6, 2, 2, 4, 1f, 0) == Escalate);
            Check("判定：4 人噴 6 秒沒變小、已加派 2 人 → 打不贏", FireSafety.Judge(6, 4, 4, 4, 1f, 2) == Lose);
            Check("判定：在變小（−3px/s）→ 繼續量；全員才噴 3 秒 → 繼續量", FireSafety.Judge(6, 2, 2, 4, -3f, 0) == Measure && FireSafety.Judge(3, 2, 2, 2, 5f, 0) == Measure);
            Check("判定：少人噴了 11 秒 → 加派（還能加）或打不贏（加滿了）", FireSafety.Judge(11, 1, 2, 4, 1f, 0) == Escalate && FireSafety.Judge(11, 1, 2, 4, 1f, 2) == Lose);
            Check("圍堵：判定後 10 秒、火 50% → 還圍堵（至少 15 秒）", FireSafety.StaysLost(10, 144f, 288f));
            Check("圍堵：20 秒、鋸齒最大 281 / 288 → 還圍堵（live 128 一次小一點就翻回去）", FireSafety.StaysLost(20, 281f, 288f));
            Check("圍堵：20 秒、最大 150 / 288 → 放開；35 秒、300 → 還圍堵（不再 30 秒就放）", !FireSafety.StaysLost(20, 150f, 288f) && FireSafety.StaysLost(35, 300f, 288f));
            float reach = FireSafety.SecondsUntilReach(0f, 100f, 0f, 688f, 1f, 600f, 30f);
            Check("門的期限：靠左牆 100px 的火、門在 600、餘裕 30 → 約 13.8 秒進火焰範圍；門在 200 → 已經在", Near(reach, 13.8f, 0.1f) &&
                FireSafety.SecondsUntilReach(0f, 100f, 0f, 688f, 1f, 200f, 30f) == 0f && float.IsPositiveInfinity(FireSafety.SecondsUntilReach(0f, 100f, 0f, 688f, 0f, 600f, 30f)), $"{reach:0.00} 秒");
            Check("門的期限：門 14 秒、出來 4 秒、餘裕 3、還要量 5 → 不用提前；門 10 秒 → 現在就圍堵",
                !FireSafety.MustDecideNow(14f, 4f, 3f, 5f) && FireSafety.MustDecideNow(10f, 4f, 3f, 5f));
            Check("門的期限（live 135 grow=30 solo）：噴到的在變小、整團火每秒長 12px → 可以判定；整團也在變小、才噴 2 秒、還沒量出來又沒在長 → 不",
                FireSafety.DeadlineOpen(3.0, -5f, 12f) && FireSafety.DeadlineOpen(3.0, 1f, 0f) && FireSafety.DeadlineOpen(3.0, float.NaN, 12f) &&
                !FireSafety.DeadlineOpen(3.0, -5f, -20f) && !FireSafety.DeadlineOpen(2.0, 1f, 12f) && !FireSafety.DeadlineOpen(3.0, float.NaN, 0f));
            // K-01's reactor rooms: 378–379–381–382 without doors, exits 412@378, 704@381, 19@382; 379 burning.
            var links = new[] { (378, 379), (379, 381), (381, 382) };
            var exits = new[] { (378, 412), (381, 704), (382, 19) };
            var burning = new HashSet<int> { 379 };
            Check("關門：378 的人、關 704 → 還有 412；關 412 → 只能穿過著火的 379（不關）；382 的人、關 19 → 經 381 走 704",
                FireSafety.WayOutWithout(378, 704, links, exits, burning) && !FireSafety.WayOutWithout(378, 412, links, exits, burning) && FireSafety.WayOutWithout(382, 19, links, exits, burning));
            // 2.18.0 review: the sprays are kept from the room's wall (the sub moves: world X carried them behind the sprayer).
            float wall0 = 1000f, wall1 = 1300f;
            var fromWall = new List<(float, float)> { FireSafety.Span(1100f - wall0, 1050f - wall0, 500f) };
            float still = FireSafety.Covered(new[] { (1200f - wall0, 1250f - wall0), (900f - wall0, 950f - wall0) }, fromWall);
            float moved = FireSafety.Covered(new[] { (1500f - wall1, 1550f - wall1), (1200f - wall1, 1250f - wall1) }, fromWall);
            Check("火場量測：船橫移 300px 後，噴到的範圍照房間算 → 背後的火還是不算、前面一樣 50px", Near(still, 50f, 0.01f) && Near(moved, 50f, 0.01f), $"{still:0}／{moved:0}");
            Check("範圍內噴的預算：還沒量出來 → 給；量到變小 → 給；量到沒變小（也跨過新的一輪）→ 不給",
                !FireSafety.Holds(float.NaN) && !FireSafety.Holds(-3f) && FireSafety.Holds(0f) && FireSafety.Holds(4f));
            Check("加派：只要 1 人的火、minteam 2 → 2 人；加派 1 → 3 人（不被 minteam 吃掉）；兩間房不套 minteam",
                FireFighting.TeamOf(1, 2, true, true, 0) == 2 && FireFighting.TeamOf(1, 2, true, true, 1) == 3 && FireFighting.TeamOf(1, 2, false, true, 1) == 2 &&
                FireFighting.TeamOf(3, 2, true, true, 2) == 5 && FireFighting.TeamOf(1, 2, true, false, 1) == 2);
            Check("圍堵中的隔間：沒命令的受管理 bot 不進去；有命令、反應爐接手人在路上、沒在圍堵 → 照原版",
                FireSafety.KeptOut(true, false, false) && !FireSafety.KeptOut(true, true, false) && !FireSafety.KeptOut(true, false, true) && !FireSafety.KeptOut(false, false, false));
            Check("圍堵中的門（live 135）：隔間外、沒命令、只是路過 → 不開；在隔間裡、有命令、正在逃生或接手人 → 照開；不是邊界門 → 不管",
                FireSafety.KeptShut(true, false, false, false) && !FireSafety.KeptShut(true, true, false, false) && !FireSafety.KeptShut(true, false, true, false) &&
                !FireSafety.KeptShut(true, false, false, true) && !FireSafety.KeptShut(false, false, false, false));
            Check("接手人穿過火去控制台（live 135 run）：撐 12 秒、穿 1.2 秒、餘裕 6 → 去；撐 7 秒 → 不去",
                FireSafety.CrossOk(12f, 1.2f, 6f) && !FireSafety.CrossOk(7f, 1.2f, 6f) && FireSafety.CrossOk(float.PositiveInfinity, 3f, 6f));
            Check("情境 burn：熔毀延遲改回 30 秒時熔毀計時最多留一半（80 → 15、10 → 10）",
                Near(RestoredTimer(80f, 30f), 15f, 0.01f) && Near(RestoredTimer(10f, 30f), 10f, 0.01f) && RestoredTimer(-1f, 30f) == 0f);
            FireContentChecks();
            Check("滅火器：有火、受管理、拿著能用的 → 不收；關掉、不受管理、沒拿、沒有已知的火 → 照原版",
                FireFighting.KeepsExtinguisher(true, true, true, true) && !FireFighting.KeepsExtinguisher(false, true, true, true) && !FireFighting.KeepsExtinguisher(true, false, true, true) &&
                !FireFighting.KeepsExtinguisher(true, true, false, true) && !FireFighting.KeepsExtinguisher(true, true, true, false));
        }

        /// <summary>
        /// 2.21.1, the fire's clock, on the loaded content (a smoke check, not the rule again): the items the proxy clock
        /// counts as exploding in a fire are the ones whose data says so (welding fuel and oxygen tanks: OnFire then an
        /// explosion), and a plain tool isn't one; a missing prefab (a mod replaced it) says so instead of passing.
        /// </summary>
        private static void FireContentChecks()
        {
            string Facts(string id)
            {
                if (!ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out var p)) { return $"{id}:沒載入"; }
                var f = FireFighting.FireFacts(p);
                return $"{id}:{(f.Burns ? "燒" : "-")}{(f.Explodes ? "爆" : "-")}";
            }
            bool Explodes(string id) => ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out var p) && FireFighting.FireFacts(p).Explodes;
            bool Known(string id) => ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out _);
            Check("火的代理時鐘（實際內容）：焊接燃料罐、氧氣瓶會在火裡爆；扳手不會",
                Explodes("weldingfueltank") && Explodes("oxygentank") && Known("wrench") && !Explodes("wrench"),
                string.Join("、", new[] { "weldingfueltank", "oxygentank", "wrench" }.Select(Facts)));
        }
    }
}
