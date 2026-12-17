// 2.22.2 K3 (ADDENDUM §15.4, §19.3, §19.4, §20): the enemy vessel's part of the live check's group "敵我、補丁與敵船" (called
// from DevTest.PatchSmoke). Read-only on this round's real vessels, leases and offers; only failures print. Nothing to check
// (no enemy vessel this round) leaves the group's other checks to count.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The enemy vessel in this round: its signals against vanilla's own state, and no boarding while it fires.</summary>
    internal static partial class DevTest
    {
        /// <summary>The enemy vessel's checks (only while &lt;IncidentFixes enemyvessel&gt; is on and a vessel was seen).</summary>
        private static void EnemyVesselSmoke()
        {
            if (!Fixes.IncidentEnemyVessel.On || EnemyVessel.Seen.Count == 0) { return; }
            AbleTurretsCheck();
            NoBoardingWhileFiringCheck();
        }

        /// <summary>
        /// §19.3 (APPROX A11): every turret the vessel's signals count as able to fire, read again in this frame, is whole
        /// (condition &gt; 0) and has power by vanilla's own test (Turret.HasPowerToShoot, ds_all.cs 253502 @ v1.15.40.0).
        /// </summary>
        private static void AbleTurretsCheck()
        {
            var wrong = new List<string>();
            int counted = 0;
            foreach (var v in EnemyVessel.Seen)
            {
                if (v.Sub == null || v.Sub.Removed) { continue; }
                EnemyVessel.ReadAgain(v);
                foreach (var item in v.Able)
                {
                    counted++;
                    var turret = item.GetComponent<Turret>();
                    if (item.Removed || item.Condition <= 0f || turret == null || !turret.HasPowerToShoot()) { wrong.Add($"{v.Name} 的 {item.Name}（狀態 {item.Condition:0}）"); }
                }
            }
            if (counted == 0) { return; }
            Check($"敵船：算成能開火的砲塔 {counted} 座都有電、沒壞", wrong.Count == 0, string.Join("、", wrong.Take(6)));
        }

        /// <summary>
        /// §19.4: no Boarding or Extract lease while its vessel is Working, and every such offer on the feed of a Working vessel
        /// is blocked ("敵船砲塔還在開火").
        /// </summary>
        private static void NoBoardingWhileFiringCheck()
        {
            var wrong = new List<string>();
            int seen = 0;
            foreach (var lease in Leases.Table)
            {
                if (lease == null || !lease.Live || (lease.Kind != WorkKind.Boarding && lease.Kind != WorkKind.Extract)) { continue; }
                seen++;
                if (Working(lease.Key.Target)) { wrong.Add($"{lease.Bot?.Name} 拿著 {lease.Label}"); }
            }
            foreach (var kind in new[] { WorkKind.Boarding, WorkKind.Extract })
            {
                foreach (var entry in WorkFeed.OfKind(kind))
                {
                    seen++;
                    if (Working(entry.Offer.Key.Target) && entry.State != FeedState.Blocked && Sides.PlaceOf(Entity.FindEntityByID((ushort)entry.Offer.Key.Target) as Character) == CrewWorkPriorities.Place.EnemyVessel)
                    {
                        wrong.Add($"{entry.Offer.Label} 沒擋");
                    }
                }
            }
            if (seen == 0) { return; }
            Check("敵船：砲塔還在開火時沒有登艦／拖出的租約，工作也擋著", wrong.Count == 0, string.Join("；", wrong.Take(6)));
        }

        /// <summary>The vessel of the character a Boarding or Extract key names is in Working.</summary>
        private static bool Working(int characterId)
        {
            int key = EnemyVessel.VesselOfTarget(characterId);
            return key != 0 && IncidentBook.State(IncidentKind.EnemyVessel, key) == IncidentState.Working;
        }
    }
}
