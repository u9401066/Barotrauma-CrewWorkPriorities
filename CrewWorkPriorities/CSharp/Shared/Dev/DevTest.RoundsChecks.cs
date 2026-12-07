using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for the ward rounds (2.20.5): when the caregiver is free for one (its own job for medicine
    /// and a fresh standby hold it, a long standby doesn't), when one may start (a flat scanner is waited for), who is
    /// visited and who is due, the order of the visits, when a visit or a stalled round is given up and how long someone
    /// missed is left alone, when a diagnosis is news, and the closing lines (nothing on the radio when everyone is fine
    /// or nothing is new). All pure: no round, no Neurotrauma needed.
    /// </summary>
    internal static partial class DevTest
    {
        private static void RoundsChecks()
        {
            Check("巡房：平靜時才巡（戰鬥、登艦、損管、失火、醫官自己受傷、有玩家命令、有能治的傷患、自己正在備藥或抽血、剛開始待命，任何一項都不巡）",
                Rounds.Busy(false, false, false, false, false, false, 0, false, false) == null &&
                Rounds.Busy(true, false, false, false, false, false, 0, false, false) != null && Rounds.Busy(false, true, false, false, false, false, 0, false, false) != null &&
                Rounds.Busy(false, false, true, false, false, false, 0, false, false) != null && Rounds.Busy(false, false, false, true, false, false, 0, false, false) != null &&
                Rounds.Busy(false, false, false, false, true, false, 0, false, false) != null && Rounds.Busy(false, false, false, false, false, true, 0, false, false) != null &&
                Rounds.Busy(false, false, false, false, false, false, 1, false, false) != null && Rounds.Busy(false, false, false, false, false, false, 0, false, true) != null,
                Rounds.Busy(false, false, false, false, false, false, 2, false, false));
            Check("巡房：醫官自己正在拆解、合成、取藥、抽血或驗血型時不巡（巡房優先度比較高，會把它從分解機旁邊拉走）", Rounds.Busy(false, false, false, false, false, false, 0, true, false) != null,
                Rounds.Busy(false, false, false, false, false, false, 0, true, false));
            Check("巡房：待命只擋巡房 interval 秒；待命更久（船上沒藥可治的病人會讓醫官整趟待命）就照樣巡，沒有待命時不擋",
                Rounds.StandbyHolds(0.0, 300f) && Rounds.StandbyHolds(299.0, 300f) && !Rounds.StandbyHolds(300.0, 300f) && !Rounds.StandbyHolds(-1.0, 300f));
            Check("巡房：兩輪至少隔 interval 秒、要有人到期才開始", Rounds.MayStart(true, 300.0, 300f, 1, false, 0.0) && !Rounds.MayStart(true, 299.0, 300f, 1, false, 0.0) &&
                !Rounds.MayStart(true, 900.0, 300f, 0, false, 0.0) && !Rounds.MayStart(false, 900.0, 300f, 3, false, 0.0));
            Check($"巡房：手上正在收東西時先讓它收完，最多等 {Rounds.ChoreGrace:0} 秒", !Rounds.MayStart(true, 900.0, 300f, 2, true, 10.0) && Rounds.MayStart(true, 900.0, 300f, 2, true, Rounds.ChoreGrace));
            Check($"巡房：身上的掃描器沒電時先等它充電，最多等 {Rounds.ScannerGrace:0} 秒（不然先只看外表巡一輪，換好電池又整船再巡一輪）",
                !Rounds.MayStart(true, 900.0, 300f, 2, false, 0.0, true, 30.0) && Rounds.MayStart(true, 900.0, 300f, 2, false, 0.0, true, Rounds.ScannerGrace) && Rounds.MayStart(true, 900.0, 300f, 2, false, 0.0, false, 0.0));
            Check($"巡房：沒看成的人 {Rounds.RetryAfter:0} 秒後再試，連續沒看成就加倍，最多到 every 的兩倍（不會每 5 分鐘為同一個人開一輪）",
                Rounds.RetryDelay(1, 600f) == 300.0 && Rounds.RetryDelay(2, 600f) == 600.0 && Rounds.RetryDelay(3, 600f) == 1200.0 && Rounds.RetryDelay(9, 600f) == 1200.0 && Rounds.RetryDelay(4, 60f) == 300.0,
                $"{Rounds.RetryDelay(1, 600f):0}/{Rounds.RetryDelay(2, 600f):0}/{Rounds.RetryDelay(3, 600f):0}/{Rounds.RetryDelay(9, 600f):0}");
            Check("確診：第一次一定說；之後 2 分鐘內不重複；嚴重程度或缺的藥變了才再說；巡房時病症本身變了也說（待命時不因此重說）",
                MedBrief.News(false, false, false, double.PositiveInfinity, false) && !MedBrief.News(true, false, false, 60.0, true) && MedBrief.News(true, false, true, 120.0, false) &&
                !MedBrief.News(true, true, true, 900.0, true) && MedBrief.News(true, true, false, 900.0, true) && !MedBrief.News(true, true, false, 900.0, false));
            Check("巡房：看誰：船上活著的船員（倒地的、玩家也看），不看自己、不在船上的、停滯袋裡的；players=\"false\" 時不看玩家",
                Rounds.Visits(false, true, true, true, false, false, true) && Rounds.Visits(false, true, true, true, false, true, true) && !Rounds.Visits(true, true, true, true, false, false, true) &&
                !Rounds.Visits(false, false, true, true, false, false, true) && !Rounds.Visits(false, true, false, true, false, false, true) && !Rounds.Visits(false, true, true, false, false, false, true) &&
                !Rounds.Visits(false, true, true, true, true, false, true) && !Rounds.Visits(false, true, true, true, false, true, false));
            Check("巡房：誰到期：沒看過的、上次看是 every 秒以前的；上次沒有掃描器只看外表、現在有掃描器的再看一次",
                Rounds.Due(double.PositiveInfinity, false, false, 600f) && Rounds.Due(600.0, true, true, 600f) && !Rounds.Due(599.0, true, true, 600f) &&
                !Rounds.Due(100.0, false, false, 600f) && Rounds.Due(100.0, false, true, 600f) && !Rounds.Due(100.0, true, false, 600f));
            var crew = new List<(int Id, float Dx, float Dy)> { (7, 300f, 0f), (3, 0f, 200f), (9, -120f, 0f), (5, 120f, 0f) };
            int first = Rounds.Next(crew);
            Check("巡房：先看最近的（上下一層算兩倍路程；一樣近時 ID 小的先），沒有人時是 -1",
                first == 3 && Rounds.Next(new List<(int, float, float)> { (7, 300f, 0f), (3, 0f, 200f) }) == 0 && Rounds.Next(new List<(int, float, float)>()) == -1 &&
                Rounds.Walk(0f, 200f) == 400f, $"第一個是 {(first >= 0 ? crew[first].Id : -1)}");
            Check($"巡房：一個人追了 {Rounds.VisitLimit:0} 秒（加上看的時間）還沒看成就換下一個；整輪 {Rounds.StallLimit:0} 秒沒進展、或超過 {Rounds.RoundLimit:0} 秒就收尾",
                !Rounds.GivesUp(Rounds.VisitLimit, 3f) && Rounds.GivesUp(Rounds.VisitLimit + 3.5, 3f) && !Rounds.Overdue(Rounds.StallLimit, 60.0) && Rounds.Overdue(Rounds.StallLimit + 1.0, 400.0) && Rounds.Overdue(5.0, Rounds.RoundLimit + 1.0));
            var none = Array.Empty<(string Name, string Why)>();
            var quiet = Rounds.Closing("醫官", new[] { ("甲", (string)null, true, false), ("乙", (string)null, true, false) }, none, null);
            Check("巡房：大家都沒事 → 主控台記一行「都沒有狀況」，無線電不說話", quiet.Radio == null && quiet.Console.Contains("都沒有狀況") && quiet.Console.Contains("甲、乙"), quiet.Console);
            var found = Rounds.Closing("醫官", new[] { ("甲", (string)null, true, false), ("乙", "肝損傷 35（缺藥）", true, true), ("丙", (string)null, true, false) }, new[] { ("丁", "走不到") }, null);
            Check("巡房：有人有狀況 → 無線電只說一句（誰有狀況、其他幾人沒問題、幾人沒看到），主控台有細節",
                found.Radio != null && found.Radio.Contains("乙") && !found.Radio.Contains("甲") && found.Radio.Contains("其他 2 人沒問題") && found.Radio.Contains("1 人沒看到") &&
                found.Console.Contains("乙 肝損傷 35（缺藥）") && found.Console.Contains("丁（走不到）"), $"{found.Radio}｜{found.Console}");
            var same = Rounds.Closing("醫官", new[] { ("甲", (string)null, true, false), ("乙", "肝損傷 35（缺藥）", true, false) }, none, null);
            Check("巡房：發現的都和上次一樣 → 無線電不再說（主控台照樣列出，註明和上次一樣）", same.Radio == null && same.Console.Contains("乙 肝損傷 35（缺藥）（和上次一樣）"), same.Console);
            var mixed = Rounds.Closing("醫官", new[] { ("甲", "腎損傷 20（用藥）", true, true), ("乙", "肝損傷 35（缺藥）", true, false), ("丙", (string)null, true, false) }, none, null);
            Check("巡房：有新的也有舊的 → 無線電只點名新的，舊的只說幾人和上次一樣", mixed.Radio != null && mixed.Radio.Contains("甲有新的狀況") && !mixed.Radio.Contains("乙") &&
                mixed.Radio.Contains("1 人和上次一樣") && mixed.Radio.Contains("其他 1 人沒問題"), mixed.Radio ?? "");
            var look = Rounds.Closing("醫官", new[] { ("甲", (string)null, false, false) }, none, "戰鬥中", 4);
            Check("巡房：沒有能用的掃描器 → 照樣看，紀錄寫明只看外表；被打斷時寫原因和還沒看的人數",
                look.Radio == null && look.Console.Contains("沒有能用的健康掃描器") && look.Console.Contains("中斷（戰鬥中）") && look.Console.Contains("還沒看 4 人"), look.Console);
            Check("巡房：優先度 43，在醫官待命（44）和安靜急救（45）之下，在備藥（40）、地板巡查（35）、合成（25、30）、收納（20）之上，低於玩家命令",
                Rounds.Priority == 43f && Rounds.Priority < MedBrief.StandbyPriority && Rounds.Priority < AIObjectiveManager.LowestOrderPriority, $"{Rounds.Priority:0}");
        }
    }
}
