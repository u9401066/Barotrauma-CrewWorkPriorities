// 2.21.1 (1g): the words of a lost patient's evidence (Q4); the record is Audit.Lost (Q1).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.21.1 (1g): the evidence of a patient lost while the crew watched them (who was near and free, who treated, the lease, the clock).</summary>
    internal static partial class Patients
    {
        /// <summary>The patients whose loss was recorded this round (once each: the near watch or the Treat task's end).</summary>
        private static readonly HashSet<int> lostSaid = new HashSet<int>();

        /// <summary>
        /// The words of a lost patient's evidence, from the near-watch record when there is one (<paramref name="watched"/>;
        /// <paramref name="freeSince"/>: since when a free crewmate stood in their room, NaN none seen; <paramref name="treatedAt"/>:
        /// when anyone last treated them, NaN nobody since <paramref name="firstSeen"/>, when the watch first saw them urgent;
        /// <paramref name="free"/>: who that free crewmate was), the Treat lease (holder, state, how long) and the last
        /// published clock: "Brady 在同一間有空 12 秒；8 秒前最後有人處理；救治租約：Jina（暫停：反射動作（逃生），拿了 30 秒）；時鐘 4 秒".
        /// Without a near-watch record (never urgent, not the crew's full care) it says so instead of "nobody free".
        /// </summary>
        internal static string LostEvidence(Character patient, bool watched, double freeSince, double treatedAt, double firstSeen, string free)
        {
            if (patient == null) { return ""; }
            double now = Timing.TotalTime;
            var parts = new List<string>();
            if (!watched) { parts.Add("沒有近距監看的紀錄（不知道旁邊有沒有空著的人、有沒有人處理過）"); }
            else
            {
                parts.Add(double.IsNaN(freeSince) ? "同一間沒有空著的人" : $"{free ?? "?"} 在同一間有空 {now - freeSince:0} 秒");
                parts.Add(!double.IsNaN(treatedAt) ? $"{now - treatedAt:0} 秒前最後有人處理"
                    : double.IsNaN(firstSeen) ? "不知道有沒有人處理過" : $"被看到危急 {now - firstSeen:0} 秒，從沒有人處理");
            }
            var lease = Leases.Holder(TreatKey(patient));
            parts.Add(lease?.Bot == null ? "沒有人拿救治租約"
                : $"救治租約：{lease.Bot.Name}（{LeaseWords(lease)}，拿了 {now - lease.GrantedAt:0} 秒）");
            parts.Add(careOffers.TryGetValue(patient.ID, out var v)
                ? $"時鐘 {(float.IsInfinity(v.Offer.Clock) ? "沒有" : $"{v.Offer.Clock:0} 秒")}（{v.Offer.Class}）" : "沒有救治工作");
            return string.Join("；", parts);
        }

        /// <summary>A lease's state in words ("在路上", "在處理", "暫停：…").</summary>
        private static string LeaseWords(BoardLease lease) => lease.State switch
        {
            LeaseState.Travelling => "在路上",
            LeaseState.Working => "在處理",
            LeaseState.Parked => $"暫停：{lease.ParkWhy}",
            _ => "交接中",
        };

        /// <summary>
        /// A patient's Treat task ended with their death (Patients.Publish): the loss is recorded unless the near watch
        /// already did (once per patient), and the task's outcome is Lost. False: not a death (Gone or Done as before).
        /// </summary>
        private static bool LostNow(Character p)
        {
            if (p == null || !p.IsDead) { return false; }
            if (lostSaid.Add(p.ID)) { Audit.Lost(p, Audit.Mechanism.Treat, LostEvidence(p, false, double.NaN, double.NaN, double.NaN, null)); }
            return true;
        }
    }
}
