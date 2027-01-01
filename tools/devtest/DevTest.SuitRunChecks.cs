using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test of the suit run (live run 128: three pressure deaths): when a room turns deadly for a bot without a
    /// suit, when a suit counts as in time, who gets which, where it waits without one, and when vanilla's finding safety waits.
    /// </summary>
    internal static partial class DevTest
    {
        private static void SuitRunChecks()
        {
            bool dry = AIObjectiveEscort.DryEscortFloor(false, false, 0f, 100f, 0f);
            bool wet = AIObjectiveEscort.DryEscortFloor(false, true, 0f, 100f, 0f);
            Check("陪同：乾燥任務站不模仿領隊穿衣或拿推進器，入水和非任務場合維持原版",
                !AIObjectiveEscort.MimicDiver(true, dry) && AIObjectiveEscort.MimicDiver(true, wet) && AIObjectiveEscort.MimicDiver(false, dry));
            Check("陪同：穿著潛水服走乾燥對接通道不必再找衣，脫離對接或任何一人入水都不能沿用",
                AIObjectiveEscort.WalkToStation(true, dry, dry) && !AIObjectiveEscort.WalkToStation(false, dry, dry) &&
                !AIObjectiveEscort.WalkToStation(true, dry, wet) && !AIObjectiveEscort.WalkToStation(true, wet, dry));
            Check("陪同：濕艙、淹水、低氧和致命水壓都不能當乾燥通道",
                !AIObjectiveEscort.DryEscortFloor(true, false, 0f, 100f, 0f) && !AIObjectiveEscort.DryEscortFloor(false, false, 50f, 100f, 0f) &&
                !AIObjectiveEscort.DryEscortFloor(false, false, 0f, 20f, 0f) && !AIObjectiveEscort.DryEscortFloor(false, false, 0f, 100f, 1f));
            Check("陪同：改走乾燥站區可解除缺裝等待，連續卡住的退避仍保留",
                AIObjectiveEscort.ClearSuitWait(15, 60, 60) && !AIObjectiveEscort.ClearSuitWait(15, 45, 60));
            Check("陪同：過站尋路失敗不報缺裝，真正涉水缺裝才報，已穿妥或免防護不報",
                !AIObjectiveEscort.MissingEscortSuit(true, false, AIObjectiveEscort.WalkToStation(true, dry, dry)) &&
                AIObjectiveEscort.MissingEscortSuit(true, false, AIObjectiveEscort.WalkToStation(true, dry, wet)) &&
                !AIObjectiveEscort.MissingEscortSuit(true, true, false) && !AIObjectiveEscort.MissingEscortSuit(false, false, false));
            Check("陪同：任務站已有上膛武器或半匣可用彈藥就能跟進，空槍與耗盡的彈匣仍須補給",
                AIObjectiveEscort.EscortRounds(true, true, 0f) == 1f && AIObjectiveEscort.EscortRounds(true, false, 0.25f) == 1f &&
                AIObjectiveEscort.EscortRounds(true, false, 0f) == 0f);
            Check("陪同：乾燥任務站仍按設定帶齊醫護物資，護衛和助手不等額外物品",
                AIObjectiveEscort.EscortCarryCount(true, EscortRole.Medic, 4) == 4 &&
                AIObjectiveEscort.EscortCarryCount(true, EscortRole.Guard, 2) == 0 &&
                AIObjectiveEscort.EscortCarryCount(true, EscortRole.Assist, 2) == 0);
            Check("陪同：下水後恢復額外攜帶量，已上膛不抵扣備彈",
                AIObjectiveEscort.EscortCarryCount(false, EscortRole.Guard, 2) == 2 &&
                AIObjectiveEscort.EscortCarryCount(false, EscortRole.Assist, 3) == 3 &&
                AIObjectiveEscort.EscortRounds(false, true, 0f) == 0f && AIObjectiveEscort.EscortRounds(false, false, 1.25f) == 1.25f);
            float never = float.PositiveInfinity;
            // Pressure (Gap.cs: a full room gains 15 × size/100 × open a second per breach; 80 crushes).
            Check("水壓：已經 90 → 0 秒", SuitRun.LethalEta(100000f, 100000f, 0f, 90f, 7.2f, false) == 0f);
            float own = SuitRun.LethalEta(100000f, 50000f, 10000f, 0f, 7.2f, false);
            Check("水壓：一半水、淨進水 10000/s、自己破洞每秒 7.2 → 約 4.5 秒淹滿 + 11.1 秒到 80 ≈ 15.6 秒", Near(own, 15.63f, 0.05f), $"{own:0.00}");
            float via = SuitRun.LethalEta(100000f, 50000f, 10000f, 0f, 0f, true);
            Check("水壓：沒有自己的破洞、隔壁滿水受壓 → 約 4.5 秒淹滿 + 1 秒跟上 ≈ 5.5 秒", Near(via, 5.52f, 0.05f), $"{via:0.00}");
            Check("水壓：沒有淨進水 → 不會致命；沒有壓力來源 → 不會致命",
                SuitRun.LethalEta(100000f, 50000f, 0f, 0f, 7.2f, true) == never && SuitRun.LethalEta(100000f, 50000f, 10000f, 0f, 0f, false) == never);
            float full = SuitRun.LethalEta(100000f, 96000f, 0f, 40f, 7.2f, false);
            Check("水壓：已經滿水、壓力 40、每秒 7.2 → 約 5.6 秒", Near(full, 5.56f, 0.05f), $"{full:0.00}");
            float rising = SuitRun.LethalEta(100000f, 96000f, 0f, 40f, 0f, false, slope: 20f);
            Check("水壓：滿水、壓力 40、不知道哪來的壓力但量到每秒升 20 → 2 秒（以前算不會致命）",
                Near(rising, 2f, 0.01f) && SuitRun.LethalEta(100000f, 96000f, 0f, 40f, 0f, false, slope: 0f) == never, $"{rising:0.00}");
            float rate = SuitRun.PressureRate(new[] { (32f, 0.75f), (32f, 0.75f) }, crushDepth: false);
            Check("水壓：兩個 32px、開 75% 的破洞 → 每秒 7.2（壓壞深度 48）", Near(rate, 7.2f, 0.01f) && Near(SuitRun.PressureRate(new[] { (32f, 0.75f), (32f, 0.75f) }, true), 48f, 0.01f), $"{rate:0.00}");
            Check("進水量：量到兩次前算破洞的；沒人看著時也算破洞的；有人看著就照量到的（較快的那個）",
                SuitRun.Inflow(1, true, 0f, 0f, 5000f) == 5000f && SuitRun.Inflow(3, false, 0f, 0f, 5000f) == 5000f &&
                SuitRun.Inflow(3, true, 100f, 50f, 5000f) == 100f && SuitRun.Inflow(3, true, 50f, 200f, 0f) == 200f);
            Check("路過：6 秒離開、8 秒致命、留 2 秒 → 可以；7 秒離開 → 不行", SuitRun.Passable(6f, 8f, 2f) && !SuitRun.Passable(7f, 8f, 2f));

            // When a suit is in time (review: a suit 1 m away in the bot's own room was refused while walking out counted).
            Check("來得及：同一間的潛水衣 2.5 秒穿上、這間 4 秒後致命 → 來得及（和走出去同一條規則）；別間 → 要多留 2 秒，不行",
                SuitRun.InTime(2.5f, 4f, 2f, own: true) && !SuitRun.InTime(2.5f, 4f, 2f, own: false) && !SuitRun.InTime(5.5f, 4f, 2f, own: true));
            Check("認領：一次來不及保留、連兩次放掉；被拿走或不能拿 → 馬上放掉",
                SuitRun.StrikeKeeps(false, 1, 2, true) && !SuitRun.StrikeKeeps(false, 2, 2, true) && !SuitRun.StrikeKeeps(true, 1, 2, true) && !SuitRun.StrikeKeeps(false, 1, 2, false));
            Check("認領：正在去拿、這間快致命、或 3 秒內還在拿 → 保留；忙別的 3 秒以上 → 不保留",
                SuitRun.Holds(true, false, 10.0) && SuitRun.Holds(false, true, 10.0) && SuitRun.Holds(false, false, 1.0) && !SuitRun.Holds(false, false, 4.0));

            // Who gets which (live run 128 hot: four bots, three suits next to three of them, three more far away).
            var hot = new float[4, 6];
            float[] near = { 2f, 3f, 4f, 5f }, far = { 12f, 13f, 14f, 12f };
            for (int b = 0; b < 4; b++)
            {
                for (int s = 0; s < 6; s++) { hot[b, s] = s < 3 ? near[b] : far[b]; }
            }
            var got = SuitRun.Assign(hot, new[] { -1, -1, -1, -1 }, 3f);
            Check("分配（live 128 hot）：最近的三人拿近的三件、第四人馬上去拿遠的", got.Take(3).All(s => s >= 0 && s < 3) && got.Take(3).Distinct().Count() == 3 && got[3] >= 3,
                string.Join(",", got));
            var keep = SuitRun.Assign(new float[,] { { 5f }, { 3f } }, new[] { 0, -1 }, 3f);
            var lose = SuitRun.Assign(new float[,] { { 5f }, { 1.5f } }, new[] { 0, -1 }, 3f);
            Check("分配：已經去拿的保留（新來的只快 2 秒）；快 3.5 秒的換人", keep[0] == 0 && keep[1] == -1 && lose[0] == -1 && lose[1] == 0, $"{string.Join(",", keep)}／{string.Join(",", lose)}");
            var gone = SuitRun.Assign(new float[,] { { never, 9f } }, new[] { 0 }, 3f);
            Check("分配：去拿的那件來不及了 → 換另一件", gone[0] == 1, string.Join(",", gone));
            var most = SuitRun.Assign(new float[,] { { 2f, 6f }, { 2.5f, never } }, new[] { -1, -1 }, 3f);
            Check("分配：能拿到的人越多越好（乾房間的人去拿遠的，近的留給只拿得到那件的人；以前先到先拿，第二人沒有）", most[0] == 1 && most[1] == 0, string.Join(",", most));
            var idle = SuitRun.Assign(new float[,] { { 2f + SuitRun.IdleSeconds }, { 4f } }, new[] { -1, -1 }, 3f);
            Check("分配：認領了卻在忙別的（2 秒 + 閒置 3 秒）vs 正要去的 4 秒 → 給後者", !SuitRun.Holds(false, false, 5.0) && idle[0] == -1 && idle[1] == 0, string.Join(",", idle));

            // Where to wait without a suit in time (a room that isn't full has no pressure: Hull.cs).
            Check("躲水壓：40 秒後致命、8 秒到 vs 12 秒後致命、3 秒到 → 前者",
                SuitRun.Refuge(new List<(float, float, float, bool)> { (8f, 40f, 70f, false), (3f, 12f, 70f, false) }, urgent: false) == 0);
            Check("躲水壓：自己這間快致命 → 最近撐得住的（2 秒到、10 秒後致命 勝 9 秒到、60 秒後致命）",
                SuitRun.Refuge(new List<(float, float, float, bool)> { (2f, 10f, 70f, false), (9f, 60f, 70f, false) }, urgent: true) == 0);
            Check("躲水壓：到了 3 秒內就致命的不去；都不會淹滿 → 近的",
                SuitRun.Refuge(new List<(float, float, float, bool)> { (5f, 7f, 0f, false) }, false) == -1 &&
                SuitRun.Refuge(new List<(float, float, float, bool)> { (10f, never, 70f, false), (4f, never, 70f, false) }, false) == 1);
            Check("躲水壓：這間約 4 秒後致命 → 不留在這裡、去隔壁（以前叫它留在快壓死人的房間）",
                SuitRun.Refuge(new List<(float, float, float, bool)> { (0.3f, 4.2f, 90f, true), (2f, never, 30f, false) }, urgent: true) == 1);
            Check("躲水壓：不急時這間要再撐 9 秒以上才留（8 秒 → 不留；30 秒 → 留）",
                SuitRun.Refuge(new List<(float, float, float, bool)> { (0.2f, 8f, 30f, true) }, false) == -1 &&
                SuitRun.Refuge(new List<(float, float, float, bool)> { (0.2f, 30f, 30f, true) }, false) == 0);

            Check("原版找安全處：潛水衣路線進行中 → 等；溺水、著火、沒有路線 → 原版；玩家命令 → 原版，除非這間快壓死人",
                SuitRun.HoldsFindSafety(true, false, false, false, false) && !SuitRun.HoldsFindSafety(true, true, false, false, false) &&
                !SuitRun.HoldsFindSafety(true, false, true, false, false) && !SuitRun.HoldsFindSafety(true, false, false, true, false) &&
                SuitRun.HoldsFindSafety(true, false, false, true, true) && !SuitRun.HoldsFindSafety(false, false, false, false, true));
            Check("原版找安全處（每個 bot 各自判斷）：路線沒管的 bot 在去拿潛水裝備（面罩也算）→ 等；有水壓、缺氧、著火、沒在拿 → 原版",
                SuitRun.HoldsSafety(true, true, false, true, true, true) && !SuitRun.HoldsSafety(true, false, true, false, false, false) &&
                SuitRun.HoldsSafety(false, false, true, false, false, false) && !SuitRun.HoldsSafety(false, false, true, false, true, false) &&
                !SuitRun.HoldsSafety(false, false, true, true, false, false) && !SuitRun.HoldsSafety(false, false, false, false, false, false));
            Check("路徑：滿水壓力 60 的房間 +20000；沒滿（氣穴）、自己所在的房間、壓力 20 → 0",
                SuitRun.PressurePenalty(true, 60f, false) >= 20000f && SuitRun.PressurePenalty(false, 60f, false) == 0f && SuitRun.PressurePenalty(true, 60f, true) == 0f && SuitRun.PressurePenalty(true, 20f, false) == 0f);
        }
    }
}
