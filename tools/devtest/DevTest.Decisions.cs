using System.Linq;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Exercise the actual one-use authorization with two different characters from a live round.</summary>
    internal static partial class DevTest
    {
        private static void DecisionChecks()
        {
            var crew = ManagedBots().Take(2).ToArray();
            if (crew.Length != 2) { Log("DECISIONS DONE pass=0 fail=1，需兩名船員", Color.Orange); return; }
            pass = fail = 0;
            var ticket = new CrewDecisions.Ticket(crew[0]);
            int number = ticket.Number;
            Check("尚未顯示不能代答", !ticket.Take(crew[0], number, 1, 9));
            ticket.Sent(10);
            Check("其他角色不能代答", !ticket.Take(crew[1], number, 1, 11));
            Check("拒絕舊票", !ticket.Take(crew[0], number + 1, 1, 12));
            Check("不接受未定義的選項", !ticket.Take(crew[0], number, 4, 13));
            Check("前面的無效訊息不影響本人的答覆", ticket.Take(crew[0], number, 2, 54));
            Check("拒絕後不能重播為同意", !ticket.Take(crew[0], number, 1, 54));
            var late = new CrewDecisions.Ticket(crew[1]);
            late.Sent(10);
            Check("倒數歸零就不能答應", !late.Take(crew[1], late.Number, 1, 55));
            foreach (byte choice in new byte[] { 1, 3 })
            {
                var next = new CrewDecisions.Ticket(crew[0]);
                next.Sent(100);
                Check($"選項 {choice} 只接受一次", next.Take(crew[0], next.Number, choice, 101) &&
                    !next.Take(crew[0], next.Number, choice, 102));
            }
            Log($"DECISIONS DONE pass={pass} fail={fail}");
        }
    }
}
