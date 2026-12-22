using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Where a life-saver is fetched from: the nearest one the rescuer may take, or (2.22.10.1) one to bring over the dock.
    /// 2.22.10.2 K1: the search is SupplySource's (Pick, PickOnSide, PickAcross, Has, Count); what is left here are the rescue
    /// gate's errand over the dock (<see cref="BringAcross"/>) and thin adapters for callers that have not moved yet (the
    /// integration deletes them once K2 asks SupplySource itself).
    /// </summary>
    internal static partial class RescueGate
    {
        /// <summary>
        /// 2.21.0 g2: the nearest item of <paramref name="ids"/> the rescuer may take where the treatment happens, not in anyone's
        /// hands (null: none). 2.22.10.2 K1 adapter: SupplySource.PickOnSide with <see cref="GateAsk"/>.
        /// </summary>
        internal static Item NearestTakeable(IReadOnlyCollection<Identifier> ids, Character rescuer, Character patient) =>
            rescuer == null || ids == null || ids.Count == 0 ? null : SupplySource.PickOnSide(ids.ToList(), GateAsk(rescuer, patient), out _);

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;): the nearest item of the first of <paramref name="ids"/> (the best remedy first)
        /// that lies at home on the other side of the dock and may be brought over for a rescue. 2.22.10.2 K1 adapter:
        /// SupplySource.PickAcross with <see cref="AcrossAsk"/> (a life at stake: the switch, the station joined, not away).
        /// </summary>
        internal static Item NearestAcross(IReadOnlyCollection<Identifier> ids, Character rescuer, Character patient) =>
            rescuer == null || ids == null || ids.Count == 0 ? null : SupplySource.PickAcross(ids.ToList(), AcrossAsk(rescuer, patient), out _);

        /// <summary>
        /// 2.22.10.2 K1: the ask of an errand over the dock: fetched by name, a life at stake (so with &lt;CareFixes bringacross&gt; on
        /// the other side counts), judged by the rescuer's access, the patient's Help errand's own claim no gate.
        /// </summary>
        internal static SupplyAsk AcrossAsk(Character rescuer, Character patient) =>
            SupplyAsk.Runner(rescuer, rescuer, patient, patient != null ? Resuscitation.HelpKey(patient) : default);

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;, from <see cref="CanGive"/>): a remedy for a patient whose life is at stake lies at
        /// home only on the other side of the dock, so a caregiver at home asks for that one item to be brought
        /// (Resuscitation.AskAcross: the Help task, as the CPR runner's). What it asks for: the best life-saver
        /// (<see cref="Resuscitation.IsLifeSaver"/>, or the renewal of a hold that wears off: <see cref="Triage.WearingOff"/>) when
        /// none of them can be taken on the treatment's side, also while something minor can (<paramref name="lifeOnly"/>);
        /// with no life-saver usable, for an urgent patient with nothing at hand, the best usable item. Only one identifier:
        /// the runner fetches that item and the errand ends once the rescuer holds one of it. Only a rescuer the first-aid
        /// check lets go (<see cref="FirstAidRules.MayGo"/>), and not while another bot holds the patient's Treat lease: the
        /// item goes into the hands that treat. True while that errand is asked for. 2.22.10.2 K1: the item is SupplySource's
        /// pick over the dock (best remedy first, harm only as a last resort, the consumer's own first), the one the runner fetches.
        /// </summary>
        private static bool BringAcross(Character rescuer, Character patient, Dictionary<Identifier, float> usable, bool lifeOnly)
        {
            if (!Fixes.CareBringAcross.On || rescuer == patient || usable.Count == 0 || HomeScope.Station == null || !HomeScope.Joined ||
                !WorldState.IsCaregiver(rescuer) || !HomeScope.IsAtHome(rescuer)) { return false; }
            if (!FirstAidRules.MayGo(rescuer, patient) || (Leases.Holder(Patients.TreatKey(patient))?.Bot is Character holder && holder != rescuer)) { return false; }
            var renew = Triage.WearingOff(patient) && Triage.LapseOf(patient) is Triage.Lapse l ? new HashSet<Identifier>(Resuscitation.SaversFor(l.Affliction)) : null;
            var ranked = usable.Where(p => p.Value > 0f && !ItemBans.Banned(p.Key)).OrderByDescending(p => p.Value).Select(p => p.Key).ToList();
            var life = ranked.Where(id => Resuscitation.IsLifeSaver(id, patient) || renew?.Contains(id) == true).ToList();
            var gate = GateAsk(rescuer, patient);
            if (lifeOnly && (life.Count == 0 || life.Any(id => SupplySource.Has(id, gate)))) { return false; }
            var ids = life.Count > 0 ? life : Patients.IsUrgent(patient) ? ranked : null;
            if (ids == null || SupplySource.PickAcross(ids, AcrossAsk(rescuer, patient), out _) is not Item item) { return false; }
            return Resuscitation.AskAcross(rescuer, patient, new[] { item.Prefab.Identifier }, item, Timing.TotalTime);
        }

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;): one the rescuer may take where it is or, the switch on, one on the other side of
        /// the dock it can fetch as that very item (an operation's tools and sutures). 2.22.10.2 K1 adapter: SupplySource.Has with
        /// <see cref="SurgeonAsk"/> (kept until K2's surgery asks SupplySource itself).
        /// </summary>
        internal static bool ReachableOrAcross(Identifier id, Character rescuer) => rescuer != null && SupplySource.Has(id, SurgeonAsk(rescuer));

        /// <summary>How many it carries, may take on its side and may bring over the dock (2.22.10.2 K1 adapter: SupplySource.Count with <see cref="SurgeonAsk"/>).</summary>
        internal static int ReachableOrAcrossCount(Identifier id, Character rescuer) => rescuer == null ? 0 : SupplySource.Count(id, SurgeonAsk(rescuer));

        /// <summary>
        /// 2.22.10.2 K1: the surgeon's ask as 2.22.10.1's ReachableOrAcross had it: no patient (the surgeon's own side and the crew's
        /// stock), fetched by name, over the dock with &lt;CareFixes bringacross&gt; on.
        /// </summary>
        private static SupplyAsk SurgeonAsk(Character surgeon) => new SupplyAsk(surgeon, surgeon, null, null, DrawNeed.Rescue, life: true);
    }
}
