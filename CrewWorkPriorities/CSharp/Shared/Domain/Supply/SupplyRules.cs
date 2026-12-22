// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §1.1, §2 C0; the scope proposal's WP0): the one rule for "may this item be taken for
// this ask, and if not, why", on plain facts that Logistics/Supply/SupplySource gathers from the game. Owner after C0: K1 (it
// fills SupplySource and may add facts; the gate order below and SupplyMiss are frozen, append only, a change of order goes
// into the decisionLog). Pure (structure.txt "pure Domain"): BCL only, no game type, no clock, no static state (R13).
namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.10.2 (SPEC §1.1 "one rule, one implementation"): whether one item may be taken for an ask, as the first gate it
    /// stops at (<see cref="Judge"/>), in the order of 2.22.10.1's RescueGate.MayTake and ItemGate (lock, ban, hands, machine
    /// output, harm, then the dock side and the ownership), with the 2.22.10.2 additions (broken, no access, claimed, reserve).
    /// What lies on the other side of the dock may be brought only when the ask may cross (a life at stake with
    /// &lt;CareFixes bringacross&gt; on; SupplySource sets <see cref="SupplyFacts.MayCross"/>); next to a source of harm only as a
    /// last resort (<see cref="SupplyFacts.HazardAllowed"/>: life-critical and no safe copy).
    /// </summary>
    internal static class SupplyRules
    {
        /// <summary>The first gate the item stops at (None: it may be taken), from its facts.</summary>
        internal static SupplyMiss Judge(in SupplyFacts f)
        {
            if (f.Broken) { return SupplyMiss.Broken; }
            if (f.Illegitimate) { return SupplyMiss.Stolen; }
            if (f.Locked) { return SupplyMiss.Locked; }
            if (f.NoAccess) { return SupplyMiss.NoAccess; }
            if (f.Banned) { return SupplyMiss.Banned; }
            if (f.HeldByOther) { return SupplyMiss.InHands; }
            // One the taker carries passes the rest: its own pocket is on its side, ours, and out of any machine or harm.
            if (f.Carried) { return SupplyMiss.None; }
            if (f.MachineOutput) { return SupplyMiss.MachineOutput; }
            if (f.NearHazard && !f.HazardAllowed) { return SupplyMiss.Hazard; }
            if (f.ClaimedByOther) { return SupplyMiss.Claimed; }
            if (!f.OnTreatSide && !f.MayCross) { return SupplyMiss.OtherSide; }
            if (!f.OwnershipOk) { return SupplyMiss.NotOurs; }
            if (f.BelowReserve) { return SupplyMiss.Reserve; }
            return f.Unreachable ? SupplyMiss.Unreachable : SupplyMiss.None;
        }

        /// <summary>
        /// The single, explicit reason in a console line (SPEC K1: "另一側", "上鎖", "站方", ...), Traditional Chinese like every
        /// console line; SupplySource may add the place's or holder's name.
        /// </summary>
        internal static string Words(SupplyMiss why) => why switch
        {
            SupplyMiss.None => "可以拿",
            SupplyMiss.Broken => "壞了或用完",
            SupplyMiss.Stolen => "贓物",
            SupplyMiss.Locked => "上鎖",
            SupplyMiss.NoAccess => "沒有權限",
            SupplyMiss.Banned => "禁用",
            SupplyMiss.InHands => "在別人身上",
            SupplyMiss.MachineOutput => "成品槽",
            SupplyMiss.Hazard => "危險源旁",
            SupplyMiss.Claimed => "已有人去拿",
            SupplyMiss.OtherSide => "另一側",
            SupplyMiss.NotOurs => "站方",
            SupplyMiss.Reserve => "留作備量",
            SupplyMiss.NoneAboard => "船上沒有",
            _ => "走不到",
        };

        /// <summary>
        /// Which reason to name when the copies of one item stop at different gates: the one nearest to being usable first
        /// (2.22.10.1's RescueGate.Rank, extended): in someone's hands, claimed, on the other side, by a source of harm, in a
        /// machine's output, not ours, kept as a reserve, then the hard gates.
        /// </summary>
        internal static int Rank(SupplyMiss why) => why switch
        {
            SupplyMiss.None => 0,
            SupplyMiss.InHands => 1,
            SupplyMiss.Claimed => 2,
            SupplyMiss.OtherSide => 3,
            SupplyMiss.Hazard => 4,
            SupplyMiss.MachineOutput => 5,
            SupplyMiss.NotOurs => 6,
            SupplyMiss.Reserve => 7,
            SupplyMiss.Unreachable => 8,
            SupplyMiss.Locked => 9,
            SupplyMiss.NoAccess => 10,
            SupplyMiss.Stolen => 11,
            SupplyMiss.Banned => 12,
            SupplyMiss.NoneAboard => 13,
            _ => 14,
        };
    }

    /// <summary>Why an item may not be taken for an ask (None: it may): the first gate of <see cref="SupplyRules.Judge"/>. Append only.</summary>
    internal enum SupplyMiss : byte
    {
        /// <summary>It may be taken.</summary>
        None = 0,
        /// <summary>Removed, or used up (condition 0; a medical device by its own rule).</summary>
        Broken,
        /// <summary>Stolen goods (vanilla's Illegitimate).</summary>
        Stolen,
        /// <summary>In a locked container, or a locked armory slot.</summary>
        Locked,
        /// <summary>The taker has no access to it or can't interact with it.</summary>
        NoAccess,
        /// <summary>Banned (ItemBans).</summary>
        Banned,
        /// <summary>In someone else's inventory (a lender may hand it over; not taken).</summary>
        InHands,
        /// <summary>In a fabricator's or deconstructor's output.</summary>
        MachineOutput,
        /// <summary>Next to a source of harm, and the ask is no last resort.</summary>
        Hazard,
        /// <summary>Another errand claimed this very item (SupplySource.Claim).</summary>
        Claimed,
        /// <summary>On the other side of the dock, and the ask may not cross now.</summary>
        OtherSide,
        /// <summary>The other home place's (the station's for the crew) and not to be drawn now.</summary>
        NotOurs,
        /// <summary>Taking it would leave its place below the place's reserve (an ordinary draw).</summary>
        Reserve,
        /// <summary>No way to it, or not judged (C0's stubs).</summary>
        Unreachable,
        /// <summary>2.22.10.2 review (spec-10): no copy at all (a pick found none to judge; not "copies, none reachable").</summary>
        NoneAboard,
    }

    /// <summary>
    /// The plain facts of one item for one ask (SupplySource fills them from the game; plain values only). Each is false when
    /// unknown; a fact that is only asked by some needs (the reserve) is false for the others.
    /// </summary>
    internal readonly struct SupplyFacts
    {
        /// <summary>Removed or used up.</summary>
        public readonly bool Broken;
        /// <summary>Stolen goods.</summary>
        public readonly bool Illegitimate;
        /// <summary>In a locked container or a locked armory slot.</summary>
        public readonly bool Locked;
        /// <summary>The taker has no access or can't interact with it.</summary>
        public readonly bool NoAccess;
        /// <summary>Banned.</summary>
        public readonly bool Banned;
        /// <summary>In another character's inventory.</summary>
        public readonly bool HeldByOther;
        /// <summary>In the taker's own inventory.</summary>
        public readonly bool Carried;
        /// <summary>In a machine's output.</summary>
        public readonly bool MachineOutput;
        /// <summary>Next to a known source of harm.</summary>
        public readonly bool NearHazard;
        /// <summary>The ask is a last resort (life-critical, no safe copy): harm is no gate.</summary>
        public readonly bool HazardAllowed;
        /// <summary>Another errand claimed it.</summary>
        public readonly bool ClaimedByOther;
        /// <summary>It lies on the side of the dock where it is used (or carried there).</summary>
        public readonly bool OnTreatSide;
        /// <summary>The ask may bring it over the dock (a life at stake, bringacross on, our station joined).</summary>
        public readonly bool MayCross;
        /// <summary>The ownership boundary lets this consumer have it (HomeScope's rule for the ask's need).</summary>
        public readonly bool OwnershipOk;
        /// <summary>Taking it leaves its place below the reserve the ask keeps.</summary>
        public readonly bool BelowReserve;
        /// <summary>No way to it.</summary>
        public readonly bool Unreachable;

        /// <summary>Builds the facts (named arguments at the call site; every one defaults to false).</summary>
        public SupplyFacts(bool broken = false, bool illegitimate = false, bool locked = false, bool noAccess = false, bool banned = false,
            bool heldByOther = false, bool carried = false, bool machineOutput = false, bool nearHazard = false, bool hazardAllowed = false,
            bool claimedByOther = false, bool onTreatSide = false, bool mayCross = false, bool ownershipOk = false, bool belowReserve = false,
            bool unreachable = false)
        {
            Broken = broken;
            Illegitimate = illegitimate;
            Locked = locked;
            NoAccess = noAccess;
            Banned = banned;
            HeldByOther = heldByOther;
            Carried = carried;
            MachineOutput = machineOutput;
            NearHazard = nearHazard;
            HazardAllowed = hazardAllowed;
            ClaimedByOther = claimedByOther;
            OnTreatSide = onTreatSide;
            MayCross = mayCross;
            OwnershipOk = ownershipOk;
            BelowReserve = belowReserve;
            Unreachable = unreachable;
        }
    }
}
