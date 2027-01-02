using Barotrauma;
using Barotrauma.Networking;
using System.Linq;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Exercise the actual one-use authorization with two different characters from a live round.</summary>
    internal static partial class DevTest
    {
        private static void RecipientChecks()
        {
            Check("貨架：船長無法顯示時可改問另一名船長或房主、管理員",
                CargoSpace.MayRedirect(true, true, false) && CargoSpace.MayRedirect(true, false, true));
            Check("貨架：能顯示不等於有權限，無面板不搶收",
                !CargoSpace.MayRedirect(true, false, false) && !CargoSpace.MayRedirect(false, true, true));
            Check("更換決策者後舊同意作廢，已驗證拒絕仍有效",
                !CrewDecisions.HonorAnswer(1, false) && CrewDecisions.HonorAnswer(2, false) && CrewDecisions.HonorAnswer(3, false));
        }

        private static void DecisionChecks()
        {
            var crew = ManagedBots().Take(2).ToArray();
            if (crew.Length != 2) { Log("DECISIONS DONE pass=0 fail=1，需兩名船員", Color.Orange); return; }
            pass = fail = 0;
            RecipientChecks();
            WelderLoanChecks();
            PlayerRepairChecks();
            Check("平時請示等候私人說明，急件、靜音和無視窗保留原流程",
                CrewDecisions.NeedsIntroduction(false, true, true, true) &&
                !CrewDecisions.NeedsIntroduction(true, true, true, true) &&
                !CrewDecisions.NeedsIntroduction(false, true, true, false) &&
                !CrewDecisions.NeedsIntroduction(false, false, true, true) &&
                !CrewDecisions.NeedsIntroduction(false, true, false, true));
            Check("請示未送出或還在排隊時不可搶先開窗，私人送達和實際發話才啟動延遲",
                !CrewDecisions.Spoke(false, 0d) && !CrewDecisions.Spoke(false, -1d) &&
                !CrewDecisions.Spoke(false, double.NaN) && CrewDecisions.Spoke(true, 0d) && CrewDecisions.Spoke(false, 1d));
            Check("一般請示只有送進佇列或已發話才留出開窗時間",
                CrewDecisions.IntroductionDeadline(18, false, 0) == 18 &&
                CrewDecisions.IntroductionDeadline(18, true, 0) == 19 &&
                CrewDecisions.IntroductionDeadline(18, false, 18.5) == 19.5 &&
                CrewDecisions.IntroductionDeadline(18, true, 4) == 18);
            var speaker = crew[0];
            int before = speaker.aiChatMessageQueue.Count;
            speaker.Speak("cwp test", ChatMessageType.Default, 10f, "cwptestwithdraw".ToIdentifier(), 0f);
            var pending = speaker.aiChatMessageQueue.Count == before + 1 ? speaker.aiChatMessageQueue[before] : null;
            CrewDecisions.Withdraw(speaker, pending);
            Check("撤回尚未說出的請示，只移除自己那句",
                pending != null && speaker.aiChatMessageQueue.Count == before && !speaker.aiChatMessageQueue.Contains(pending));
            Check("優先請示只打斷尚未送出且可以重試的問題", CrewDecisions.CanInterrupt(false, true) &&
                !CrewDecisions.CanInterrupt(true, true) && !CrewDecisions.CanInterrupt(false, false));
            Check("外勤請示必須緊急且指定真人", CrewDecisions.FieldAllowed(true, true, true) &&
                !CrewDecisions.FieldAllowed(true, true, false) && !CrewDecisions.FieldAllowed(true, false, true));
            Check("核准拆解後仍須保留底量、需求與預計產出", MedicalCrafting.CanSpendSource(2, 1, 1, 1, 0, 1) &&
                !MedicalCrafting.CanSpendSource(1, 1, 1, 1, 0, 1) && !MedicalCrafting.CanSpendSource(2, 1, 0, 1, 0, 1) &&
                !MedicalCrafting.CanSpendSource(2, 1, 1, 1, 1, 1));
            string prompt = Lines.GetIn("English", "care.salvage.ask", "製作[medicine]還缺材料。要拆掉一件[source]，取得[part] ×[n] 嗎？這件物品會消失。",
                ("medicine", "med1"), ("source", "material2"), ("part", "part3"), ("n", "41"));
            Check("拆解請示列出目標藥、來源、材料與數量", prompt.Contains("med1") && prompt.Contains("material2") &&
                prompt.Contains("part3") && prompt.Contains("41") && !prompt.Contains("["));
            Check("玩家剛失能時保留已驗證的拒絕和略過，舊同意不生效", CrewDecisions.HonorAnswer(2, false) &&
                CrewDecisions.HonorAnswer(3, false) && !CrewDecisions.HonorAnswer(1, false) && CrewDecisions.HonorAnswer(1, true));
            var ticket = new CrewDecisions.Ticket(crew[0]);
            int number = ticket.Number;
            Check("尚未顯示不能代答", !ticket.Take(crew[0], number, 1, 9));
            ticket.Sent(10);
            Check("其他角色不能代答", !ticket.Take(crew[1], number, 1, 11));
            Check("拒絕舊票", !ticket.Take(crew[0], number + 1, 1, 12));
            Check("不接受未定義的選項", !ticket.Take(crew[0], number, 4, 13));
            Check("前面的無效訊息不影響本人的答覆", ticket.Take(crew[0], number, 2, 54));
            Check("拒絕後不能重播為同意", !ticket.Take(crew[0], number, 1, 54));
            Check("舊版客戶端仍能拒絕", ticket.Close(true, 54) == 2);
            var late = new CrewDecisions.Ticket(crew[1]);
            late.Sent(10);
            Check("倒數歸零就不能答應", !late.Take(crew[1], late.Number, 1, 55));
            Check("已顯示逾時不再追問", late.Close(true, 55) == 3);
            var walk = new CrewDecisions.Ticket(crew[0]);
            Check("船員走到一半換人不算略過", walk.Close(false, 5) == null);
            walk.Sent(6);
            Check("撤回後遲到的船員不能重新啟用舊票", !walk.Take(crew[0], walk.Number, 1, 7));
            var hidden = new CrewDecisions.Ticket(crew[0]);
            hidden.Sent(10, receipt: true);
            Check("視窗沒顯示不能同意", !hidden.Take(crew[0], hidden.Number, 1, 11));
            Check("未顯示逾時可重問", hidden.Expired(18) && !hidden.Displayed(crew[0], hidden.Number, 18) && hidden.Close(true, 18) == null);
            var lost = new CrewDecisions.Ticket(crew[0]);
            lost.Sent(10, receipt: true);
            Check("換控或斷線撤回後不接受舊顯示與答覆", lost.Displayed(crew[0], lost.Number, 11) &&
                lost.Close(false, 12) == null && !lost.Displayed(crew[0], lost.Number, 13) &&
                !lost.Take(crew[0], lost.Number, 1, 13) && !lost.Take(crew[1], lost.Number, 1, 13));
            var restored = new CrewDecisions.Ticket(crew[1]);
            restored.Sent(20, receipt: true);
            Check("舊收件人不能確認新視窗", !restored.Displayed(crew[0], restored.Number, 21));
            Check("錯票不能啟動倒數", !restored.Displayed(crew[1], restored.Number + 1, 22));
            Check("到達畫面後才有完整倒數", restored.Displayed(crew[1], restored.Number, 26) &&
                !restored.Displayed(crew[1], restored.Number, 27) && !restored.Expired(70));
            Check("本人略過後不可重問或改選", restored.Take(crew[1], restored.Number, 3, 70) &&
                restored.Close(true, 70) == 3 && !restored.Take(crew[1], restored.Number, 1, 70));
            var crisis = new CrewDecisions.Ticket(crew[0]);
            crisis.Sent(20, receipt: true);
            Check("已顯示後進入危機，遲到的同意無效且可重問", crisis.Displayed(crew[0], crisis.Number, 21) &&
                crisis.Take(crew[0], crisis.Number, 1, 22) && crisis.Close(false, 22) == null);
            var once = new CrewDecisions.Ticket(crew[0]);
            once.Sent(100, receipt: true);
            Check("重播顯示收據不延長 45 秒", once.Displayed(crew[0], once.Number, 105) &&
                !once.Displayed(crew[0], once.Number, 118) && once.Expired(150));
            foreach (byte choice in new byte[] { 1, 3 })
            {
                var next = new CrewDecisions.Ticket(crew[0]);
                next.Sent(100, receipt: true);
                Check($"選項 {choice} 只接受一次", next.Displayed(crew[0], next.Number, 101) &&
                    next.Take(crew[0], next.Number, choice, 102) && !next.Take(crew[0], next.Number, choice, 103) &&
                    next.Close(true, 103) == choice && next.Close(true, 103) == null);
            }
            Log($"DECISIONS DONE pass={pass} fail={fail}");
        }
    }
}
