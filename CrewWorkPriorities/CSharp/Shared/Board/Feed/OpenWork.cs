// 2.21.1 (S1, review fixes 2): who is on an offer's work, matched on the work and not the room; one rule for the backlog
// (人手) and the clock watch (時鐘沒人扛), so the two never disagree about an open offer.
using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// An offer (above all an open, read-only one: a damage-control threat or a fire nobody was sent to) is carried by whoever
    /// does its work: a lease of the same work (<see cref="WorkKey.SameWork"/>: kind and target, and the duty of a
    /// damage-control duty: a pump duty or a fire fighter in the room doesn't seal its breach), a bot whose current work
    /// aims at it (vanilla: the burning room for a fire, its item, its patient, a breach of its room for a weld), or a
    /// player seen on it (welding there, at its device, holding an extinguisher in the burning room).
    /// </summary>
    internal static class OpenWork
    {
        /// <summary>Wired by App: active treatment that has taken over from the Treat lease.</summary>
        internal static Func<Character, Character> Bedside;

        /// <summary>Only the patient's primary offer. Its runner or a second patient's offer still needs a separate hand.</summary>
        internal static Character TreatmentHand(in WorkOffer o) =>
            o.Key.Kind == WorkKind.Treat && o.Key.Sub == 0 && o.Key.Target > 0 && o.Key.Target <= ushort.MaxValue &&
            Entity.FindEntityByID((ushort)o.Key.Target) is Character p ? Bedside?.Invoke(p) : null;

        /// <summary>Vanilla's tag of a fire extinguisher.</summary>
        private static readonly Identifier ExtinguisherTag = "fireextinguisher".ToIdentifier();

        /// <summary>Who carries the offer's work now, in words ("Bot1 的租約", "Bot2（原版）", "玩家 Player1"); null: nobody.</summary>
        internal static string Carrier(in WorkOffer o)
        {
            if (TreatmentHand(o) is Character hand) { return $"{hand.Name} 治療中"; }
            if (Leases.Holder(o.Key) is BoardLease holder && LeaseDoes(holder, o)) { return $"{holder.Bot?.Name} 的租約"; }
            foreach (var l in Leases.Table)
            {
                if (LeaseDoes(l, o)) { return $"{l.Bot?.Name} 的租約"; }
            }
            foreach (var bot in Roster.Bots)
            {
                var current = (bot.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
                if (current != null && AimDoes(Executor.AimOf(current), o)) { return $"{bot.Name}（原版）"; }
            }
            foreach (var p in Roster.Players)
            {
                if (PlayerDoes(p, o)) { return $"玩家 {p.Name}"; }
            }
            return null;
        }

        /// <summary>Only an active, able holder can cover a casualty. A parked assignment still needs another hand.</summary>
        internal static Character CareHolder(BoardLease lease) =>
            lease != null && lease.Live && lease.State != LeaseState.Parked &&
            lease.Bot is Character c && !c.Removed && !c.IsDead && !c.IsIncapacitated ? c : null;

        /// <summary>A live lease does the offer's work (same kind and target; a damage-control duty: the same duty).</summary>
        internal static bool LeaseDoes(BoardLease l, in WorkOffer o) =>
            l != null && l.Live && WorkKey.SameWork(l.Key, o.Key) && (o.Key.Kind != WorkKind.Treat || CareHolder(l) != null);

        /// <summary>
        /// What a bot's current work aims at (Executor.AimOf) is the offer's work: a fire's room for a fire; its target for
        /// anything else (an item, a patient; never a room, which a fire fighter also aims at); for a weld (WorkNeeds.Welder)
        /// also a breach of its room.
        /// </summary>
        internal static bool AimDoes(Entity aim, in WorkOffer o)
        {
            if (aim == null) { return false; }
            if (o.Key.Kind == WorkKind.FireTeam) { return aim is Hull room && room.ID == o.Key.Target; }
            if (aim is not Hull && aim.ID == o.Key.Target) { return true; }
            if ((o.Needs & WorkNeeds.Welder) == 0 || aim is not Gap gap) { return false; }
            int site = o.SiteHull, target = o.Key.Target;
            return gap.linkedTo.Any(e => e != null && (e.ID == site || e.ID == target));
        }

        /// <summary>
        /// A player is seen on the offer's work: welding in its room (a weld), at its target (a device, the reactor, a patient,
        /// a seat), or, for a fire, holding an extinguisher in the burning room.
        /// </summary>
        internal static bool PlayerDoes(Character p, in WorkOffer o)
        {
            if (p == null) { return false; }
            if (o.Key.Kind == WorkKind.FireTeam) { return p.CurrentHull?.ID == o.Key.Target && Extinguishing(p); }
            int at = PlayerWatch.DoingTarget(p);
            if (at == 0) { return false; }
            if (PlayerWatch.Doing(p) == PlayerDoing.Welding) { return (o.Needs & WorkNeeds.Welder) != 0 && (at == o.SiteHull || at == o.Key.Target); }
            return at == o.Key.Target;
        }

        /// <summary>On its feet with a fire extinguisher in hand (fighting a fire, not threatened by it).</summary>
        internal static bool Extinguishing(Character c) =>
            c != null && !c.IsDead && !c.IsIncapacitated && c.HeldItems.Any(i => i != null && i.HasTag(ExtinguisherTag));
    }
}
