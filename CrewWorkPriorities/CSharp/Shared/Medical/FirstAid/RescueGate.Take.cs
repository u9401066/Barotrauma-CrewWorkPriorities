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
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;): the nearest item of the first of <paramref name="ids"/> (in the order given:
        /// the best remedy first) that has one lying at home on the other side of the dock from where the treatment happens
        /// (the patient's side, else the rescuer's) and that may be brought over for a rescue (<see cref="HomeScope.RescueAcross"/>:
        /// the consumer's own, the other place's only while the consumer has none usable at home), not in anyone's hands. Null:
        /// none, the switch off, or our station not joined. An errand fetches that very item (vanilla's search by identifier
        /// would not cross the dock). 2.22.10.1 review (medical-r1-1): a nearer painkiller no longer beats the needle further away.
        /// Review round 8 (correct-r8-2): one next to a source of harm as <see cref="Reachable"/>'s last resort, for a patient
        /// whose life is at stake now and only when no safe one of any of <paramref name="ids"/> is there (as
        /// <see cref="NearestTakeable"/>); correct-r8-4: none for a treatment away.
        /// </summary>
        internal static Item NearestAcross(IReadOnlyCollection<Identifier> ids, Character rescuer, Character patient)
        {
            if (!Fixes.CareBringAcross.On || rescuer == null || ids == null || ids.Count == 0 || HomeScope.Station == null || !HomeScope.Joined) { return null; }
            RefreshAboard();
            var (_, consumer) = Where(rescuer, patient, out var place);
            return Across(ids, rescuer, patient, place, consumer, false) ?? (LastResort(patient) ? Across(ids, rescuer, patient, place, consumer, true) : null);
        }

        /// <summary><see cref="NearestAcross"/>'s search, next to a source of harm too when <paramref name="risky"/>.</summary>
        private static Item Across(IReadOnlyCollection<Identifier> ids, Character rescuer, Character patient, HomePlace place, HomePlace consumer, bool risky)
        {
            foreach (var id in ids)
            {
                if (!Aboard(id, out var items)) { continue; }
                // The consumer's own anywhere at home: then the other place's stays where it is.
                bool own = items.Any(i => i.GetRootInventoryOwner() is not Character && Loose(i, rescuer, risky) && Lying(i) != HomePlace.Away && Owner(i) == consumer);
                Item best = null;
                float bestDistance = float.MaxValue;
                foreach (var item in items)
                {
                    if (item.GetRootInventoryOwner() is Character || !Loose(item, rescuer, risky) ||
                        !HomeScope.RescueAcross(Lying(item), place, HomeScope.Origin(item, quiet: true), consumer, own)) { continue; }
                    float d = Microsoft.Xna.Framework.Vector2.DistanceSquared(item.WorldPosition, (patient ?? rescuer).WorldPosition);
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = item;
                    }
                }
                if (best != null) { return best; }
            }
            return null;
        }

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;, from <see cref="CanGive"/>): a remedy for a patient whose life is at stake lies at
        /// home only on the other side of the dock (<see cref="NearestAcross"/>), so a caregiver at home asks for that one item to
        /// be brought (Resuscitation.AskAcross: the Help task, as the CPR runner's). What it asks for: the best life-saver
        /// (<see cref="Resuscitation.IsLifeSaver"/>, or the renewal of a hold that wears off: <see cref="Triage.WearingOff"/>) when
        /// none of them can be taken on the treatment's side, also while something minor can (<paramref name="lifeOnly"/>);
        /// with no life-saver usable, for an urgent patient with nothing at hand, the best usable item. Only one identifier:
        /// the runner fetches that item and the errand ends once the rescuer holds one of it. Only a rescuer the first-aid
        /// check lets go (<see cref="FirstAidRules.MayGo"/>), and not while another bot holds the patient's Treat lease: the
        /// item goes into the hands that treat. True while that errand is asked for.
        /// </summary>
        private static bool BringAcross(Character rescuer, Character patient, Dictionary<Identifier, float> usable, bool lifeOnly)
        {
            if (!Fixes.CareBringAcross.On || rescuer == patient || usable.Count == 0 || HomeScope.Station == null || !HomeScope.Joined ||
                !WorldState.IsCaregiver(rescuer) || !HomeScope.IsAtHome(rescuer)) { return false; }
            if (!FirstAidRules.MayGo(rescuer, patient) || (Leases.Holder(Patients.TreatKey(patient))?.Bot is Character holder && holder != rescuer)) { return false; }
            var renew = Triage.WearingOff(patient) && Triage.LapseOf(patient) is Triage.Lapse l ? new HashSet<Identifier>(Resuscitation.SaversFor(l.Affliction)) : null;
            var ranked = usable.Where(p => p.Value > 0f && !ItemBans.Banned(p.Key)).OrderByDescending(p => p.Value).Select(p => p.Key).ToList();
            var life = ranked.Where(id => Resuscitation.IsLifeSaver(id, patient) || renew?.Contains(id) == true).ToList();
            if (lifeOnly && (life.Count == 0 || life.Any(id => Reachable(id, rescuer, patient)))) { return false; }
            var ids = life.Count > 0 ? life : Patients.IsUrgent(patient) ? ranked : null;
            if (ids == null || NearestAcross(ids, rescuer, patient) is not Item item) { return false; }
            return Resuscitation.AskAcross(rescuer, patient, new[] { item.Prefab.Identifier }, item, Timing.TotalTime);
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
            var (_, consumer) = Where(rescuer, null, out var place);
            bool own = count > 0 || items.Any(i => i.GetRootInventoryOwner() is not Character && Loose(i, rescuer, false) && Lying(i) != HomePlace.Away && Owner(i) == consumer);
            return count + items.Count(i => i.GetRootInventoryOwner() is not Character && Loose(i, rescuer, false) &&
                HomeScope.RescueAcross(Lying(i), place, HomeScope.Origin(i, quiet: true), consumer, own));
        }
    }
}
