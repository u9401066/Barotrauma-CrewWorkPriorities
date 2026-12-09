using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Where a life-saver is fetched from: the nearest one the rescuer may take.</summary>
    internal static partial class RescueGate
    {
        /// <summary>
        /// 2.21.0 g2: the nearest item of <paramref name="ids"/> the rescuer may take where the treatment happens, not in
        /// anyone's hands (null: none): where the CPR runner or the rescuer itself would fetch the life-saver from.
        /// </summary>
        internal static Item NearestTakeable(IReadOnlyCollection<Identifier> ids, Character rescuer, Character patient)
        {
            if (rescuer == null || ids == null || ids.Count == 0) { return null; }
            RefreshAboard();
            var (side, consumer) = Where(rescuer, patient);
            Item best = null;
            float bestDistance = float.MaxValue;
            foreach (var id in ids)
            {
                if (!aboard.TryGetValue(id, out var items)) { continue; }
                bool own = items.Any(i => i.GetRootInventoryOwner() is not Character && MayTake(i, rescuer, side, consumer, true));
                foreach (var item in items)
                {
                    if (item.GetRootInventoryOwner() is Character || !MayTake(item, rescuer, side, consumer, own)) { continue; }
                    float d = Microsoft.Xna.Framework.Vector2.DistanceSquared(item.WorldPosition, (patient ?? rescuer).WorldPosition);
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = item;
                    }
                }
            }
            if (best == null && LastResort(patient))
            {
                foreach (var id in ids)
                {
                    if (!aboard.TryGetValue(id, out var items)) { continue; }
                    foreach (var item in items)
                    {
                        if (item.GetRootInventoryOwner() is Character || !MayTake(item, rescuer, side, consumer, false, risky: true)) { continue; }
                        float d = Microsoft.Xna.Framework.Vector2.DistanceSquared(item.WorldPosition, patient.WorldPosition);
                        if (d < bestDistance) { bestDistance = d; best = item; }
                    }
                }
            }
            return best;
        }
    }
}
