// target: CrewWorkPriorities/CSharp/Shared/Board/Roster/FreeNeed.cs
// contract 2.21.0 (base commit, revision 2). Owner after fan-out: WP3 roster.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>How a free test is asked (what a site of 2.20.7 checked by hand, as flags).</summary>
    [Flags]
    internal enum FreeFlags
    {
        /// <summary>Nothing special.</summary>
        None = 0,
        /// <summary>Far work (outside, an escort, a station errand, a long trip): a tethered bot refuses it.</summary>
        Far = 1,
        /// <summary>Needs both hands free.</summary>
        BothHands = 2,
        /// <summary>Must be aboard the main sub or what is docked to it (IsAvailable alone is true in open water, X9).</summary>
        Aboard = 4,
        /// <summary>A bot under a player order may be asked too (2.20.7 sites that didn't check orders).</summary>
        AllowOrdered = 8,
        /// <summary>The bot's current objective counts as free when <see cref="Roster.IdleLike"/> says so (idle, standing by).</summary>
        IdleLikeIsFree = 16,
        /// <summary>Must be on or docked to the main sub (WorldState.IsAvailable; the baseline is IsAble so bots left at our own outpost still count).</summary>
        MainSub = 32,
        /// <summary>
        /// The life floor: the asking site found nobody by its own whole test (the roster's common part and its extras), so a
        /// tether doesn't refuse this Life work (the site's second pass; Leases.Ask counts no alternatives for it).
        /// </summary>
        LifeFloor = 64,
    }

    /// <summary>The 2.20 claims a site respects (until their kind is on the board, then the lease says it), as flags.</summary>
    [Flags]
    internal enum FreeClaims
    {
        /// <summary>None.</summary>
        None = 0,
        /// <summary>Holds a battle post (Gunnery.HoldsPost).</summary>
        Post = 1,
        /// <summary>Is a gunner of any kind: post, watch, incoming, second (Gunnery.IsGunner).</summary>
        Gunner = 2,
        /// <summary>On a fire team (FireFighting.IsAssigned).</summary>
        FireTeam = 4,
        /// <summary>Has a damage-control duty (Dispatch.HasDuty).</summary>
        Duty = 8,
        /// <summary>Helping someone with air or a door (BuddyAid.IsHelping).</summary>
        Buddy = 16,
        /// <summary>Rescuing someone outside (OutsideRescue.IsRescuer).</summary>
        Rescuer = 32,
        /// <summary>Breaching out of a stuck room (SelfRescue.IsBreaching).</summary>
        Breach = 64,
        /// <summary>A Teamwork helper (Teamwork.IsHelper).</summary>
        Helper = 128,
        /// <summary>On a reactor rod job (ReactorFuel.IsRefueling).</summary>
        Refueling = 256,
        /// <summary>Escaping a fire or a blast (FireSafety.Escaping, Meltdown.Evacuating).</summary>
        Escape = 512,
        /// <summary>On one of CWP's managed trips (Executor.Trips.Active).</summary>
        Trip = 1024,
        /// <summary>Wounded or off duty (Casualty.IsWounded, Triage.OffDuty).</summary>
        Unfit = 2048,
        /// <summary>A caregiver (WorldState.IsCaregiver): kept for patients.</summary>
        Caregiver = 4096,
        /// <summary>Holds a live exclusive board lease of a more important class than the need's.</summary>
        Leased = 8192,
    }

    /// <summary>
    /// What a free test asks (phase 3): the kind and class of the work, the 2.20.7 "busy above" threshold of the site, where
    /// the work is, and which claims count. One value replaces the hand-written conditions of ~110 sites; the threshold stays
    /// per site in 2.21.0 so the swap changes no behaviour except the new leases and tethers.
    /// </summary>
    internal readonly struct FreeNeed
    {
        /// <summary>The kind of work (Errand for a 2.20 site).</summary>
        public readonly WorkKind Kind;
        /// <summary>Its class.</summary>
        public readonly WorkClass Class;
        /// <summary>Busy when the current objective (not idle) has at least this priority; NaN: not asked.</summary>
        public readonly float BusyAbove;
        /// <summary>Where the work is (null: anywhere, or unknown).</summary>
        public readonly Hull Site;
        /// <summary>How it is asked.</summary>
        public readonly FreeFlags Flags;
        /// <summary>Which claims count.</summary>
        public readonly FreeClaims Claims;

        /// <summary>Builds a need.</summary>
        public FreeNeed(WorkKind kind, WorkClass cls, float busyAbove, Hull site, FreeFlags flags, FreeClaims claims)
        {
            Kind = kind;
            Class = cls;
            BusyAbove = busyAbove;
            Site = site;
            Flags = flags;
            Claims = claims;
        }

        /// <summary>
        /// Transitional (2.22.9 K1): a swept site's need with its own threshold and claims (Errand, Upkeep class unless given),
        /// built by K2-K4 owners until their merges use the constructor; deleted at the K1 merge once LINT R36 shows no caller.
        /// </summary>
        public static FreeNeed Legacy(float busyAbove, FreeClaims claims = FreeClaims.None, FreeFlags flags = FreeFlags.None, Hull site = null,
            WorkClass cls = WorkClass.Upkeep, WorkKind kind = WorkKind.Errand) => new FreeNeed(kind, cls, busyAbove, site, flags, claims);

        /// <summary>The same need with <paramref name="extra"/> flags added (a site's life-floor pass).</summary>
        public FreeNeed With(FreeFlags extra) => new FreeNeed(Kind, Class, BusyAbove, Site, Flags | extra, Claims);

        /// <summary>The default need of a board offer: aboard unless far, its hands, unfit and escaping bots out, its site's room.</summary>
        public static FreeNeed For(in WorkOffer offer)
        {
            var site = offer.SiteHull > 0 ? Entity.FindEntityByID((ushort)offer.SiteHull) as Hull : null;
            var flags = (offer.Needs & WorkNeeds.Far) != 0 ? FreeFlags.Far : FreeFlags.Aboard;
            if ((offer.Needs & WorkNeeds.BothHands) != 0) { flags |= FreeFlags.BothHands; }
            var claims = FreeClaims.Escape | (offer.Class == WorkClass.Life ? FreeClaims.None : FreeClaims.Unfit);
            return new FreeNeed(offer.Key.Kind, offer.Class, float.NaN, site, flags, claims);
        }
    }
}
