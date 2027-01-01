using Barotrauma;
using System;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>On-demand view of the main work board. These jobs share the patient's entity id.</summary>
    internal static partial class BoardConsole
    {
        /// <summary>Only patient-keyed jobs belong in a rescue group.</summary>
        private static string RescueRole(WorkKey key) => key.Kind switch
        {
            WorkKind.Treat when key.Sub == 0 => "主救",
            WorkKind.Help => "送藥",
            WorkKind.Carry => "搬運",
            WorkKind.Extract => "撤離",
            WorkKind.Job when key.Sub == RetrievalSource => "出艙救援",
            _ => null
        };

        /// <summary>Group the active medical and retrieval jobs by patient, including blocked tasks.</summary>
        private static string Emergency()
        {
            var output = new StringBuilder(Tag);
            int cases = 0;
            foreach (var team in WorkFeed.Live()
                .Where(e => RescueRole(e.Offer.Key) != null)
                .GroupBy(e => e.Offer.Key.Target)
                .Where(g => g.Any(e => e.Offer.Class == WorkClass.Life))
                .OrderBy(g => g.Min(e => e.Offer.HasClock ? e.Offer.Clock : float.PositiveInfinity)))
            {
                if (team.Key <= 0 || team.Key > ushort.MaxValue ||
                    Entity.FindEntityByID((ushort)team.Key) is not Character p || p.Removed || p.IsDead) { continue; }
                if (cases++ > 0) { output.AppendLine(); }
                output.Append($"急救 #{team.Key} {p.Name}");
                float left = team.Min(e => e.Offer.HasClock ? e.Offer.Clock : float.PositiveInfinity);
                if (!float.IsInfinity(left)) { output.Append($"（剩 {Math.Max(0f, left):0} 秒）"); }
                // A handoff may outlive the Treat offer while a delivery or transfer still keeps the case open.
                var primary = team.FirstOrDefault(e => e.Offer.Key.Kind == WorkKind.Treat);
                var hand = OpenWork.PrimaryHand(p);
                if (hand != null)
                {
                    output.Append($"\n  主救　{hand.Name} 治療中");
                    if (primary != null) { output.Append($"　{primary.Offer.Label}"); }
                }
                foreach (var entry in team.OrderBy(e => e.Offer.Key.Kind))
                {
                    if (entry == primary && hand != null) { continue; }
                    var offer = entry.Offer;
                    var role = RescueRole(offer.Key);
                    var lease = Leases.Holder(offer.Key);
                    output.Append($"\n  {role}　");
                    if (OpenWork.CareHolder(lease) is Character assigned)
                    {
                        output.Append($"已派給{assigned.Name}");
                    }
                    else if (lease?.State == LeaseState.Parked && lease.Bot != null) { output.Append($"{lease.Bot.Name}（暫停，{lease.ParkWhy}）"); }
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
