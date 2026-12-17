// 2.22.2 (K4): the board jobs, the post-battle checklist and salvage, checked on this round's real state (read-only, only
// failures print). Called from ActuatorSmoke (the group "執行器與戰後").
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The live check of the board jobs, the checklist and salvage (2.22.2, K4).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Salvage only while the vessel is Closed, only from an enemy vessel (never ours, a station, an outpost, a friendly sub),
        /// never from a player's body or a crew member's; a job's lease has a job; the checklist line follows a Closed vessel.
        /// </summary>
        private static void JobsSmoke()
        {
            foreach (var pair in WreckSalvage.Taking)
            {
                var lease = pair.Key;
                var item = pair.Value;
                if (!lease.Live || item == null || item.Removed) { continue; }
                if (WorldState.IsCrewSub(item.Submarine)) { continue; }
                var sub = item.Submarine;
                Check($"拾回：{item.Name} 在敵船上（不是我們、哨站、友方的船）", sub != null && WreckSalvage.Salvageable(sub), sub?.Info?.Name ?? "沒有船");
                Check($"拾回：{item.Name} 的敵船事故是已肅清", sub != null && IncidentBook.State(IncidentKind.EnemyVessel, sub.ID) == IncidentState.Closed);
                var owner = item.GetRootInventoryOwner() as Character;
                Check($"拾回：{item.Name} 不在玩家或船員身上", owner == null || owner == lease.Bot || (!owner.IsPlayer && !owner.IsRemotePlayer && !Sides.IsCrew(owner)), owner?.Name ?? "");
            }
            foreach (var lease in Leases.Table)
            {
                if (lease.Kind != WorkKind.Job || !lease.Live || Actuator.Of(lease) == null) { continue; }
                Check($"工作：{lease.Bot?.Name} 的 {lease.Label} 有對應的工作", BoardJobs.OfLease(lease) != null);
            }
            if (PostBattle.Lists > 0) { Check("戰後清單：有內容", PostBattle.LastLine.Length > 0); }
        }
    }
}
