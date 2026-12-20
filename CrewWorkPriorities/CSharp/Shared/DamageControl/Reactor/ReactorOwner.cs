// contract 2.22.8 C0 (SPEC-2.22.8 §3.7, §4.3); body K3. The reactor's single owner: the Fuel kind becomes the owner kind (one
// key per reactor of our home subs, its class by the most urgent need, MaxHands 1, re-priced and never re-keyed), its mode
// from ReactorRules.Mode with the OwnerHold dwell, one objective at a time (Cool/PowerUp/Auto: vanilla operate with
// Override false, AIObjectiveReactorOwner; Swap: the 2.20.7 rod job, AIObjectiveSwapRod, cut D-8.29; Ward:
// AIObjectiveFuelWatch; Leave: none, Meltdown's AIObjectiveLeaveBlast takes everyone out). App/Wiring calls Publish once a
// second in the board phase (its own try and perf slot); App/BoardKinds defines Spec. The work is in ReactorFuel.Owner*.cs
// (the seat lives with the reactor's watch); this class is the face the rest of the mod reads.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): the reactor's one owner (&lt;BoardFixes reactorowner&gt;).</summary>
    internal static class ReactorOwner
    {
        /// <summary>The owner runs this round (&lt;BoardFixes reactorowner&gt; latched, the warden and the Fuel kind on, the server).</summary>
        internal static bool On => ReactorFuel.OwnerOn;

        /// <summary>
        /// The bot that owns <paramref name="reactor"/> now (null: nobody): the owner lease's holder; off, 2.22.7's hand
        /// (DamageControl.ReactorHand).
        /// </summary>
        internal static Character Of(Item reactor) => On ? ReactorFuel.OwnerOf(reactor) : DamageControl.ReactorHand(reactor);

        /// <summary>The owner's mode on <paramref name="reactor"/> (Ward when the owner is off or the reactor isn't watched).</summary>
        internal static ReactorMode Mode(Item reactor) => ReactorFuel.OwnerMode(reactor);

        /// <summary>The owner kind's spec (the Fuel kind): the warden's callbacks whenever the owner is off or minds the fuel.</summary>
        internal static KindSpec Spec() => ReactorFuel.OwnerSpec();

        /// <summary>Publishes each reactor's owner offer, re-priced by its need (hot path: no LINQ, no allocation but a label on a mode change).</summary>
        internal static void Publish(double now) => ReactorFuel.PublishOwners(now);

        /// <summary>
        /// The owner lease's actuation: none. The owner's objectives are started, switched and stopped by its seat at the
        /// holder's safe point (one lease, several executors in turn), which the actuator (one run per lease, no mode change)
        /// can't do; so the kind defines no Act and this stays null by design.
        /// </summary>
        internal static Actuation Act(BoardLease lease) => null;

        /// <summary>PriorityRules set a non-owner's autonomous reactor operate to 0 (counted, said once a minute per bot).</summary>
        internal static void NoteNonOwnerZero(Character bot) => ReactorFuel.NoteNonOwnerZero(bot);

        /// <summary>
        /// The bot may run an autonomous (un-ordered) operate objective on <paramref name="reactor"/>: the owner is off, it is
        /// the owner, or the owner does not claim the reactor's controls (not watched, e.g. the home station's; no operate or swap
        /// offer standing and the held seat in none of those modes: a warden only watching the fuel claims nothing, recheck 2
        /// r2a-3). PriorityRules sets the others' to 0 (2.22.8 review reactor-power-5, D-8.31).
        /// </summary>
        internal static bool MayOperate(Character bot, Item reactor)
        {
            if (!On || reactor == null) { return true; }
            return ReactorFuel.OwnerOf(reactor) == bot || !ReactorFuel.OwnerClaims(reactor);
        }

        /// <summary>The round line (§10.2 反應爐; "" while the owner is off and never granted).</summary>
        internal static string RoundLine() => ReactorFuel.OwnerRoundLine();

        /// <summary>Self-check 反應爐 (§10.3): the failures are added to <paramref name="problems"/>.</summary>
        internal static void SelfCheck(List<string> problems) => ReactorFuel.OwnerSelfCheck(problems);

        /// <summary>RESULT reactor_owners: owner grants this round.</summary>
        internal static int Owners => ReactorFuel.OwnerGrants;

        /// <summary>RESULT reactor_nonowner: non-owner autonomous operates set to 0 this round.</summary>
        internal static int NonOwnerZeroed => ReactorFuel.NonOwnerZeroed;
    }
}
