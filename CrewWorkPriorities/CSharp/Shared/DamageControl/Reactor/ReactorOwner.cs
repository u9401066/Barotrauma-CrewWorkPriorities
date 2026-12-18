// contract 2.22.8 C0 (SPEC-2.22.8 §3.7, §4.3); body K3. The reactor's single owner: the Fuel kind becomes the owner kind (one
// key per reactor of our home subs, its class by the most urgent need, MaxHands 1, re-priced and never re-keyed), its mode
// from ReactorRules.Mode with the OwnerHold dwell, one objective at a time (Cool/PowerUp/Auto: vanilla operate with
// Override false; Swap: AIObjectiveSwap's rod mode; Ward: AIObjectiveFuelWatch; Leave: AIObjectiveLeaveBlast). App/Wiring
// calls Publish once a second in the board phase (its own try and perf slot); App/BoardKinds defines Spec. C0: Of is
// DamageControl.ReactorHand, Mode is Ward, Publish does nothing, Spec is the 2.22.5 warden's.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): the reactor's one owner (&lt;BoardFixes reactorowner&gt;).</summary>
    internal static class ReactorOwner
    {
        /// <summary>The bot that owns <paramref name="reactor"/> now (null: nobody). C0: DamageControl.ReactorHand.</summary>
        internal static Character Of(Item reactor) => DamageControl.ReactorHand(reactor);

        /// <summary>The owner's mode on <paramref name="reactor"/>. C0 stub: Ward.</summary>
        internal static ReactorMode Mode(Item reactor) => ReactorMode.Ward;

        /// <summary>The owner kind's spec (K3: the owner's offer, appraisal and acts). C0: the 2.22.5 warden spec, unchanged.</summary>
        internal static KindSpec Spec() => ReactorFuel.WardenSpec();

        /// <summary>Publishes each reactor's owner offer, re-priced by its need (hot path: no LINQ, no allocation). C0 stub: nothing.</summary>
        internal static void Publish(double now)
        {
        }

        /// <summary>The owner lease's actuation for the current mode. C0 stub: none.</summary>
        internal static Actuation Act(BoardLease lease) => null;
    }
}
