using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Where a life-saver is fetched from: the nearest one the rescuer may take, or (2.22.10.1) one to bring over the dock.</summary>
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
                if (!Aboard(id, out var items)) { continue; }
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
                    if (!Aboard(id, out var items)) { continue; }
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

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;): the nearest item of <paramref name="ids"/> that lies at home on the other side
        /// of the dock from where the treatment happens (the patient's side, else the rescuer's) and may be brought over for a
        /// rescue (<see cref="HomeScope.RescueAcross"/>: the consumer's own, the other place's only while the consumer has none
        /// usable at home), not in anyone's hands. Null: none, the switch off, or our station not joined. An errand fetches
        /// that very item (vanilla's search by identifier would not cross the dock).
        /// </summary>
        internal static Item NearestAcross(IReadOnlyCollection<Identifier> ids, Character rescuer, Character patient)
        {
            if (!Fixes.CareBringAcross.On || rescuer == null || ids == null || ids.Count == 0 || HomeScope.Station == null || !HomeScope.Joined) { return null; }
            RefreshAboard();
            var (side, consumer) = Where(rescuer, patient);
            Item best = null;
            float bestDistance = float.MaxValue;
            foreach (var id in ids)
            {
                if (!Aboard(id, out var items)) { continue; }
                // The consumer's own anywhere at home: then the other place's stays where it is.
                bool own = items.Any(i => i.GetRootInventoryOwner() is not Character && Loose(i, rescuer, false) && Lying(i) != HomePlace.Away && Owner(i) == consumer);
                foreach (var item in items)
                {
                    if (item.GetRootInventoryOwner() is Character || !Loose(item, rescuer, false) ||
                        !HomeScope.RescueAcross(Lying(item), side, HomeScope.Origin(item, quiet: true), consumer, own)) { continue; }
                    float d = Microsoft.Xna.Framework.Vector2.DistanceSquared(item.WorldPosition, (patient ?? rescuer).WorldPosition);
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = item;
                    }
                }
            }
            return best;
        }

        /// <summary>Whose the item is at home: its record, or (what came from away) the place it lies in.</summary>
        private static HomePlace Owner(Item item) => HomeScope.Origin(item, quiet: true) is var o && o != HomePlace.Away ? o : Lying(item);

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;): one the rescuer may take where it is (<see cref="Reachable"/>) or, the switch
        /// on, one on the other side of the dock it can fetch as that very item (an operation's tools and sutures: the surgeon
        /// fetches before it walks to the patient).
        /// </summary>
        internal static bool ReachableOrAcross(Identifier id, Character rescuer) =>
            Reachable(id, rescuer) || NearestAcross(new[] { id }, rescuer, null) != null;

        /// <summary><see cref="ReachableCount"/> plus, the switch on, the loose ones on the other side of the dock it may bring over.</summary>
        internal static int ReachableOrAcrossCount(Identifier id, Character rescuer)
        {
            int count = ReachableCount(id, rescuer);
            if (!Fixes.CareBringAcross.On || rescuer == null || HomeScope.Station == null || !HomeScope.Joined || !Aboard(id, out var items)) { return count; }
            var (side, consumer) = Where(rescuer, null);
            bool own = count > 0 || items.Any(i => i.GetRootInventoryOwner() is not Character && Loose(i, rescuer, false) && Lying(i) != HomePlace.Away && Owner(i) == consumer);
            return count + items.Count(i => i.GetRootInventoryOwner() is not Character && Loose(i, rescuer, false) &&
                HomeScope.RescueAcross(Lying(i), side, HomeScope.Origin(i, quiet: true), consumer, own));
        }
    }
}
