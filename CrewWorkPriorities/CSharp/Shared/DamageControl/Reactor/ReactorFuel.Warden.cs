// target: CrewWorkPriorities/CSharp/Shared/DamageControl/Reactor/ReactorFuel.Warden.cs
// contract 2.21.0 (base commit, revision 2), filled by WP8 fuel: the spec (ReactorFuel.WardenSpec.cs), the plan and the
// publisher (ReactorFuel.WardenPlan.cs), the tick (ReactorFuel.WardenTick.cs), the record (ReactorFuel.WardenLog.cs).
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The reactor warden (2.21.0, the Fuel kind): on a main-sub reactor that can only swap one for one (full slots, manual
    /// or signal control, a bot or a player at the controls) every rod burns to about 0. While the critical rod is a leftover
    /// or has less than &lt;ReactorFuel horizon&gt; expected seconds, and a loadable next rod exists, and no danger is on
    /// (combat, boarders, a boss, a crisis, fire or deadly water in the reactor room or on the way), one bot holds a Fuel
    /// lease: a tether that keeps it within &lt;ReactorFuel leash&gt; walking seconds (far work and vanilla's far targets
    /// refused, its idle room the reactor's), the next rod staged (reserved in a cabinet beside the reactor, or in its
    /// pocket), back in time by the safe seconds-to-empty from vanilla's real consumption plus its walk, and the swap at
    /// about 1 second left (5 on the last live rod). Danger, an order, a life only it can save, or nobody able: the rod is
    /// swapped early (2.20.7), said on the radio and in the log.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>The carry ledger's owner name for a warden's pocket rod.</summary>
        private const string WardenOwner = "燃料留守";
        /// <summary>A change of the reactor's mode (add beside / swap only) counts after it held this long (a bot's visit to the controls flips it).</summary>
        private const double ModeHold = 10.0;

        /// <summary>One warden: its lease, its reactor, its objective, the staged rod and what this stretch did.</summary>
        private sealed class Warden
        {
            public BoardLease Lease;
            public Watch Watch;
            public AIObjectiveFuelWatch Objective;
            /// <summary>The next rod: reserved in place (<see cref="Cabinet"/> set) or in the warden's pocket.</summary>
            public Item Rod;
            /// <summary>The cabinet the staged rod is reserved in (null: in the pocket, or still to be picked up).</summary>
            public Item Cabinet;
            /// <summary>The pocket rod's carry-ledger claim was made.</summary>
            public bool Claimed;
            public double Since;
            /// <summary>Recalled (sticky until the swap or until there is time again); <see cref="RecallFar"/>: for being beyond the leash.</summary>
            public bool Recalled, RecallFar;
            public double RecalledAt = double.NegativeInfinity, NearAt = double.NegativeInfinity;
            /// <summary>The shortest walk back seen since the recall (presence: the walk must keep shrinking).</summary>
            public float BestWalk = float.PositiveInfinity;
            public double BestWalkAt;
            /// <summary>Walking seconds to the reactor, fetch seconds, the leash, as of the last tick.</summary>
            public float Walk = float.PositiveInfinity, Fetch, Leash;
            /// <summary>The holder's exclusive lease parked by the recall, resumed after the swap.</summary>
            public BoardLease ParkedOther;
            /// <summary>The relief granted on a big crew (<see cref="KindSpec.OnRelief"/>): the warden hands over when it arrives.</summary>
            public Character Relief;
            public bool PlayerSaid, HandoffSaid, FarNoted;
            /// <summary>Why this side ended the lease (null: the board ended it).</summary>
            public string Ending;
            /// <summary>When the lease was first seen ended (NaN: live).</summary>
            public double GoneSince = double.NaN;
            /// <summary>The early swap being made is for a danger (its own log line).</summary>
            public bool DangerSwap;
            /// <summary>When the next rod was last chosen (a failed choice is tried again after a few seconds: ChooseRod scans the items).</summary>
            public double StagedAt = double.NegativeInfinity;
            /// <summary>Failures of its objective since the last swap; since when no rod has been staged (NaN: one is).</summary>
            public int Failures;
            public double NoRodSince = double.NaN;
            public int Swaps;
            public float Wasted, HoldSeconds;
        }

        /// <summary>
        /// cwp_board legacy's round-only switch (BoardKinds.Legacy sets it; cleared at the next round): the warden and its
        /// fixes off for the round, as &lt;ReactorFuel warden="false"&gt; (2.20.7 exactly), without touching the settings.
        /// </summary>
        public static bool Legacy;

        /// <summary>The warden setting is on and not switched off for the round.</summary>
        internal static bool WardenOn => Settings.Warden && !Legacy;

        /// <summary>The wardens by reactor (at most one live lease at a time: IMPL 5.3).</summary>
        private static readonly Dictionary<Item, Warden> wardens = new Dictionary<Item, Warden>();

        /// <summary>The Fuel kind's spec (board-solved: the warden is picked from the bots' bids).</summary>
        public static KindSpec WardenSpec() => new KindSpec(WorkKind.Fuel)
        {
            Solver = KindSolver.Board,
            ParkCap = true,
            NeedOf = WardenNeed,
            Cost = WardenCost,
            Leash = () => Settings.Leash,
            Band = WardenBand,
            Present = WardenPresent,
            OnGrant = WardenGranted,
            OnPark = WardenParked,
            OnResume = WardenResumed,
            OnEnd = WardenEnded,
            OnRelief = WardenRelief
        };

        /// <summary>The bot holds a reactor's live Fuel lease.</summary>
        internal static bool IsWarden(Character c)
        {
            if (c == null || wardens.Count == 0) { return false; }
            foreach (var w in wardens.Values) { if (w.Lease.Bot == c && LeaseLive(w)) { return true; } }
            return false;
        }

        /// <summary>The bot holds this reactor's live, unparked Fuel lease (its pocket rod's claim holds while this is true).</summary>
        internal static bool IsWarden(Character c, Item reactor) =>
            c != null && reactor != null && wardens.TryGetValue(reactor, out var w) && w.Lease.Bot == c && LeaseLive(w) && !Parked(w);

        /// <summary>The lease is still the board's live lease on its key (it ends at the board; OnEnd comes at the holder's next Apply).</summary>
        private static bool LeaseLive(Warden w) => w?.Lease != null && Leases.Holder(w.Lease.Key) == w.Lease;

        /// <summary>The lease is parked (a reflex, an order, more urgent work).</summary>
        private static bool Parked(Warden w) => w.Lease.State == LeaseState.Parked;

        /// <summary>The warden state of a reactor (null: none).</summary>
        private static Warden WardenAt(Item reactor) => reactor != null && wardens.TryGetValue(reactor, out var w) ? w : null;

        /// <summary>A live warden holds this reactor (no rod job may start there: a RodJob and a FuelWatch never at once).</summary>
        internal static bool WardenHolds(Item reactor) => WardenAt(reactor) is Warden w && LeaseLive(w);

        /// <summary>The reactor a staged rod is kept for (null: not staged).</summary>
        private static Item StagedFor(Item rod)
        {
            if (rod == null || wardens.Count == 0) { return null; }
            foreach (var w in wardens.Values) { if (w.Rod == rod && LeaseLive(w)) { return w.Watch.Item; } }
            return null;
        }

        /// <summary>The rod is a warden's staged next rod (no chore, no reshelving, no recycling takes it).</summary>
        internal static bool IsStaged(Item rod) => StagedFor(rod) != null;

        /// <summary>The Fuel lease's key on a reactor.</summary>
        private static WorkKey FuelKey(Item reactor) => new WorkKey(WorkKind.Fuel, reactor.ID, 0);

        /// <summary>The watched reactor a Fuel key is about.</summary>
        private static Watch WatchOfKey(in WorkKey key)
        {
            foreach (var watch in watches.Values) { if (watch.Item.ID == key.Target) { return watch; } }
            return null;
        }

        /// <summary>The warden state of a lease (null: not one of ours).</summary>
        private static Warden WardenOf(BoardLease lease)
        {
            if (lease == null) { return null; }
            foreach (var w in wardens.Values) { if (w.Lease == lease) { return w; } }
            return null;
        }

        /// <summary>
        /// The objective is bound to a live Fuel lease of a kind that is on (else it abandons itself: no orphan after the
        /// board, the kind or the warden setting was switched off, or a lease ended without its OnEnd).
        /// </summary>
        internal static bool Bound(AIObjectiveFuelWatch objective)
        {
            if (objective == null || !Fixes) { return false; }
            foreach (var w in wardens.Values) { if (w.Objective == objective) { return LeaseLive(w); } }
            return false;
        }

        /// <summary>The objective's lease is parked (the warden waits where it is).</summary>
        internal static bool ParkedFor(AIObjectiveFuelWatch objective)
        {
            foreach (var w in wardens.Values) { if (w.Objective == objective) { return Parked(w); } }
            return false;
        }

        /// <summary>Ends this reactor's warden from this side (the reactor is gone, the setting off); local state is cleared at once if the board no longer has the lease.</summary>
        private static void EndWardenOf(Item reactor, string why)
        {
            var w = WardenAt(reactor);
            if (w == null) { return; }
            // Called outside WorkBoard.Guard (the 2.20.7 path's stand-downs): a failure strikes the kind and drops the state.
            try
            {
                if (LeaseLive(w))
                {
                    Release(w, LeaseEnd.Released, why);
                    return;
                }
                Forget(w, why);
            }
            catch (System.Exception e)
            {
                WorkBoard.Strike(WorkKind.Fuel, e);
                wardens.Remove(reactor);
            }
        }

        /// <summary>Ends the warden's lease from this side with the words said in the log (the spec's OnEnd follows at the holder's Apply).</summary>
        private static void Release(Warden w, LeaseEnd end, string why)
        {
            if (w == null) { return; }
            // 2.22.8 (K3): the owner has another mode to serve: the warden's state goes, the lease stays the owner's.
            if (LeaseLive(w) && OwnerKeeps(w, why)) { return; }
            w.Ending ??= why;
            if (LeaseLive(w)) { Leases.Release(w.Lease, end, why); }
            else { Forget(w, why); }
        }

        /// <summary>Round start: no warden, no record.</summary>
        private static void ResetWarden()
        {
            Legacy = false;
            wardens.Clear();
            stuck.Clear();
            ResetWardenLog();
        }
    }
}
