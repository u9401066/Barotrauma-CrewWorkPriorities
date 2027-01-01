using Barotrauma;
using System;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>On-demand view of the main work board. Use its existing goal links and live deadlines.</summary>
    internal static partial class BoardConsole
    {
        /// <summary>All roles of an urgent case share the goal's patient, even with composite work keys.
        /// Other life threats and timed ship incidents use the same urgency test as the scheduler.</summary>
        private static string Emergency()
        {
            var output = new StringBuilder(Tag);
            int cases = 0;
            var live = WorkFeed.Live().Select(e => (Entry: e, Link: WorkFeed.Classify?.Invoke(e.Offer.Key) ?? e.Goal)).ToList();
            foreach (var team in live.Where(x => x.Link.Kind == GoalKind.Care)
                .GroupBy(x => x.Link.Target)
                .Where(g => g.Any(x => x.Entry.Offer.Class == WorkClass.Life))
                .OrderBy(g => g.Min(x => Remaining(x.Entry))))
            {
                if (team.Key <= 0 || team.Key > ushort.MaxValue ||
                    Entity.FindEntityByID((ushort)team.Key) is not Character p || p.Removed || p.IsDead) { continue; }
                if (cases++ > 0) { output.AppendLine(); }
                output.Append($"急救 #{team.Key} {p.Name}");
                Clock(output, team.Min(x => Remaining(x.Entry)));
                var hand = OpenWork.PrimaryHand(p);
                var primary = team.FirstOrDefault(x => x.Entry.Offer.Key.Kind == WorkKind.Treat && x.Entry.Offer.Key.Sub == 0).Entry;
                if (hand != null)
                {
                    output.Append($"\n  主救　{hand.Name} 治療中");
                    if (primary != null) { output.Append($"　{primary.Offer.Label}"); }
                }
                foreach (var (entry, link) in team.OrderBy(x => x.Entry.Offer.Key.Kind).ThenBy(x => x.Entry.Offer.Key.Sub))
                {
                    if (entry == primary && hand != null) { continue; }
                    AppendRole(output, entry, link.Role);
                }
            }
            foreach (var (entry, link) in live.Where(x => x.Link.Kind != GoalKind.Care && x.Entry.Offer.Critical)
                .OrderBy(x => Remaining(x.Entry)))
            {
                if (cases++ > 0) { output.AppendLine(); }
                output.Append(entry.Offer.Class == WorkClass.Life ? "人命危急" : "船況危急");
                Clock(output, Remaining(entry));
                AppendRole(output, entry, link.Role ?? entry.Offer.Key.Kind.ToString());
            }
            if (cases == 0) { output.Append("目前沒有緊急救護或限時損管派工"); }
            return output.ToString();
        }

        private static float Remaining(FeedEntry entry) =>
            entry.Offer.HasClock ? entry.Offer.Clock : float.PositiveInfinity;

        private static void Clock(StringBuilder output, float left)
        {
            if (!float.IsInfinity(left)) { output.Append($"（剩 {Math.Max(0f, left):0} 秒）"); }
        }

        /// <summary>A block wins over a stale assignment. A notice can be covered by vanilla or a player.</summary>
        private static void AppendRole(StringBuilder output, FeedEntry entry, string role)
        {
            var offer = entry.Offer;
            var lease = Leases.Holder(offer.Key);
            output.Append($"\n  {role}　");
            if (entry.State == FeedState.Blocked) { output.Append($"受阻，{entry.Why}"); }
            else if (lease?.State == LeaseState.Parked && lease.Bot != null) { output.Append($"{lease.Bot.Name}（暫停，{lease.ParkWhy}）"); }
            else if (lease?.State == LeaseState.Relieving) { output.Append("交接中"); }
            else if (OpenWork.CareHolder(lease) is Character assigned) { output.Append($"已派給{assigned.Name}"); }
            else if (offer.Advisory) { output.Append(OpenWork.Carrier(offer) ?? "僅提示"); }
            else if (WorkBoard.DeadLetters.TryGetValue(offer.Key, out var dead)) { output.Append($"缺人，{dead.Reason}"); }
            else { output.Append("等待派工"); }
            output.Append($"　{offer.Label}");
        }
    }
}
