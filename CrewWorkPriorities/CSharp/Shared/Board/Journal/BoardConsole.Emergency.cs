using Barotrauma;
using System;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>On-demand view of the main work board. All three jobs share the patient's entity id.</summary>
    internal static partial class BoardConsole
    {
        /// <summary>Only live rescue roles, with at least one Life offer. No polling, separate ownership or extra solve.</summary>
        private static string Emergency()
        {
            var output = new StringBuilder(Tag);
            int cases = 0;
            foreach (var team in WorkFeed.Live()
                .Where(e => e.Offer.Key.Kind is WorkKind.Treat or WorkKind.Help or WorkKind.Carry)
                .GroupBy(e => e.Offer.Key.Target)
                .Where(g => g.Any(e => e.Offer.Class == WorkClass.Life))
                .OrderBy(g => g.Min(e => e.Offer.HasClock ? e.Offer.Clock : float.PositiveInfinity)))
            {
                if (Entity.FindEntityByID((ushort)team.Key) is not Character p || p.Removed || p.IsDead) { continue; }
                if (cases++ > 0) { output.AppendLine(); }
                output.Append($"急救 #{team.Key} {p.Name}");
                float left = team.Min(e => e.Offer.HasClock ? e.Offer.Clock : float.PositiveInfinity);
                if (!float.IsInfinity(left)) { output.Append($"（剩 {Math.Max(0f, left):0} 秒）"); }
                foreach (var entry in team.OrderBy(e => e.Offer.Key.Kind))
                {
                    var offer = entry.Offer;
                    var role = offer.Key.Kind == WorkKind.Treat ? "主救" : offer.Key.Kind == WorkKind.Help ? "送藥" : "搬運";
                    var lease = Leases.Holder(offer.Key);
                    output.Append($"\n  {role}　");
                    if (lease?.Bot != null)
                    {
                        output.Append(lease.Bot.Name);
                        if (lease.State == LeaseState.Parked) { output.Append($"（暫停，{lease.ParkWhy}）"); }
                    }
                    else if (entry.State == FeedState.Blocked) { output.Append($"受阻，{entry.Why}"); }
                    else if (offer.Advisory) { output.Append("僅提示"); }
                    else if (WorkBoard.DeadLetters.TryGetValue(offer.Key, out var dead)) { output.Append($"缺人，{dead.Reason}"); }
                    else { output.Append("等待派工"); }
                    output.Append($"　{offer.Label}");
                }
            }
            if (cases == 0) { output.Append("目前沒有緊急救護派工"); }
            return output.ToString();
        }
    }
}
